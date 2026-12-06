import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode } from './helpers';

/**
 * Công cụ quản trị vượt quyền (chốt 2026-11-28, ADR-0009): không có quyền → bị chặn; mức 1 chỉ xem (mở bản ghi cần lý do, có nhật ký);
 * mức 3 sửa trường kèm lý do, cảnh báo không chạy quy tắc nghiệp vụ, thấy dòng Nhật ký vượt quyền.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

async function userWith(request: APIRequestContext, token: string, run: string, suffix: string, codes: string[]): Promise<string> {
  const h = bearer(token);
  const login = `ovr${suffix}${run}`.toLowerCase();
  const user = await (await request.post(`${apiUrl}/api/v1/User`, { headers: h, data: { loginName: login, type: 'Service' } })).json();
  if (codes.length === 0) return login;
  const permissions = (await (await request.get(`${apiUrl}/api/v1/Permission`, { headers: h })).json()) as { id: string; code: string }[];
  const role = await (await request.post(`${apiUrl}/api/v1/Role`, { headers: h, data: { code: `OVR${suffix}${run}`.slice(0, 30), name: `Vượt quyền ${suffix} ${run}` } })).json();
  const detail = await request.get(`${apiUrl}/api/v1/Role/${role.id}`, { headers: h });
  const put = await request.put(`${apiUrl}/api/v1/Role/${role.id}/Permissions`, {
    headers: { ...h, 'If-Match': detail.headers()['etag'] },
    data: { permissions: permissions.filter((p) => codes.includes(p.code)).map((p) => ({ permissionId: p.id, scopePolicy: 'Company' })) },
  });
  expect(put.ok(), await put.text()).toBeTruthy();
  expect((await request.post(`${apiUrl}/api/v1/User/${user.id}/Roles`, { headers: h, data: { roleId: role.id, scopeType: 'Company', scopeId: null, effectiveFrom: null, effectiveTo: null } })).ok()).toBeTruthy();
  return login;
}

async function openDepartment(page: Page, code: string, reason?: string) {
  await page.goto('/sys/admin-tools');
  const tableSelect = page.getByRole('combobox', { name: 'Bảng dữ liệu' });
  await tableSelect.click();
  await tableSelect.fill('Department –');
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: /^Department – / }).first().click();
  await page.getByPlaceholder('Mã, tên hoặc ID bản ghi').fill(code);
  await page.getByPlaceholder('Mã, tên hoặc ID bản ghi').press('Enter');
  await page.getByRole('row').filter({ hasText: code }).getByRole('button', { name: 'Mở' }).click();
  if (reason) {
    const modal = page.locator('.ant-modal-wrap:visible .ant-modal-content').last();
    await modal.getByLabel('Lý do tra cứu').fill(reason);
    await modal.getByRole('button', { name: 'Mở' }).click();
  }
  return page.locator('.ant-drawer-open .ant-drawer-content').last();
}

test('công cụ quản trị: không quyền bị chặn, mức 1 chỉ xem, mức 3 sửa có lý do và nhật ký', async ({ page, request, browser }) => {
  test.setTimeout(150_000);
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const token = await devToken(request, fullUser);
  const code = `OV${run}`.slice(0, 20);
  const department = await (await request.post(`${apiUrl}/api/v1/Department`, { headers: bearer(token), data: { code, name: 'Khoa nhập sai tên', effectiveFrom: '2020-01-01' } })).json();

  // Không có quyền: API 403, màn hình không mở.
  const nobody = await userWith(request, token, run, 'n', []);
  expect((await request.get(`${apiUrl}/api/v1/Admin_Override/Tables`, { headers: bearer(await devToken(request, nobody)) })).status()).toBe(403);

  // Mức 1: tra cứu, có lý do, không có nút sửa.
  const reader = await userWith(request, token, run, 'r', ['SYS.Override.Read', 'ORG.Department.Read']);
  await loginAs(page, reader);
  let drawer = await openDepartment(page, code, 'Kiểm tra phiếu hỗ trợ');
  await expect(drawer).toContainText('Khoa nhập sai tên');
  await expect(drawer).toContainText('Cần mức 3 để sửa.');
  await expect(drawer.getByRole('button', { name: 'Sửa dữ liệu' })).toHaveCount(0);

  // Mức 3: sửa tên kèm lý do → thấy cảnh báo, lưu, nhật ký có dòng sửa.
  const editor = await userWith(request, token, run, 'e', ['SYS.Override.Edit', 'ORG.Department.Read']);
  // Phiên riêng cho người sửa (token nằm trong localStorage của phiên đầu).
  const context = await browser.newContext();
  page = await context.newPage();
  const editorErrors = collectErrors(page);
  await loginAs(page, editor);
  drawer = await openDepartment(page, code, 'Sửa tên nhập sai');
  await drawer.getByRole('button', { name: 'Sửa dữ liệu' }).click();
  await expect(drawer).toContainText('KHÔNG chạy quy tắc nghiệp vụ');
  const nameRow = drawer.locator('tr').filter({ hasText: 'Department_Name' });
  await nameRow.locator('input, textarea').first().fill('Khoa đúng tên');
  await drawer.getByLabel('Lý do sửa').fill('Nhập sai tên khi thành lập');
  await drawer.getByRole('button', { name: 'Lưu' }).click();
  await expect(page.getByText('Đã sửa và ghi nhật ký vượt quyền.')).toBeVisible();
  await expect(drawer).toContainText('Khoa đúng tên');
  const saved = await (await request.get(`${apiUrl}/api/v1/Department/${department.id}`, { headers: bearer(token) })).json();
  expect(saved.name).toBe('Khoa đúng tên');

  await drawer.locator('.ant-drawer-close').click();
  await page.getByRole('tab', { name: 'Nhật ký vượt quyền' }).click();
  await expect(page.getByRole('row').filter({ hasText: 'Sửa dữ liệu' }).filter({ hasText: 'Nhập sai tên khi thành lập' }).first()).toBeVisible();
  expect(errors).toEqual([]);
  expect(editorErrors).toEqual([]);
  await context.close();
});
