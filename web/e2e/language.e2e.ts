import { expect, test, type APIRequestContext } from '@playwright/test';
import { apiUrl, companyCode, loginAs } from './helpers';

/**
 * Đa ngôn ngữ (ADR-0013, 2026-11-29): đổi VI/EN ở đầu trang → lưu vào tài khoản, giao diện + lỗi từ máy chủ đổi theo; đăng nhập lại (phiên mới)
 * tự theo ngôn ngữ của tài khoản; đổi lại tiếng Việt. Dùng tài khoản riêng (tptc – dữ liệu mẫu dev-seed) để không ảnh hưởng test khác.
 */
const LOGIN = 'tptc';

async function setAccountLanguage(request: APIRequestContext, language: 'vi' | 'en') {
  const token = await (await request.post(`${apiUrl}/api/v1/Auth/Dev-Token`, { data: { companyCode, loginName: LOGIN } })).json();
  await request.put(`${apiUrl}/api/v1/Me/Language`, { headers: { Authorization: `Bearer ${token.accessToken}` }, data: { language } });
}

test.afterEach(async ({ request }) => setAccountLanguage(request, 'vi'));

test('đổi sang English: menu, chữ từ máy chủ và lần đăng nhập sau đều tiếng Anh; đổi lại tiếng Việt', async ({ page, browser, request }) => {
  await loginAs(page, LOGIN);
  await expect(page.locator('.ant-menu').getByText('Trang chủ', { exact: true })).toBeVisible();

  await page.locator('.ant-layout-header').getByText('EN', { exact: true }).click(); // lưu tài khoản rồi tải lại trang
  await expect(page.locator('html')).toHaveAttribute('lang', 'en');
  await expect(page.locator('.ant-menu').getByText('Home', { exact: true })).toBeVisible();
  await expect(page.locator('.ant-menu').getByText('Trang chủ', { exact: true })).toHaveCount(0);

  // Giao diện gửi Accept-Language theo ngôn ngữ đang chọn → lỗi từ máy chủ bằng tiếng Anh.
  const apiCall = page.waitForRequest((r) => r.url().endsWith('/api/v1/Me'));
  await page.reload();
  expect((await apiCall).headers()['accept-language']).toBe('en');
  const token = await (await request.post(`${apiUrl}/api/v1/Auth/Dev-Token`, { data: { companyCode, loginName: LOGIN } })).json();
  const problem = await (await request.get(`${apiUrl}/api/v1/Department/00000000-0000-0000-0000-000000000001`, {
    headers: { Authorization: `Bearer ${token.accessToken}`, 'Accept-Language': 'en' },
  })).json();
  expect(problem.title).toBe('Not found');

  // Phiên mới (máy khác): đăng nhập ở giao diện tiếng Việt → tài khoản đã lưu tiếng Anh nên tự chuyển sang tiếng Anh.
  const other = await browser.newPage();
  await loginAs(other, LOGIN);
  await expect(other.locator('html')).toHaveAttribute('lang', 'en');
  await expect(other.locator('.ant-menu').getByText('Home', { exact: true })).toBeVisible();
  await other.close();

  await page.locator('.ant-layout-header').getByText('VI', { exact: true }).click();
  await expect(page.locator('html')).toHaveAttribute('lang', 'vi');
  await expect(page.locator('.ant-menu').getByText('Trang chủ', { exact: true })).toBeVisible();
});
