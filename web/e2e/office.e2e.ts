import { expect, test, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs } from './helpers';

/**
 * Tệp Office, cấu hình, bản đồ (quyết định chủ dự án 2026-11-23): danh sách "Xuất Excel" (máy chủ tạo xlsx theo bộ lọc + phạm vi quyền), báo cáo
 * "Tải Excel"/"Tải PDF", mẫu nhập xlsx, màn hình Cấu hình hệ thống (áp dụng ngay, không trả khóa bí mật), cấu hình Google Maps.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

async function download(page: Page, click: () => Promise<void>) {
  const [file] = await Promise.all([page.waitForEvent('download'), click()]);
  return file;
}

test('danh sách: Xuất Excel tải xlsx theo bộ lọc đang xem', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, fullUser);
  await page.goto('/crm/customers');
  const file = await download(page, () => page.getByRole('button', { name: 'Xuất Excel' }).click());
  expect(file.suggestedFilename()).toMatch(/^Customer-\d{8}\.xlsx$/);
  await page.goto('/hr/employees');
  expect((await download(page, () => page.getByRole('button', { name: 'Xuất Excel' }).click())).suggestedFilename()).toMatch(/\.xlsx$/);
  expect(errors).toEqual([]);
});

test('báo cáo: tải Excel và PDF', async ({ page, request }) => {
  const errors = collectErrors(page);
  const token = await devToken(request, fullUser);
  const pdf = await request.get(`${apiUrl}/api/v1/Customer/Report?From=2026-01-01&To=2026-12-31&Format=pdf`, { headers: bearer(token) });
  expect(pdf.status()).toBe(200);
  expect((await pdf.body()).subarray(0, 4).toString()).toBe('%PDF');
  expect((await request.get(`${apiUrl}/api/v1/Customer/Report?From=2026-01-01&To=2026-12-31&Format=xml`, { headers: bearer(token) })).status()).toBe(400);

  await loginAs(page, fullUser);
  await page.goto('/crm/report');
  expect((await download(page, () => page.getByRole('button', { name: 'Tải PDF' }).click())).suggestedFilename()).toMatch(/\.pdf$/);
  expect((await download(page, () => page.getByRole('button', { name: 'Tải Excel' }).click())).suggestedFilename()).toMatch(/\.xlsx$/);
  expect(errors).toEqual([]);
});

test('nhập dữ liệu: tải mẫu Excel', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, fullUser);
  await page.goto('/sys/imports');
  await page.locator('.ant-select').first().click();
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: 'Employee' }).first().click();
  expect((await download(page, () => page.getByRole('button', { name: 'Tải mẫu Excel' }).click())).suggestedFilename()).toBe('mau-nhap-Employee.xlsx');
  expect(errors).toEqual([]);
});

test('cấu hình hệ thống: lưu tham số áp dụng ngay, khóa bí mật không trả lại, bỏ giá trị trên màn hình', async ({ page, request }) => {
  const errors = collectErrors(page);
  const token = await devToken(request, fullUser);
  const put = (changes: unknown[]) => request.put(`${apiUrl}/api/v1/System_Setting`, { headers: bearer(token), data: { changes } });
  expect((await put([{ key: 'Push:Title', value: 'EMS E2E', reset: false }, { key: 'Push:AccessToken', value: 'bi-mat-e2e', reset: false }])).status()).toBe(200);
  const view = await (await request.get(`${apiUrl}/api/v1/System_Setting`, { headers: bearer(token) })).json();
  const items = view.groups.flatMap((g: { items: unknown[] }) => g.items) as { key: string; value: string | null; source: string; isSet: boolean }[];
  expect(items.find((i) => i.key === 'Push:Title')).toMatchObject({ value: 'EMS E2E', source: 'Screen' }); // đã áp dụng (đọc lại từ cấu hình)
  expect(items.find((i) => i.key === 'Push:AccessToken')).toMatchObject({ value: null, isSet: true });
  expect(JSON.stringify(view)).not.toContain('bi-mat-e2e');
  expect((await put([{ key: 'Email:Smtp:Port', value: '99999', reset: false }])).status()).toBe(400);

  await loginAs(page, fullUser);
  await page.goto('/sys/settings');
  await expect(page.getByText('Cấu hình hệ thống').first()).toBeVisible();
  await expect(page.locator('.ant-card').filter({ hasText: 'Thông báo đẩy (app)' }).getByText('Đặt trên màn hình').first()).toBeVisible();
  await page.screenshot({ path: 'test-results/settings-page.png', fullPage: true });
  // Gửi thử (bàn giao 2026-11-28): thẻ SMS/Zalo/Email có nút mở hộp thoại nhập địa chỉ – chỉ mở rồi đóng, không gửi.
  await page.locator('.ant-card').filter({ hasText: 'Nhà cung cấp SMS' }).getByRole('button', { name: 'Gửi thử' }).click();
  await expect(page.getByRole('dialog').getByText('Số điện thoại nhận thử')).toBeVisible();
  await page.getByRole('dialog').getByRole('button', { name: /Hủy/ }).click();
  // Không có quyền sửa cấu hình → không gửi thử được.
  const anon = await request.post(`${apiUrl}/api/v1/Delivery_Test`, { data: { channel: 'Sms', address: '0912345678' } });
  expect(anon.status()).toBe(401);

  // Dọn: bỏ giá trị trên màn hình.
  expect((await put([{ key: 'Push:Title', value: null, reset: true }, { key: 'Push:AccessToken', value: null, reset: true }])).status()).toBe(200);
  expect(errors).toEqual([]);
});

test('bản đồ: cấu hình Google Maps và vùng chấm công của tôi', async ({ request }) => {
  const token = await devToken(request, fullUser);
  const config = await request.get(`${apiUrl}/api/v1/Map_Config`, { headers: bearer(token) });
  expect(config.status()).toBe(200);
  expect(await config.json()).toHaveProperty('googleApiKey');
  expect((await request.get(`${apiUrl}/api/v1/Attendance_Geofence/Mine`, { headers: bearer(token) })).status()).toBe(200);
  expect((await request.get(`${apiUrl}/api/v1/Map_Config`)).status()).toBe(401);
});
