import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode, searchList } from './helpers';

/**
 * Xung đột phiên bản trên form đọc lại bản mới từ danh sách (loại văn bản không có API đọc theo id) – BR-DATA-02.
 * Tài khoản thử toàn quyền `toanquyen`; loại văn bản thử để lại trên LocalDB.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('sửa loại văn bản trùng lúc người khác sửa: bảng so sánh, lấy bản mới rồi lưu', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, fullUser));
  const code = uniqueCode('LV').slice(0, 20);
  const created = await (await request.post(`${apiUrl}/api/v1/Document_Type`, { headers, data: { code, name: 'Loại E2E', symbol: 'E2E', retentionYears: 5 } })).json();

  await loginAs(page, fullUser);
  await page.goto('/doc/types');
  await page.locator('.ant-table-row').filter({ hasText: code }).getByRole('button', { name: 'Sửa' }).click();
  const modal = page.locator('.ant-modal-wrap:visible .ant-modal-content');
  await modal.getByLabel('Tên loại').fill('Tên của tôi');

  const other = await request.patch(`${apiUrl}/api/v1/Document_Type/${created.id}`, {
    headers: { ...headers, 'If-Match': `"${created.rowVersion}"` }, data: { code, name: 'Tên người khác', symbol: 'E2E', retentionYears: 10 },
  });
  expect(other.status(), await other.text()).toBe(200);

  await modal.getByRole('button', { name: 'Lưu' }).click();
  await expect(modal.getByText('Hồ sơ đã được người khác thay đổi')).toBeVisible();
  await expect(modal.locator('.ant-table-row').filter({ hasText: 'Tên người khác' })).toContainText('Tên của tôi');
  await modal.getByRole('button', { name: 'Lấy bản mới vào biểu mẫu' }).click();
  await expect(modal.getByLabel('Tên loại')).toHaveValue('Tên người khác');
  await modal.getByLabel('Tên loại').fill('Tên sau khi xem lại');
  await modal.getByRole('button', { name: 'Lưu' }).click();
  await expect(modal).toBeHidden();

  const types = (await (await request.get(`${apiUrl}/api/v1/Document_Type?Include_Inactive=true`, { headers })).json()) as { id: string; name: string; retentionYears: number }[];
  const saved = types.find((t) => t.id === created.id)!;
  expect([saved.name, saved.retentionYears]).toEqual(['Tên sau khi xem lại', 10]);
  expect(errors.filter((e) => !e.includes('412')), errors.join('\n')).toEqual([]);
});

test('sửa vùng chấm công trùng lúc người khác sửa: so sánh bán kính, lưu đè bằng nội dung của tôi', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, fullUser));
  const code = uniqueCode('VZ').slice(0, 20);
  const body = { code, name: 'Vùng E2E', latitude: 16.4675, longitude: 107.5906, radiusMeters: 150, departmentId: null };
  const created = await (await request.post(`${apiUrl}/api/v1/Attendance_Geofence`, { headers, data: body })).json();

  await loginAs(page, fullUser);
  await page.goto('/time/geofences');
  await searchList(page, code);
  await page.locator('.ant-table-row').filter({ hasText: code }).getByRole('button', { name: 'Sửa' }).click();
  const modal = page.locator('.ant-modal-wrap:visible .ant-modal-content');
  await modal.getByLabel('Bán kính (m)').fill('300');

  const other = await request.patch(`${apiUrl}/api/v1/Attendance_Geofence/${created.id}`, {
    headers: { ...headers, 'If-Match': `"${created.rowVersion}"` }, data: { ...body, radiusMeters: 500 },
  });
  expect(other.status(), await other.text()).toBe(200);

  await modal.getByRole('button', { name: 'Lưu' }).click();
  const row = modal.locator('.ant-table-row').filter({ hasText: 'Bán kính (m)' });
  await expect(row).toContainText('500');
  await expect(row).toContainText('300');
  await modal.getByRole('button', { name: 'Lưu đè bằng nội dung của tôi' }).click();
  await expect(modal).toBeHidden();

  const zones = (await (await request.get(`${apiUrl}/api/v1/Attendance_Geofence?Include_Inactive=true`, { headers })).json()) as { id: string; radiusMeters: number }[];
  expect(zones.find((z) => z.id === created.id)!.radiusMeters).toBe(300);
  expect(errors.filter((e) => !e.includes('412')), errors.join('\n')).toEqual([]);
});
