import { expect, test, type APIRequestContext } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, users } from './helpers';

/**
 * Thư viện ngôn ngữ (ADR-0013, 2026-12-06) – ca P1: không có SYS.Language.Manage → không thấy menu, mở thẳng đường dẫn bị chặn;
 * có quyền → sửa một chữ web tiếng Anh, API công khai trả bản sửa, rồi bỏ bản sửa.
 */
async function userWith(request: APIRequestContext, codes: string[]): Promise<string> {
  const h = bearer(await devToken(request, users.admin));
  const run = Date.now().toString(36);
  const login = `lang${codes.length}${run}`.toLowerCase();
  const user = await (await request.post(`${apiUrl}/api/v1/User`, { headers: h, data: { loginName: login, type: 'Service' } })).json();
  if (codes.length === 0) return login;
  const permissions = (await (await request.get(`${apiUrl}/api/v1/Permission`, { headers: h })).json()) as { id: string; code: string }[];
  const role = await (await request.post(`${apiUrl}/api/v1/Role`, { headers: h, data: { code: `LANG${run}`.slice(0, 30), name: `Thư viện ngôn ngữ ${run}` } })).json();
  const detail = await request.get(`${apiUrl}/api/v1/Role/${role.id}`, { headers: h });
  const put = await request.put(`${apiUrl}/api/v1/Role/${role.id}/Permissions`, {
    headers: { ...h, 'If-Match': detail.headers()['etag'] },
    data: { permissions: permissions.filter((p) => codes.includes(p.code)).map((p) => ({ permissionId: p.id, scopePolicy: 'Company' })) },
  });
  expect(put.ok(), await put.text()).toBeTruthy();
  expect((await request.post(`${apiUrl}/api/v1/User/${user.id}/Roles`, { headers: h, data: { roleId: role.id, scopeType: 'Company' } })).ok()).toBeTruthy();
  return login;
}

test('không có quyền: không thấy menu và không mở được màn hình', async ({ page, request }) => {
  const login = await userWith(request, []);
  await loginAs(page, login);
  await expect(page.locator('.ant-menu').getByText('Thư viện ngôn ngữ')).toHaveCount(0);
  await page.goto('/sys/languages');
  await expect(page.getByText('Thư viện ngôn ngữ', { exact: true })).toHaveCount(0);
});

test('có quyền: sửa chữ web tiếng Anh, API công khai trả bản sửa, rồi bỏ bản sửa', async ({ page, request }) => {
  const errors = collectErrors(page);
  const login = await userWith(request, ['SYS.Language.Manage']);
  await loginAs(page, login);
  await page.goto('/sys/languages');
  await expect(page.getByText('Thư viện ngôn ngữ', { exact: true }).first()).toBeVisible();

  await page.getByRole('radiogroup', { name: 'Nguồn chữ' }).getByText('Web', { exact: true }).click();
  await page.getByPlaceholder('Tìm theo khóa hoặc nội dung').fill('languageLibrary.onlyEdited');
  await page.getByPlaceholder('Tìm theo khóa hoặc nội dung').press('Enter');
  const row = page.getByRole('row').filter({ hasText: 'languageLibrary.onlyEdited' });
  await expect(row).toContainText('Edited only');
  await row.getByRole('button', { name: 'Sửa' }).click();
  const modal = page.locator('.ant-modal-wrap:visible .ant-modal-content');
  await modal.getByLabel('Bản sửa').fill('Changed items only');
  await modal.getByRole('button', { name: 'Lưu' }).click();
  await expect(row).toContainText('Changed items only');
  await expect(row).toContainText('Đã sửa');

  const published = await (await request.get(`${apiUrl}/api/v1/Public/Translation/web/en`)).json();
  expect(published['languageLibrary.onlyEdited']).toBe('Changed items only');

  await row.getByRole('button', { name: 'Bỏ bản sửa' }).click();
  await page.locator('.ant-popover:visible').getByRole('button', { name: /OK|Đồng ý|Có/ }).click();
  await expect(row).not.toContainText('Changed items only');
  const after = await (await request.get(`${apiUrl}/api/v1/Public/Translation/web/en`)).json();
  expect(after['languageLibrary.onlyEdited']).toBeUndefined();
  expect(errors).toEqual([]);
});
