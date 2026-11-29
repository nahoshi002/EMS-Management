import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, employeeWithAccount, loginAs, uniqueCode, users } from './helpers';

/**
 * Cổng EXT (chốt 2026-11-14) – luồng đầy đủ qua giao diện: CRM cấp tài khoản cổng → khách hàng gửi hồ sơ kèm tệp → bên xử lý tiếp nhận, tải tệp nội bộ,
 * yêu cầu bổ sung → khách hàng chỉ thấy phần công khai, tải tệp, bổ sung → thu hồi tài khoản.
 * Tự tạo tài khoản đối tác và người liên hệ mới mỗi lần chạy (dữ liệu thử để lại trên LocalDB).
 */
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content');
const drawer = (page: Page) => page.locator('.ant-drawer-open .ant-drawer-content');

const run = uniqueCode('');
const portalLogin = `exte2e${run.toLowerCase()}`;
const contactName = `Liên hệ cổng E2E ${run}`;
const caseText = `Hồ sơ cổng E2E ${run}: hàng giao thiếu 2 thùng`;
const state = { customerId: '', caseId: '' };

async function api(request: APIRequestContext, method: 'GET' | 'POST', path: string, token: string, data?: unknown) {
  const res = await request.fetch(`${apiUrl}/api/v1${path}`, { method, headers: bearer(token), data });
  expect(res.ok(), `${method} ${path} → ${res.status()} ${await res.text()}`).toBeTruthy();
  return res.status() === 204 ? null : res.json();
}

async function pickOption(page: Page, item: ReturnType<Page['locator']>, text: string) {
  await item.locator('.ant-select-selector').click();
  await page.keyboard.type(text); // danh sách dài (dữ liệu tích lũy) – lọc trước khi chọn
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: text }).first().click();
}

test.describe.serial('cổng EXT', () => {
  test.beforeAll(async ({ request }) => {
    const admin = await devToken(request, users.admin);
    const crm = await devToken(request, users.crm);
    // Vai trò EXT dùng chung (tạo nếu chưa có): chỉ CRM.Portal.Read + CASE.Portal.Use.
    const roles = await api(request, 'GET', '/Role?Search=EXT&Page_Size=100', admin);
    let role = (roles.items as { id: string; code: string }[]).find((r) => r.code === 'EXT');
    if (!role) {
      role = await api(request, 'POST', '/Role', admin, { code: 'EXT', name: 'Khách hàng/đối tác (cổng)' });
      const all = (await api(request, 'GET', '/Permission', admin)) as { id: string; code: string }[];
      await request.put(`${apiUrl}/api/v1/Role/${role!.id}/Permissions`, {
        headers: bearer(admin),
        data: { permissions: all.filter((p) => ['CRM.Portal.Read', 'CASE.Portal.Use'].includes(p.code)).map((p) => ({ permissionId: p.id, scopePolicy: 'Company' })) },
      });
    }
    const user = await api(request, 'POST', '/User', admin, { loginName: portalLogin, type: 'Partner' });
    await api(request, 'POST', `/User/${user.id}/Roles`, admin, { roleId: role!.id, scopeType: 'Company' });
    // Khách hàng đang hoạt động trong phạm vi của người dùng CRM + người liên hệ mới.
    const customers = await api(request, 'GET', '/Customer?Status=Active&Page_Size=50', crm);
    state.customerId = (customers.items as { customer: { id: string } }[])[0].customer.id;
    await api(request, 'POST', `/Customer/${state.customerId}/Contact`, crm, { name: contactName, email: `${portalLogin}@e2e.example` });
  });

  test('CRM cấp tài khoản cổng cho người liên hệ', async ({ page }) => {
    const errors = collectErrors(page);
    await loginAs(page, users.crm);
    await page.goto(`/crm/customers?open=${state.customerId}`);
    const d = drawer(page);
    await d.getByRole('tab', { name: 'Tài khoản cổng' }).click();
    await d.getByRole('button', { name: 'Cấp tài khoản cổng' }).click();
    const m = modal(page);
    await pickOption(page, m.locator('.ant-form-item').filter({ hasText: 'Người liên hệ' }), contactName);
    await m.getByLabel('Tên đăng nhập').fill(portalLogin);
    await m.getByRole('button', { name: 'Lưu' }).click();
    const row = d.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: portalLogin });
    await expect(row).toContainText('Đang dùng');
    await expect(row).toContainText(contactName);
    expect(errors, errors.join('\n')).toEqual([]);
  });

  test('khách hàng vào cổng (không có menu nội bộ), gửi hồ sơ kèm tệp', async ({ page }) => {
    const errors = collectErrors(page);
    await loginAs(page, portalLogin);
    await expect(page).toHaveURL(/\/portal$/);
    await expect(page.locator('.ant-layout-sider')).toHaveCount(0);
    await page.getByRole('button', { name: 'Gửi hồ sơ mới' }).click();
    const m = modal(page);
    await m.locator('.ant-form-item').filter({ hasText: 'Loại hồ sơ' }).locator('.ant-select-selector').click();
    await page.locator('.ant-select-dropdown:visible .ant-select-item-option').first().click();
    await m.getByLabel('Nội dung').fill(caseText);
    await m.locator('input[type=file]').setInputFiles({ name: 'anh-hang-thieu.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF- e2e anh hang') });
    await m.getByRole('button', { name: 'Gửi', exact: true }).click();

    await expect(page).toHaveURL(/\/portal\/cases\/[0-9a-f-]+$/);
    state.caseId = page.url().split('/').pop()!;
    await expect(page.getByText(caseText)).toBeVisible();
    await expect(page.getByText('Chờ tiếp nhận')).toBeVisible();
    await expect(page.getByRole('button', { name: 'anh-hang-thieu.pdf' })).toBeVisible();
    expect(errors, errors.join('\n')).toEqual([]);
  });

  test('bên xử lý tiếp nhận hồ sơ từ cổng, tải tệp nội bộ, giao chủ trì, yêu cầu bổ sung', async ({ page }) => {
    const errors = collectErrors(page);
    await loginAs(page, users.crm);
    await page.goto(`/case/cases?open=${state.caseId}`);
    const d = drawer(page);
    await expect(d.getByText(contactName).first()).toBeVisible(); // "Khách hàng gửi qua cổng"
    await d.getByRole('button', { name: 'Tiếp nhận hồ sơ từ cổng' }).click();
    await modal(page).getByRole('button', { name: 'Tiếp nhận (bắt đầu SLA)' }).click();
    await expect(d.getByText('Đã nhận').first()).toBeVisible();

    await d.getByRole('tab', { name: /^Tệp/ }).click();
    await expect(d.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: 'anh-hang-thieu.pdf' })).toContainText('Người gửi');
    await pickOption(page, d.locator('.ant-tabs-tabpane-active'), 'Nội bộ');
    await d.locator('.ant-tabs-tabpane-active input[type=file]').setInputFiles({ name: 'bien-ban-noi-bo.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF- noi bo') });
    await expect(d.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: 'bien-ban-noi-bo.pdf' })).toContainText('Nội bộ');

    await d.getByRole('button', { name: 'Giao chủ trì' }).click();
    const a = modal(page);
    const owner = a.locator('.ant-form-item').filter({ hasText: 'Chủ trì' });
    await owner.locator('.ant-select-selector').click();
    await owner.locator('input').fill(employeeWithAccount);
    await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: employeeWithAccount }).first().click();
    await a.getByRole('button', { name: 'Lưu' }).click();
    await expect(d.getByText('Đang thực hiện').first()).toBeVisible();

    await d.getByRole('button', { name: 'Yêu cầu bổ sung' }).click();
    const r = modal(page);
    await r.getByLabel('Nội dung').fill('Đề nghị gửi số phiếu giao hàng');
    await r.getByRole('button', { name: 'Lưu' }).click();
    await expect(d.getByText('Chờ bổ sung').first()).toBeVisible();
    expect(errors, errors.join('\n')).toEqual([]);
  });

  test('khách hàng chỉ thấy phần công khai, tải tệp, gửi bổ sung → hồ sơ tiếp tục xử lý', async ({ page }) => {
    const errors = collectErrors(page);
    await loginAs(page, portalLogin);
    // Thông báo trên cổng (chốt 2026-11-14): chuông → danh sách → mở hồ sơ. Từ 2026-11-22 chuông mở popup danh sách thu gọn
    // (trước đây chuyển sang trang /portal/notifications); trang đầy đủ vẫn mở được từ "Xem tất cả thông báo".
    await page.getByRole('button', { name: /^Thông báo/ }).click();
    const panel = page.getByTestId('notification-panel');
    await expect(panel).toBeVisible();
    await panel.getByText(/Đơn vị đề nghị bổ sung thông tin/).first().click();
    await expect(page).toHaveURL(new RegExp(`/portal/cases/${state.caseId}$`));
    await expect(page.getByText('Đơn vị đang chờ quý khách bổ sung thông tin', { exact: false })).toBeVisible();
    await expect(page.getByText('Đề nghị gửi số phiếu giao hàng')).toBeVisible();
    await expect(page.getByText('bien-ban-noi-bo.pdf')).toHaveCount(0); // tệp nội bộ
    await expect(page.getByText(employeeWithAccount)).toHaveCount(0); // không lộ tên nhân viên

    const download = page.waitForEvent('download');
    await page.getByRole('button', { name: 'anh-hang-thieu.pdf' }).click();
    expect((await download).suggestedFilename()).toBe('anh-hang-thieu.pdf');

    await page.getByLabel('Gửi trao đổi / bổ sung').fill('Phiếu giao PG-1211 ghi 10 thùng, thực nhận 8');
    await page.getByRole('button', { name: 'Gửi', exact: true }).click();
    await expect(page.getByText('Đang xử lý').first()).toBeVisible();
    await expect(page.getByText('Phiếu giao PG-1211 ghi 10 thùng, thực nhận 8')).toBeVisible();
    expect(errors, errors.join('\n')).toEqual([]);
  });

  test('thu hồi tài khoản cổng → khách hàng không dùng được cổng', async ({ page, request }) => {
    await loginAs(page, users.crm);
    await page.goto(`/crm/customers?open=${state.customerId}`);
    const d = drawer(page);
    await d.getByRole('tab', { name: 'Tài khoản cổng' }).click();
    const row = d.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: portalLogin });
    await row.getByRole('button', { name: 'Thu hồi' }).click();
    const m = modal(page);
    await m.getByLabel('Lý do').fill('Kết thúc kiểm thử E2E');
    await m.getByRole('button', { name: /Lưu|Xác nhận|Thu hồi/ }).last().click();
    await expect(row).toContainText('Đã thu hồi');

    const token = await devToken(request, portalLogin);
    const res = await request.get(`${apiUrl}/api/v1/Portal/Case`, { headers: bearer(token) });
    expect(res.status()).toBe(403);
    await page.evaluate(() => sessionStorage.clear()); // phiên của người dùng CRM
    await loginAs(page, portalLogin);
    await expect(page.getByText('Tài khoản chưa được cấp quyền dùng cổng')).toBeVisible();
  });
});
