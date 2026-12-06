import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, users } from './helpers';

/**
 * Nền tối (chủ dự án 2026-12-06): nút Sáng/Tối/Theo máy ở đầu trang → giao diện đổi ngay, lưu vào tài khoản; phiên mới (máy khác) tự theo
 * chế độ của tài khoản. Tài khoản riêng của lần chạy để không ảnh hưởng test khác.
 */
test('chọn Tối: trang tối ngay, phiên mới theo tài khoản; chọn Sáng trở lại', async ({ page, browser, request }) => {
  const errors = collectErrors(page);
  const login = `theme${Date.now().toString(36)}`;
  const admin = bearer(await devToken(request, users.admin));
  expect((await request.post(`${apiUrl}/api/v1/User`, { headers: admin, data: { loginName: login, type: 'Service' } })).ok()).toBeTruthy();

  await loginAs(page, login);
  const header = page.locator('.ant-layout-header');
  await header.locator('.ant-segmented-item').filter({ hasText: 'Tối' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  const background = await page.locator('.ant-layout').first().evaluate((el) => getComputedStyle(el).backgroundColor);
  expect(background).not.toBe('rgb(243, 245, 249)'); // không còn nền sáng #f3f5f9

  await expect.poll(async () => (await (await request.get(`${apiUrl}/api/v1/Me`, { headers: bearer(await devToken(request, login)) })).json()).theme)
    .toBe('dark');

  const other = await browser.newPage({ colorScheme: 'light' });
  await loginAs(other, login);
  await expect(other.locator('html')).toHaveAttribute('data-theme', 'dark');
  await other.close();

  await header.locator('.ant-segmented-item').filter({ hasText: 'Sáng' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'light');
  expect(errors).toEqual([]);
});
