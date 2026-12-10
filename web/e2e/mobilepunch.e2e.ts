import { expect, test, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode } from './helpers';

/**
 * Chấm công bằng điện thoại (KT-05 / GĐ 7, chốt 2026-11-14): tạo vùng chấm công qua giao diện → app (giả lập bằng API) chấm ngoài vùng → lượt hiện ở
 * tab "Chờ duyệt" kèm lý do → người chấm không tự duyệt được (BR-WF-01). Dùng tài khoản thử toàn quyền `toanquyen` (nhân viên TQ0001).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content');

test('vùng chấm công và duyệt lượt chấm điện thoại ngoài vùng', async ({ page, request }) => {
  const errors = collectErrors(page);
  const run = uniqueCode('');
  await loginAs(page, fullUser);
  await page.goto('/time/geofences');
  await page.getByRole('button', { name: 'Thêm vùng' }).click();
  const m = modal(page);
  await m.getByLabel('Mã vùng').fill(`GE${run}`);
  await m.getByLabel('Tên vùng').fill(`Vùng E2E ${run}`);
  await m.getByLabel('Vĩ độ').fill('16.4674');
  await m.getByLabel('Kinh độ').fill('107.5905');
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(m).toBeHidden();
  // Tìm theo mã: CSDL thử tích nhiều vùng từ các lần chạy trước, vùng mới có thể nằm ở trang sau.
  await page.getByRole('searchbox', { name: 'Nhập mã hoặc tên…' }).fill(`GE${run}`);
  await page.getByRole('searchbox', { name: 'Nhập mã hoặc tên…' }).press('Enter');
  const zoneRow = page.locator('.ant-table-tbody tr').filter({ hasText: `GE${run}` });
  await expect(zoneRow).toContainText('200 m');
  await expect(zoneRow).toContainText('Đang dùng');

  // App chấm cách tâm vùng khoảng 2,5 km → chờ duyệt.
  const token = await devToken(request, fullUser);
  const punch = await (await request.post(`${apiUrl}/api/v1/Mobile_Punch`, {
    headers: bearer(token),
    data: { clientEventId: `e2e-${run}`, latitude: 16.49, longitude: 107.5905, accuracyMeters: 15, isMocked: false, deviceInfo: `E2E ${run}` },
  })).json();
  expect(punch.punch.status).toBe('Pending_Review');

  await page.goto('/time/mobile-punches');
  const row = page.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: `E2E ${run}` });
  await expect(row).toContainText('Ngoài vùng');
  await expect(row).toContainText('Chờ duyệt');
  await row.getByRole('button', { name: 'Chấp nhận' }).click();
  await page.locator('.ant-popover:visible').getByRole('button', { name: /OK|Đồng ý|Xác nhận/ }).click();
  await expect(page.getByText('Không tự duyệt lượt chấm công của chính mình (BR-WF-01).')).toBeVisible();
  await expect(row).toContainText('Chờ duyệt');
  expect(errors.filter((e) => !e.includes('403'))).toEqual([]);
});
