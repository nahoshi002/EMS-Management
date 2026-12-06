import { expect, test } from '@playwright/test';
import { apiUrl, bearer, devToken, users } from './helpers';

const api = (path: string) => `${apiUrl}/api/v1/${path}`;
const today = new Date().toISOString().slice(0, 10);
const monthStart = `${today.slice(0, 8)}01`;
// Khoảng [From, To) theo quy ước D16: To = ngày mai để ngày 1 của tháng vẫn là khoảng hợp lệ (báo cáo quy trình đòi To > From).
const tomorrow = new Date(Date.now() + 86_400_000).toISOString().slice(0, 10);

test.describe('API – xác thực và lỗi chuẩn (ProblemDetails)', () => {
  test('không có token → 401', async ({ request }) => {
    expect((await request.get(api('Customer'))).status()).toBe(401);
  });

  test('Dev-Token thiếu trường → 400 DEV_TOKEN_INVALID, không 500', async ({ request }) => {
    const res = await request.post(api('Auth/Dev-Token'), { data: {} });
    expect(res.status()).toBe(400);
    expect(await res.text()).toContain('DEV_TOKEN_INVALID');
  });

  test('thân yêu cầu rỗng → 400 có danh sách lỗi trường', async ({ request }) => {
    const token = await devToken(request, users.crm);
    const res = await request.post(api('Customer'), { headers: bearer(token), data: {} });
    expect(res.status()).toBe(400);
    expect(res.headers()['content-type']).toContain('application/problem+json');
  });

  test('If-Match cũ → 412, dữ liệu không đổi', async ({ request }) => {
    const token = await devToken(request, users.crm);
    const list = (await (await request.get(api('Customer?Page_Size=1&Status=Active'), { headers: bearer(token) })).json()) as {
      items: { customer: { id: string; ownerUserId: string; segment: string | null; rowVersion: string } }[];
    };
    test.skip(list.items.length === 0, 'Chưa có khách hàng Active trên LocalDB');
    const c = list.items[0].customer;
    const res = await request.patch(api(`Customer/${c.id}`), {
      headers: { ...bearer(token), 'If-Match': '"AAAAAAAAAAE="' },
      // Mã nhân viên bất kỳ (khác rỗng) để qua kiểm tra dữ liệu; If-Match cũ phải bị chặn trước khi xét người phụ trách.
      data: { ownerEmployeeId: '00000000-0000-0000-0000-000000000001', segment: 'E2E_KHONG_DUOC_LUU' },
    });
    expect(res.status()).toBe(412);
    const after = (await (await request.get(api(`Customer/${c.id}`), { headers: bearer(token) })).json()) as { customer: { segment: string | null } };
    expect(after.customer.segment).toBe(c.segment);
  });
});

test.describe('API – phân quyền theo vai trò', () => {
  const cases: [string, string, number][] = [
    [users.crm, 'Customer?Page_Size=5', 200],
    [users.crm, `Customer/Report?From=${monthStart}&To=${today}`, 200],
    [users.crm, 'Customer_Care_Task', 200],
    [users.crm, 'Case?Page_Size=5', 200],
    [users.crm, 'Project?Page_Size=5', 403],
    [users.crm, 'Workflow_Definition', 403],
    [users.prjRsk, 'Project?Page_Size=5', 200],
    [users.prjRsk, `Project/Report?From=${monthStart}&To=${today}`, 200],
    [users.prjRsk, 'Risk?Page_Size=5', 200],
    [users.prjRsk, 'Incident?Page_Size=5', 200],
    [users.prjRsk, `Risk/Report?From=${monthStart}&To=${today}`, 200],
    [users.prjRsk, 'SLA_Policy', 200],
    [users.prjRsk, 'Customer?Page_Size=5', 403],
    [users.admin, 'Workflow_Definition', 200],
    [users.admin, 'Workflow_Instance?Page_Size=5', 200],
    [users.admin, `Workflow_Instance/Report?From=${monthStart}&To=${tomorrow}`, 200],
    [users.admin, 'Delegation', 200],
    [users.admin, 'Import_Batch/Types', 200],
    [users.admin, 'Integration_Message?Page_Size=5', 200],
    [users.admin, 'Case?Page_Size=5', 403],
  ];
  for (const [user, path, status] of cases) {
    test(`${user} GET ${path} → ${status}`, async ({ request }) => {
      const token = await devToken(request, user);
      expect((await request.get(api(path), { headers: bearer(token) })).status()).toBe(status);
    });
  }
});

test.describe('API – hợp đồng dữ liệu', () => {
  test('API-CRM-01 trả kèm mã/tên đối tác cho người không có quyền PUR', async ({ request }) => {
    const token = await devToken(request, users.crm);
    expect((await request.get(api('Partner?Page_Size=1'), { headers: bearer(token) })).status()).toBe(403);
    const body = (await (await request.get(api('Customer?Page_Size=5'), { headers: bearer(token) })).json()) as {
      items: { customer: { id: string }; partnerCode: string; partnerName: string }[];
    };
    for (const row of body.items) {
      expect(row.partnerCode).not.toBe('');
      expect(row.partnerName).not.toBe('');
    }
  });

  test('API-SYS-06 báo cáo quy trình JSON và CSV', async ({ request }) => {
    const token = await devToken(request, users.admin);
    const json = await request.get(api(`Workflow_Instance/Report?From=${monthStart}&To=${tomorrow}`), { headers: bearer(token) });
    expect(json.status()).toBe(200);
    const report = (await json.json()) as { total: number; statuses: unknown[]; queue: unknown[] };
    expect(report.total).toBeGreaterThanOrEqual(0);
    const csv = await request.get(api(`Workflow_Instance/Report?From=${monthStart}&To=${tomorrow}&Format=csv&Section=Queue`), { headers: bearer(token) });
    expect(csv.status()).toBe(200);
    expect(csv.headers()['content-type']).toContain('text/csv');
  });

  // Tối ưu 2026-12-06: đọc một đơn nghỉ theo id (thay cho tải 200 đơn rồi tìm) – cùng kiểm quyền/phạm vi như danh sách.
  test('API-TIME-08 đọc một đơn nghỉ theo id: có → 200, id lạ → 404, không quyền → 403', async ({ request }) => {
    const token = await devToken(request, process.env.E2E_FULL_USER ?? 'toanquyen');
    const list = await (await request.get(api('Leave_Request?Page_Size=1'), { headers: bearer(token) })).json() as { items: { id: string; employeeId: string }[] };
    if (list.items.length > 0) {
      const one = await request.get(api(`Leave_Request/${list.items[0].id}`), { headers: bearer(token) });
      expect(one.status()).toBe(200);
      expect((await one.json()).employeeId).toBe(list.items[0].employeeId);
    }
    expect((await request.get(api(`Leave_Request/${crypto.randomUUID()}`), { headers: bearer(token) })).status()).toBe(404);

    const admin = bearer(await devToken(request, users.admin));
    const login = `noleave${Date.now().toString(36)}`;
    expect((await request.post(api('User'), { headers: admin, data: { loginName: login, type: 'Service' } })).ok()).toBeTruthy();
    const plain = bearer(await devToken(request, login));
    expect((await request.get(api(`Leave_Request/${crypto.randomUUID()}`), { headers: plain })).status()).toBe(403);
  });
});
