import { expect, test, type APIRequestContext } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, users } from './helpers';

/**
 * Chấm công khuôn mặt (ADR-0014, 2026-12-06) – giao diện web: màn "Mẫu khuôn mặt" chỉ cho người có TIME.Face.Manage; không có quyền thì không có menu và
 * API trả 403. Luồng chấm/đăng ký/duyệt đầy đủ kiểm ở IntegrationTests (ảnh giả) và Jest của app.
 */
async function userWith(request: APIRequestContext, codes: string[]): Promise<string> {
  const h = bearer(await devToken(request, users.admin));
  const run = Date.now().toString(36);
  const login = `facew${codes.length}${run}`.toLowerCase();
  const user = await (await request.post(`${apiUrl}/api/v1/User`, { headers: h, data: { loginName: login, type: 'Service' } })).json();
  if (codes.length === 0) return login;
  const permissions = (await (await request.get(`${apiUrl}/api/v1/Permission`, { headers: h })).json()) as { id: string; code: string }[];
  const role = await (await request.post(`${apiUrl}/api/v1/Role`, { headers: h, data: { code: `FACEW${run}`.slice(0, 30), name: `Mẫu khuôn mặt ${run}` } })).json();
  const detail = await request.get(`${apiUrl}/api/v1/Role/${role.id}`, { headers: h });
  const put = await request.put(`${apiUrl}/api/v1/Role/${role.id}/Permissions`, {
    headers: { ...h, 'If-Match': detail.headers()['etag'] },
    data: { permissions: permissions.filter((p) => codes.includes(p.code)).map((p) => ({ permissionId: p.id, scopePolicy: 'Company' })) },
  });
  expect(put.ok(), await put.text()).toBeTruthy();
  expect((await request.post(`${apiUrl}/api/v1/User/${user.id}/Roles`, { headers: h, data: { roleId: role.id, scopeType: 'Company' } })).ok()).toBeTruthy();
  return login;
}

test('có quyền: mở Mẫu khuôn mặt, lọc trạng thái; không quyền: không có menu, API 403', async ({ page, browser, request }) => {
  const errors = collectErrors(page);
  const manager = await userWith(request, ['TIME.Face.Manage']);
  await loginAs(page, manager);
  await page.goto('/time/face-profiles');
  await expect(page.getByText('Mẫu khuôn mặt', { exact: true }).first()).toBeVisible();
  await page.locator('.ant-segmented-item').filter({ hasText: 'Tất cả' }).click();
  await expect(page.locator('.ant-table')).toBeVisible();
  expect(errors).toEqual([]);

  const plain = await userWith(request, []);
  expect((await request.get(`${apiUrl}/api/v1/Face_Profile`, { headers: bearer(await devToken(request, plain)) })).status()).toBe(403);
  const other = await browser.newPage(); // phiên mới (trang cũ đang đăng nhập tài khoản khác)
  await loginAs(other, plain);
  await expect(other.locator('.ant-menu').getByText('Mẫu khuôn mặt')).toHaveCount(0);
  await other.close();
});
