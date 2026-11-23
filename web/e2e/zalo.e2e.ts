import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs } from './helpers';

/**
 * Kết nối Zalo OA (tài liệu Zalo OA OpenAPI, 2026-11-23): trang Tin SMS / Zalo OA hiện thẻ trạng thái kết nối, không bao giờ trả token.
 * Máy dev không đặt Channels:Zalo:AppId/SecretKey → thẻ cảnh báo chưa cấu hình, API kết nối từ chối (không gọi Zalo).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('Zalo OA: thẻ kết nối hiển thị trạng thái, chưa cấu hình ứng dụng thì không kết nối được', async ({ page, request }) => {
  const errors = collectErrors(page);
  const token = await devToken(request, fullUser);
  const status = await (await request.get(`${apiUrl}/api/v1/Zalo_OA_Connection`, { headers: bearer(token) })).json();
  expect(status).not.toHaveProperty('accessToken');
  expect(status).not.toHaveProperty('refreshToken');
  expect(status.appConfigured).toBe(false);
  const connect = await request.post(`${apiUrl}/api/v1/Zalo_OA_Connection/Connect`, { headers: bearer(token), data: { refreshToken: 'abc', oaId: null } });
  expect(connect.status()).toBe(400);

  await loginAs(page, fullUser);
  await page.goto('/eml/channel-messages');
  const card = page.locator('.ant-card').filter({ hasText: 'Kết nối Zalo OA' });
  await expect(card).toBeVisible();
  await expect(card.getByText('Máy chủ chưa cấu hình ứng dụng Zalo')).toBeVisible();
  await expect(card.getByText(/^(Chưa kết nối|Đang kết nối|Cần kết nối lại)$/)).toBeVisible();
  await expect(page.getByText('Tin SMS / Zalo OA', { exact: true }).last()).toBeVisible();
  expect(errors).toEqual([]);
});

test('Zalo OA: cấu hình máy chủ, mẫu ZBS, người quan tâm OA và kênh Zalo mẫu khi gửi tin', async ({ page, request }) => {
  const errors = collectErrors(page);
  // Webhook công khai: máy dev chưa đặt khóa webhook → 401 (không nhận sự kiện không ký).
  const hook = await request.post(`${apiUrl}/api/v1/Public/Zalo/Webhook`, { data: { app_id: '1', event_name: 'follow', timestamp: '1' } });
  expect(hook.status()).toBe(401);
  const token = await devToken(request, fullUser);
  const options = await request.get(`${apiUrl}/api/v1/Zalo_Follower/Template_Options`, { headers: bearer(token) });
  expect(options.status()).toBe(200);

  await loginAs(page, fullUser);
  await page.goto('/eml/channel-messages');
  const oa = page.locator('.ant-card').filter({ hasText: 'Kết nối Zalo OA' }).first();
  await expect(oa.getByText('Khóa webhook (OA Secret Key)')).toBeVisible();
  await expect(oa.getByText('/api/v1/Public/Zalo/Webhook')).toBeVisible();
  const templates = page.locator('.ant-card').filter({ hasText: 'Mẫu tin ZBS (tính phí theo tin)' });
  await expect(templates).toBeVisible();
  await expect(templates.getByRole('button', { name: 'Đồng bộ từ Zalo' })).toBeVisible();
  await page.screenshot({ path: 'test-results/zalo-channel-page.png', fullPage: true });

  await page.goto('/crm/zalo-followers');
  await expect(page.getByText('Người quan tâm Zalo OA').first()).toBeVisible();
  await expect(page.getByPlaceholder('Tìm theo id, tên hoặc số đã chia sẻ')).toBeVisible();

  // Chương trình chăm sóc: chọn kênh Zalo mẫu → phải chọn mẫu ZBS.
  await page.goto('/crm/care-programs');
  await page.getByRole('button', { name: 'Thêm chương trình' }).click();
  const modal = page.locator('.ant-modal-wrap:visible .ant-modal-content');
  await modal.locator('.ant-form-item').filter({ hasText: /^Kênh/ }).locator('.ant-select-selector').click();
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: 'Zalo mẫu (ZBS)' }).first().click();
  await expect(modal.locator('.ant-form-item').filter({ hasText: 'Mẫu ZBS' }).first()).toBeVisible();
  await page.screenshot({ path: 'test-results/zalo-program-form.png' });
  expect(errors).toEqual([]);
});
