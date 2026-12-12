import { expect, test, type APIRequestContext } from '@playwright/test';
import { apiUrl, bearer, devToken, employeeWithAccount } from './helpers';

/**
 * Rà soát bảo mật 2026-11-15 (NFR-SEC-001, UAT-157): quét MỌI thao tác trong OpenAPI của API.
 * - Không token → 401 (trừ /api/v1/Public/* có chủ đích).
 * - Tài khoản kỹ thuật không có vai trò nào → không bao giờ 5xx; 2xx chỉ ở các API "của tôi" đã liệt kê (dữ liệu của chính người gọi).
 */
const SELF_SERVICE = new Set([
  'GET /api/v1/Me', 'GET /api/v1/Me/Dashboard', 'GET /api/v1/Company/Current', 'GET /api/v1/Notification', 'GET /api/v1/Export/Types',
  'GET /api/v1/Document_Assignment/Mine', 'GET /api/v1/Document_Read_Requirement/Mine', 'GET /api/v1/My_Profile/Photo',
  // Không phải dữ liệu "của tôi" nhưng chủ đích mở cho mọi người đã đăng nhập (lỗi UI 2026-11-22): chỉ trả họ tên của mã tài khoản
  // người gọi đã thấy trên bản ghi nghiệp vụ, trong công ty hiện tại; test riêng ở dưới khẳng định không lộ trường nào khác.
  'GET /api/v1/Person_Name', 'GET /api/v1/Person_Name/Search', // tìm người để giao việc: cùng phạm vi (họ tên, tài khoản nội bộ đang hoạt động)
  // Thông báo của CHÍNH người gọi (popup chuông 2026-11-22): số chưa đọc theo nhóm và đánh dấu tất cả đã đọc – chỉ chạm thông báo của mình.
  'GET /api/v1/Notification/Summary', 'POST /api/v1/Notification/Read_All',
  // Google Maps (2026-11-23): khóa trình duyệt Maps JavaScript API – buộc phải gửi tới trình duyệt (an toàn nhờ giới hạn tên miền), không phải dữ liệu nghiệp vụ.
  'GET /api/v1/Map_Config',
  // Ký số VNPT SmartCA (2026-11-28): lượt ký do chính người gọi yêu cầu; cờ ký số đã bật (không lộ cấu hình).
  'GET /api/v1/Signing_Request', 'GET /api/v1/Signing_Request/Availability',
  // Chi lương qua ngân hàng (bước 7 – 2026-12-06): danh mục 4 ngân hàng (tên, mã BIN, chế độ kết nối – không có khóa) để mọi nhân viên khai tài khoản nhận lương.
  'GET /api/v1/Bank',
  // Trợ lý AI (ADR-0017, 2026-12-10): chỉ trả cờ bật/tắt cho chính người gọi để ẩn/hiện nút, không lộ cấu hình hay khóa.
  'GET /api/v1/Assistant/Status',
  // Việc tiếp nhận (LN-C2, 2026-12-12): không có quyền Nhân sự thì chỉ trả việc giao cho CHÍNH người gọi.
  'GET /api/v1/Employee_Hiring_Task',
]);
const FAKE_ID = '00000000-0000-4000-8000-000000000001';

async function noPermissionToken(request: APIRequestContext): Promise<string> {
  const login = 'sec_noperm';
  const existing = await request.post(`${apiUrl}/api/v1/Auth/Dev-Token`, { data: { companyCode: 'NAH', loginName: login } });
  if (existing.ok()) return (await existing.json()).accessToken;
  const admin = await devToken(request, 'admin');
  expect((await request.post(`${apiUrl}/api/v1/User`, { headers: bearer(admin), data: { loginName: login, type: 'Service' } })).ok()).toBeTruthy();
  return devToken(request, login);
}

test('mọi API: không token → 401, không quyền → không lộ dữ liệu, không 5xx', async ({ request }) => {
  test.setTimeout(300_000);
  const spec = await (await request.get(`${apiUrl}/openapi/v1.json`)).json();
  const token = await noPermissionToken(request);
  const problems: string[] = [];
  let count = 0;
  for (const [path, ops] of Object.entries<Record<string, { parameters?: { in: string; required?: boolean; name: string; schema?: { format?: string; type?: string } }[] }>>(spec.paths)) {
    for (const [method, op] of Object.entries(ops)) {
      if (!['get', 'post', 'put', 'patch', 'delete'].includes(method) || path.endsWith('/Auth/Dev-Token')) continue;
      const query = (op.parameters ?? []).filter((p) => p.in === 'query' && p.required)
        .map((p) => `${p.name}=${p.schema?.format === 'uuid' ? FAKE_ID : p.schema?.type === 'integer' ? 1 : '2026-01-01'}`).join('&');
      const url = `${apiUrl}${path.replace(/\{[^}]+\}/g, (m) => (/token/i.test(m) ? 'khong-ton-tai' : FAKE_ID))}${query ? `?${query}` : ''}`;
      const key = `${method.toUpperCase()} ${path}`;
      const send = (auth: Record<string, string>) => request.fetch(url, {
        method: method.toUpperCase(), headers: { ...auth, 'If-Match': '"AAAAAAAAAAA="' }, data: ['post', 'put', 'patch'].includes(method) ? {} : undefined,
      });
      count++;
      const anon = await send({});
      if (!path.startsWith('/api/v1/Public/') && anon.status() !== 401) problems.push(`${key}: không token → ${anon.status()}`);
      const np = await send(bearer(token));
      if (np.status() >= 500) problems.push(`${key}: không quyền → ${np.status()}`);
      if (np.status() >= 200 && np.status() < 300 && !SELF_SERVICE.has(key)) problems.push(`${key}: không quyền → ${np.status()} (chưa nằm trong danh sách API "của tôi")`);
    }
  }
  expect(count).toBeGreaterThan(500);
  expect(problems).toEqual([]);
});

test('token giả mạo hoặc hết hạn → 401', async ({ request }) => {
  const token = await devToken(request, 'admin');
  const forged = `${token.slice(0, -4)}AAAA`;
  expect((await request.get(`${apiUrl}/api/v1/Me`, { headers: bearer(forged) })).status()).toBe(401);
  const [h, , s] = token.split('.');
  const expired = Buffer.from(JSON.stringify({ sub: FAKE_ID, exp: 1 })).toString('base64url');
  expect((await request.get(`${apiUrl}/api/v1/Me`, { headers: bearer(`${h}.${expired}.${s}`) })).status()).toBe(401);
});

test('Person_Name: chỉ trả mã + họ tên, tối đa 100 mã, không token → 401', async ({ request }) => {
  const admin = await devToken(request, 'admin');
  const me = await (await request.get(`${apiUrl}/api/v1/Me`, { headers: bearer(admin) })).json();
  const token = await noPermissionToken(request);
  const res = await request.get(`${apiUrl}/api/v1/Person_Name?Ids=${me.userId}&Ids=${FAKE_ID}`, { headers: bearer(token) });
  expect(res.status()).toBe(200);
  const rows = await res.json();
  expect(rows).toHaveLength(1);
  expect(Object.keys(rows[0]).sort()).toEqual(['name', 'userId']);
  expect(rows[0]).toMatchObject({ userId: me.userId, name: 'admin' });
  const many = Array.from({ length: 101 }, (_, i) => `Ids=00000000-0000-4000-8000-${String(i).padStart(12, '0')}`).join('&');
  expect((await request.get(`${apiUrl}/api/v1/Person_Name?${many}`, { headers: bearer(token) })).status()).toBe(400);
  expect((await request.get(`${apiUrl}/api/v1/Person_Name?Ids=${me.userId}`)).status()).toBe(401);
});

test('Person_Name/Search: tìm theo mã NV/họ tên/tên đăng nhập, chỉ trả mã + họ tên, cần ≥ 2 ký tự', async ({ request }) => {
  const token = await noPermissionToken(request);
  const search = (q: string) => request.get(`${apiUrl}/api/v1/Person_Name/Search?Search=${encodeURIComponent(q)}`, { headers: bearer(token) });
  const rows = await (await search(employeeWithAccount)).json();
  expect(rows.length).toBeGreaterThan(0);
  expect(rows.length).toBeLessThanOrEqual(20);
  expect(rows[0].name).toContain(employeeWithAccount);
  expect(Object.keys(rows[0]).sort()).toEqual(['name', 'userId']);
  expect(await (await search('a')).json()).toEqual([]);
  expect((await request.get(`${apiUrl}/api/v1/Person_Name/Search?Search=${employeeWithAccount}`)).status()).toBe(401);
});

test('không quyền → 403 trước kiểm định dạng: mã trạng thái sai, tệp đính kèm thiếu (rà soát bảo mật mức Thấp)', async ({ request }) => {
  const token = await noPermissionToken(request);
  const headers = { ...bearer(token), 'If-Match': '"AAAAAAAAAAA="' };
  // Mã trạng thái không hợp lệ: trước đây 400 (đọc mã trước khi kiểm quyền).
  expect((await request.post(`${apiUrl}/api/v1/Equipment/${FAKE_ID}/Technical_Status`, { headers, data: { status: 'khong-co' } })).status()).toBe(403);
  expect((await request.post(`${apiUrl}/api/v1/Email_Template/${FAKE_ID}/Status`, { headers, data: { status: 'khong-co' } })).status()).toBe(403);
  // multipart thiếu tệp: trước đây 400 (đọc tệp trước khi kiểm quyền).
  for (const path of ['Import_Batch', 'Document_Registry', `Employee/${FAKE_ID}/Photo`, `Case/${FAKE_ID}/Attachment`, `Document/${FAKE_ID}/Versions`])
    expect((await request.post(`${apiUrl}/api/v1/${path}`, { headers: bearer(token), multipart: { x: '1' } })).status(), path).toBe(403);
  // Người có quyền vẫn nhận lỗi định dạng như cũ.
  const full = bearer(await devToken(request, process.env.E2E_FULL_USER ?? 'toanquyen'));
  expect((await request.post(`${apiUrl}/api/v1/Import_Batch`, { headers: full, multipart: { x: '1' } })).status()).toBe(400);
});
