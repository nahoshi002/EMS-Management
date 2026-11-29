import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, companyCode, devToken, uniqueCode, users } from './helpers';

/**
 * KT-01 (chốt 2026-11-22): đăng nhập web qua máy chủ OIDC của EMS (mã ủy quyền + PKCE) – mật khẩu tạm buộc đổi ở lần đầu,
 * đăng xuất khỏi máy chủ, khóa tài khoản chặn phiên đang mở, sai 5 lần thì tạm khóa.
 * Vite dev chạy chế độ dev-token nên đi qua nút "Đăng nhập bằng tài khoản EMS" (bản triển khai chỉ có nút này).
 */
const NEW_PASSWORD = 'E2e!Moi2026';

async function newAccount(request: APIRequestContext): Promise<{ id: string; login: string; password: string; admin: string }> {
  const admin = await devToken(request, users.admin);
  const login = uniqueCode('oidc').toLowerCase();
  const created = await request.post(`${apiUrl}/api/v1/User`, { headers: bearer(admin), data: { loginName: login, type: 'Service' } });
  expect(created.status()).toBe(201);
  const { id } = (await created.json()) as { id: string };
  const issued = await request.post(`${apiUrl}/api/v1/User/${id}/Temporary_Password`, { headers: bearer(admin) });
  expect(issued.status()).toBe(200);
  return { id, login, password: ((await issued.json()) as { password: string }).password, admin };
}

/** Từ trang /login của SPA sang trang đăng nhập của máy chủ rồi gửi form. */
async function signInOnServer(page: Page, login: string, password: string): Promise<void> {
  await page.goto('/login');
  await page.getByRole('button', { name: 'Đăng nhập bằng tài khoản EMS' }).click();
  await expect(page.getByRole('heading', { name: 'Đăng nhập EMS' })).toBeVisible();
  await expect(page).toHaveURL(/\/account\/login/);
  await page.getByLabel('Mã công ty').fill(companyCode);
  await page.getByLabel('Tên đăng nhập').fill(login);
  await page.getByLabel('Mật khẩu').fill(password);
  await page.getByRole('button', { name: 'Đăng nhập' }).click();
}

async function openUserMenu(page: Page, login: string): Promise<void> {
  await page.locator('.ant-layout-header').getByText(login, { exact: true }).hover();
}

test('đăng nhập OIDC: mật khẩu tạm buộc đổi, vào trang chủ, có menu đổi mật khẩu, đăng xuất khỏi máy chủ', async ({ page, request }) => {
  const errors = collectErrors(page);
  const { login, password } = await newAccount(request);

  await signInOnServer(page, login, password);
  // Lần đầu (mật khẩu tạm) → trang đổi mật khẩu; mật khẩu mới phải đạt chính sách.
  await expect(page.getByRole('heading', { name: 'Đổi mật khẩu' })).toBeVisible();
  await page.getByLabel('Mật khẩu hiện tại').fill(password);
  await page.getByLabel('Mật khẩu mới', { exact: true }).fill('yeu');
  await page.getByLabel('Nhập lại mật khẩu mới').fill('yeu');
  await page.getByRole('button', { name: 'Đổi mật khẩu' }).click();
  await expect(page.locator('.msg.error')).toBeVisible();
  await page.getByLabel('Mật khẩu hiện tại').fill(password);
  await page.getByLabel('Mật khẩu mới', { exact: true }).fill(NEW_PASSWORD);
  await page.getByLabel('Nhập lại mật khẩu mới').fill(NEW_PASSWORD);
  await page.getByRole('button', { name: 'Đổi mật khẩu' }).click();

  // Máy chủ cấp mã → /auth/callback đổi lấy token → trang chủ của SPA.
  await expect(page).toHaveURL((u) => u.pathname === '/');
  await expect(page.locator('.ant-layout-header').getByText(login, { exact: true })).toBeVisible();
  const stored = await page.evaluate(() => JSON.parse(sessionStorage.getItem('ems.token') ?? '{}') as Record<string, string>);
  expect(stored.refreshToken).toBeTruthy();
  expect(stored.accessToken.split('.')).toHaveLength(5); // JWE của OpenIddict, không phải Dev-Token

  await openUserMenu(page, login);
  await expect(page.getByRole('menuitem', { name: 'Đổi mật khẩu' })).toBeVisible();
  await page.getByRole('menuitem', { name: 'Đăng xuất' }).click();
  await expect(page).toHaveURL(/\/login$/);

  // Đã đăng xuất khỏi máy chủ: đăng nhập lại phải nhập mật khẩu (mật khẩu mới), không đổi lần nữa.
  await signInOnServer(page, login, NEW_PASSWORD);
  await expect(page.locator('.ant-layout-header').getByText(login, { exact: true })).toBeVisible();
  expect(errors).toEqual([]);
});

test('khóa tài khoản khi đang đăng nhập → yêu cầu kế tiếp bị từ chối, về trang đăng nhập', async ({ page, request }) => {
  const { id, login, password, admin } = await newAccount(request);
  await signInOnServer(page, login, password);
  await page.getByLabel('Mật khẩu hiện tại').fill(password);
  await page.getByLabel('Mật khẩu mới', { exact: true }).fill(NEW_PASSWORD);
  await page.getByLabel('Nhập lại mật khẩu mới').fill(NEW_PASSWORD);
  await page.getByRole('button', { name: 'Đổi mật khẩu' }).click();
  await expect(page.locator('.ant-layout-header').getByText(login, { exact: true })).toBeVisible();

  const user = await (await request.get(`${apiUrl}/api/v1/User/${id}`, { headers: bearer(admin) })).json();
  const locked = await request.post(`${apiUrl}/api/v1/User/${id}/Lock`, {
    headers: { ...bearer(admin), 'If-Match': `"${user.rowVersion}"` },
    data: { reason: 'Kiểm thử E2E KT-01' },
  });
  expect(locked.status()).toBe(200);

  await page.goto('/me/profile'); // tải lại → GET /Me với token cũ → 401
  await expect(page).toHaveURL(/\/login/);
  await expect(page.getByText('Phiên đăng nhập đã hết hạn')).toBeVisible();
});

test('sai mật khẩu: báo số lần còn lại, sai 5 lần thì tạm khóa', async ({ page, request }) => {
  const { login } = await newAccount(request);
  for (let i = 1; i <= 5; i++) {
    if (i === 1) await signInOnServer(page, login, `Sai!${i}abc`);
    else {
      await page.getByLabel('Mật khẩu').fill(`Sai!${i}abc`);
      await page.getByRole('button', { name: 'Đăng nhập' }).click();
    }
    if (i < 5) await expect(page.locator('.msg.error')).toContainText(`Còn ${5 - i} lần thử`);
  }
  await expect(page.locator('.msg.error')).toContainText('Tài khoản tạm khóa do nhập sai mật khẩu nhiều lần');
  await expect(page).toHaveURL(/\/account\/login/);
});
