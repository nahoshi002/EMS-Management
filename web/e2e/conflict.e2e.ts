import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode } from './helpers';

/**
 * BR-DATA-02 / ui-gaps 2026-11-22: form sửa rủi ro (FormModal có versioned) – người khác sửa trong lúc mình đang mở form → 412 → bảng so sánh,
 * lưu đè bằng Row_Version mới. Tài khoản thử toàn quyền `toanquyen` trên LocalDB; rủi ro thử để lại.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('sửa rủi ro trùng lúc người khác sửa: hiện bảng so sánh, lưu đè giữ nội dung của tôi', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, fullUser));
  const me = await (await request.get(`${apiUrl}/api/v1/Me`, { headers })).json();
  const body = { name: 'Rủi ro E2E xung đột', ownerUserId: me.userId, context: 'Bối cảnh gốc', cause: 'Nguyên nhân gốc', consequence: 'Hậu quả gốc' };
  const created = await (await request.post(`${apiUrl}/api/v1/Risk`, { headers, data: { code: uniqueCode('RX'), ...body } })).json();
  const id = created.risk.id as string;

  await loginAs(page, fullUser);
  await page.goto(`/rsk/risks?open=${id}`);
  const drawer = page.locator('.ant-drawer-open .ant-drawer-content');
  await drawer.getByRole('button', { name: 'Sửa', exact: true }).click();
  const modal = page.locator('.ant-modal-wrap:visible .ant-modal-content');
  await modal.getByLabel('Bối cảnh').fill('Bối cảnh của tôi');

  // Người khác sửa trong lúc form đang mở.
  const other = await request.patch(`${apiUrl}/api/v1/Risk/${id}`, {
    headers: { ...headers, 'If-Match': `"${created.risk.rowVersion}"` }, data: { ...body, context: 'Bối cảnh người khác' },
  });
  expect(other.status(), await other.text()).toBe(200);

  await modal.getByRole('button', { name: 'Lưu' }).click();
  await expect(modal.getByText('Hồ sơ đã được người khác thay đổi')).toBeVisible();
  const row = modal.locator('.ant-table-row').filter({ hasText: 'Bối cảnh' });
  await expect(row).toContainText('Bối cảnh người khác');
  await expect(row).toContainText('Bối cảnh của tôi');
  await modal.getByRole('button', { name: 'Lưu đè bằng nội dung của tôi' }).click();
  await expect(modal).toBeHidden();

  const saved = await (await request.get(`${apiUrl}/api/v1/Risk/${id}`, { headers })).json();
  expect(saved.content.context).toBe('Bối cảnh của tôi');
  // Lỗi 412 lần đầu là chủ ý (hiện bảng so sánh) – bỏ qua dòng console về yêu cầu bị từ chối.
  expect(errors.filter((e) => !e.includes('412')), errors.join('\n')).toEqual([]);
});
