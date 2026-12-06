import { expect, test, type APIRequestContext } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, searchList, uniqueCode } from './helpers';

/**
 * Duyệt theo cấp + "Đang chờ ai" (2026-11-28).
 * - Trình soạn quy trình: nút "Mẫu: duyệt theo cấp" tạo chuỗi bước Trưởng khoa/phòng → Trưởng đơn vị cấp trên (không lưu).
 * - Văn bản đã trình hiện "Quy trình duyệt – Đang chờ: <người duyệt>", duyệt xong hiện Đã duyệt.
 * Test TẠM thay quy trình văn bản đang bật bằng quy trình riêng rồi KHÔI PHỤC ở finally (sự cố 2026-11-28: script thử để lại quy trình
 * giao cho tài khoản thử → người dùng không thấy văn bản ở "Việc cần duyệt").
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

type Def = { id: string; code: string; status: string; rowVersion: string };
const tag = (rv: string) => ({ 'If-Match': `"${rv}"` });

async function documentDefinitions(request: APIRequestContext, token: string): Promise<Def[]> {
  return (await (await request.get(`${apiUrl}/api/v1/Workflow_Definition?Resource_Type=Document`, { headers: bearer(token) })).json()) as Def[];
}

test('duyệt theo cấp: mẫu chuỗi cấp, văn bản hiện "Đang chờ" rồi Đã duyệt', async ({ page, request }) => {
  test.setTimeout(120_000);
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const token = await devToken(request, fullUser);
  const h = bearer(token);

  // Người duyệt riêng của lần chạy (vai trò thử toàn quyền của LocalDB).
  const login = `duyet${run}`.toLowerCase();
  const approver = await (await request.post(`${apiUrl}/api/v1/User`, { headers: h, data: { loginName: login, type: 'Service' } })).json();
  const roles = await (await request.get(`${apiUrl}/api/v1/Role?Search=TOAN_QUYEN`, { headers: h })).json();
  const role = roles.items.find((r: { code: string }) => r.code === 'TOAN_QUYEN');
  expect((await request.post(`${apiUrl}/api/v1/User/${approver.id}/Roles`, { headers: h, data: { roleId: role.id, scopeType: 'Company', scopeId: null, effectiveFrom: null, effectiveTo: null } })).ok()).toBeTruthy();

  const previous = (await documentDefinitions(request, token)).filter((d) => d.status === 'Active');
  for (const d of previous) expect((await request.post(`${apiUrl}/api/v1/Workflow_Definition/${d.id}/Deactivate`, { headers: { ...h, ...tag(d.rowVersion) } })).ok()).toBeTruthy();
  let mine: Def | null = null;
  try {
    mine = await (await request.post(`${apiUrl}/api/v1/Workflow_Definition`, { headers: h, data: { code: `QT-E2E-${run}`, name: `Duyệt văn bản E2E ${run}`, resourceType: 'Document' } })).json();
    const version = await (await request.post(`${apiUrl}/api/v1/Workflow_Definition/${mine!.id}/Versions`, {
      headers: h,
      data: { definition: { steps: [{ code: 'CAP_1', name: 'Cấp 1', order: 1, approver: { type: 'Users', userIds: [approver.id] } }] }, effectiveFrom: new Date(Date.now() - 60_000).toISOString() },
    })).json();
    expect((await request.post(`${apiUrl}/api/v1/Workflow_Version/${version.id}/Activate`, { headers: { ...h, ...tag(version.rowVersion) } })).ok()).toBeTruthy();

    // Trình soạn: mẫu "2 cấp" tạo hai bước theo cấp quản lý.
    await loginAs(page, fullUser);
    await page.goto('/sys/workflows');
    await searchList(page, `QT-E2E-${run}`); // dữ liệu thử tích lũy: dòng mới có thể ở trang 2
    await page.getByRole('row').filter({ hasText: `QT-E2E-${run}` }).getByRole('button', { name: 'Phiên bản' }).click();
    await page.getByRole('button', { name: 'Tạo phiên bản nháp' }).click();
    const modal = page.locator('.ant-modal-wrap:visible .ant-modal-content').last();
    await modal.getByRole('button', { name: 'Mẫu: duyệt theo cấp' }).hover();
    await page.getByRole('menuitem', { name: '2 cấp' }).click();
    await expect(modal.locator('.ant-select-selection-item', { hasText: 'Trưởng khoa/phòng' })).toBeVisible();
    await expect(modal.locator('.ant-select-selection-item', { hasText: 'Trưởng đơn vị cấp trên' })).toBeVisible();
    await expect(modal.locator('.ant-select-selection-item', { hasText: 'Theo cấp quản lý' })).toHaveCount(2);
    await modal.getByRole('button', { name: 'Hủy' }).click();

    // Văn bản có tệp → trình → chi tiết hiện người đang chờ.
    const doc = await (await request.post(`${apiUrl}/api/v1/Document`, { headers: h, data: { code: `VB-E2E-${run}`, name: `Văn bản E2E ${run}`, type: 'Quy_Trinh', classification: 'Noi_Bo' } })).json();
    const upload = await request.post(`${apiUrl}/api/v1/Document/${doc.id}/Versions`, {
      headers: h, multipart: { file: { name: 'vb.pdf', mimeType: 'application/pdf', buffer: Buffer.from(`%PDF-1.7\nE2E ${run}`) } },
    });
    expect(upload.ok()).toBeTruthy();
    expect((await request.post(`${apiUrl}/api/v1/Document/${doc.id}/Submit`, { headers: h })).ok()).toBeTruthy();

    await page.goto(`/doc/documents?open=${doc.id}`);
    const progress = () => page.locator('.ant-drawer-open .ant-descriptions-row').filter({ hasText: 'Quy trình duyệt' });
    await expect(progress()).toContainText('Đang duyệt');
    await expect(progress()).toContainText(`Đang chờ: ${login}`);

    // Người duyệt quyết → văn bản Đã duyệt (Worker áp kết quả qua Outbox).
    const approverToken = await devToken(request, login);
    const tasks = await (await request.get(`${apiUrl}/api/v1/Workflow_Task?Status=Pending`, { headers: bearer(approverToken) })).json();
    const task = (tasks as { task: { id: string }; resourceId: string }[]).find((t) => t.resourceId === doc.id)!.task;

    // Bước 4 (2026-12-06) – ca P2: chi tiết việc duyệt cho người được giao (tóm tắt hồ sơ + lịch sử); người không được giao → 403; id lạ → 404.
    const detail = await request.get(`${apiUrl}/api/v1/Workflow_Task/${task.id}`, { headers: bearer(approverToken) });
    expect(detail.status(), await detail.text()).toBe(200);
    const body = await detail.json() as { item: { resourceId: string }; summary: { column: string; value: string | null }[]; history: { status: string }[] };
    expect(body.item.resourceId).toBe(doc.id);
    expect(body.summary.find((f) => f.column === 'Document_Code')?.value).toBe(`VB-E2E-${run}`);
    expect(body.history.some((x) => x.status === 'Pending')).toBeTruthy();
    expect((await request.get(`${apiUrl}/api/v1/Workflow_Task/${task.id}`, { headers: h })).status()).toBe(403);
    expect((await request.get(`${apiUrl}/api/v1/Workflow_Task/${crypto.randomUUID()}`, { headers: bearer(approverToken) })).status()).toBe(404);
    const decided = await request.post(`${apiUrl}/api/v1/Workflow_Task/${task.id}/Decide`, { headers: bearer(approverToken), data: { decision: 'Approved', reason: null } });
    expect(decided.ok(), await decided.text()).toBeTruthy();
    await expect.poll(async () => (await (await request.get(`${apiUrl}/api/v1/Document/${doc.id}`, { headers: h })).json()).status, { timeout: 60_000 }).toBe('Reviewed');
    await page.goto(`/doc/documents?open=${doc.id}`); // ?open bị xóa khỏi địa chỉ sau khi mở → mở lại
    await expect(progress()).toContainText('Đã duyệt');
    expect(errors).toEqual([]);
  } finally {
    // Khôi phục: tắt quy trình của test, bật lại quy trình văn bản trước đó.
    const current = await documentDefinitions(request, token);
    const created = current.find((d) => d.id === mine?.id && d.status === 'Active');
    if (created) await request.post(`${apiUrl}/api/v1/Workflow_Definition/${created.id}/Deactivate`, { headers: { ...h, ...tag(created.rowVersion) } });
    for (const p of previous) {
      const now = current.find((d) => d.id === p.id);
      if (now) await request.post(`${apiUrl}/api/v1/Workflow_Definition/${p.id}/Activate`, { headers: { ...h, ...tag(now.rowVersion) } });
    }
    const active = (await documentDefinitions(request, token)).filter((d) => d.status === 'Active').map((d) => d.id);
    expect(active).toEqual(previous.map((d) => d.id));
  }
});
