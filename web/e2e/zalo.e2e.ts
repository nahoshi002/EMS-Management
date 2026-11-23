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
