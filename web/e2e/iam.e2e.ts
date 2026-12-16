import { expect, test, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode, users } from './helpers';

const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

/**
 * Phân quyền dễ hiểu (chốt 2026-11-14): quyền có tên/mô tả tiếng Việt theo phân hệ, nhãn nhạy cảm, bước xem lại trước khi lưu (cảnh báo quyền nhạy cảm),
 * mẫu vai trò theo sổ 06, quyền hiệu lực của người dùng.
 */
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content');
const drawer = (page: Page) => page.locator('.ant-drawer-open .ant-drawer-content').last();

test('vai trò: tìm quyền theo tên, xem lại có cảnh báo nhạy cảm rồi lưu; áp dụng mẫu sổ 06', async ({ page, request }) => {
  const errors = collectErrors(page);
  const token = await devToken(request, users.admin);
  const code = uniqueCode('VTE');
  const role = await (await request.post(`${apiUrl}/api/v1/Role`, { headers: bearer(token), data: { code, name: `Vai trò E2E ${code}` } })).json();

  await loginAs(page, users.admin);
  await page.goto('/iam/roles');
  await page.getByRole('searchbox').first().fill(code);
  await page.getByRole('searchbox').first().press('Enter');
  await page.locator('.ant-table-tbody tr').filter({ hasText: code }).getByRole('button', { name: 'Quyền của vai trò' }).click();
  const d = drawer(page);
  await d.getByPlaceholder('Tìm theo tên, mô tả hoặc mã quyền…').fill('bảng lương chi tiết');
  await d.getByPlaceholder('Tìm theo tên, mô tả hoặc mã quyền…').press('Enter');
  await d.locator('.ant-collapse-header').filter({ hasText: 'Tiền lương' }).click();
  const line = d.locator('[data-permission="PAY.PayrollLine.Read"]');
  await expect(line).toContainText('Xem bảng lương chi tiết');
  await expect(line).toContainText('Nhạy cảm');
  await line.getByRole('checkbox').check();
  await d.locator('.ant-drawer-extra').getByRole('button', { name: 'Lưu' }).click();
  await expect(modal(page)).toContainText('Có 1 quyền nhạy cảm được thêm');
  await modal(page).getByRole('button', { name: 'Lưu thay đổi' }).click();
  await expect.poll(async () => {
    const saved = await (await request.get(`${apiUrl}/api/v1/Role/${role.id}`, { headers: bearer(token) })).json();
    return saved.permissions.map((p: { permissionCode: string; scopePolicy: string }) => `${p.permissionCode}:${p.scopePolicy}`);
  }).toEqual(['PAY.PayrollLine.Read:Assignment']);

  // Mẫu "Nhân viên" thay lựa chọn: bỏ quyền nhạy cảm, thêm quyền gợi ý – vẫn phải xem lại.
  await d.locator('.ant-drawer-extra').getByRole('button', { name: 'Áp dụng mẫu vai trò' }).click();
  await modal(page).locator('.ant-select-selector').click();
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: 'EMP – Nhân viên' }).click();
  await expect(modal(page)).toContainText('Chấm công & phân ca: Xem; gửi yêu cầu khi phù hợp');
  await modal(page).getByRole('button', { name: 'Áp dụng' }).click();
  await d.locator('.ant-drawer-extra').getByRole('button', { name: 'Lưu' }).click();
  await expect(modal(page)).toContainText('Bỏ 1 quyền');
  await expect(modal(page)).toContainText('Xem bảng lương chi tiết');
  await expect(modal(page)).toContainText(/Thêm \d+ quyền/);
  await modal(page).getByRole('button', { name: /Hủy|Cancel/ }).click();
  expect(errors).toEqual([]);
});

test('người dùng: xem quyền hiệu lực theo phân hệ, phạm vi thực và vai trò nguồn', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, users.admin);
  await page.goto('/iam/users');
  await page.getByRole('searchbox').first().fill('toanquyen');
  await page.getByRole('searchbox').first().press('Enter');
  await page.locator('.ant-table-tbody tr').filter({ hasText: 'toanquyen' }).getByRole('button', { name: 'Vai trò' }).click();
  await page.locator('.ant-drawer-extra').getByRole('button', { name: 'Quyền hiệu lực' }).click();
  const d = drawer(page);
  await d.locator('.ant-collapse-header').filter({ hasText: 'Khách hàng' }).click();
  const read = d.locator('[data-permission="CRM.Customer.Read"]');
  await expect(read).toContainText('Xem khách hàng');
  await expect(read).toContainText('Phạm vi thực: Toàn công ty');
  await expect(read).toContainText('Từ vai trò TOAN_QUYEN');
  expect(errors).toEqual([]);
});

test('KT-01: cấp mật khẩu tạm hiện một lần; phạm vi "Hồ sơ được giao" không còn trong form gán vai trò', async ({ page, request }) => {
  const errors = collectErrors(page);
  const token = await devToken(request, users.admin);
  const login = uniqueCode('mkt').toLowerCase();
  await request.post(`${apiUrl}/api/v1/User`, { headers: bearer(token), data: { loginName: login, type: 'Service' } });

  await loginAs(page, users.admin);
  await page.goto('/iam/users');
  await page.getByRole('searchbox').first().fill(login);
  await page.getByRole('searchbox').first().press('Enter');
  const row = page.locator('.ant-table-tbody tr').filter({ hasText: login });
  await row.getByRole('button', { name: 'Cấp mật khẩu tạm' }).click();
  await page.locator('.ant-popconfirm:visible').getByRole('button', { name: 'Xác nhận' }).click();
  await expect(modal(page)).toContainText(`Mật khẩu tạm của ${login}`);
  await expect(modal(page)).toContainText('chỉ hiện MỘT lần');
  const password = (await modal(page).locator('code').innerText()).trim();
  expect(password).toMatch(/^(?=.*[A-Z])(?=.*[^A-Za-z0-9]).{12}$/);
  await modal(page).getByRole('button', { name: 'Đóng' }).click();

  await row.getByRole('button', { name: 'Vai trò' }).click();
  await page.locator('.ant-drawer-extra').getByRole('button', { name: 'Gán vai trò' }).click();
  await modal(page).locator('.ant-form-item').filter({ hasText: 'Phạm vi' }).locator('.ant-select-selector').click();
  const options = page.locator('.ant-select-dropdown:visible .ant-select-item-option');
  await expect(options).toHaveText(['Toàn công ty', 'Theo đơn vị', 'Bản thân']);
  expect(errors).toEqual([]);
});

test('Tạo tài khoản nhân viên (chốt 2026-12-10): chọn nhân viên, mật khẩu tạm hiện một lần, danh sách lọc tới tài khoản mới; mật khẩu tự nhập yếu bị chặn', async ({ page, request }) => {
  const errors = collectErrors(page);
  const token = await devToken(request, users.admin);
  const code = uniqueCode('TKE');
  // Dữ liệu thử: nhân viên do tài khoản toàn quyền tạo (Quản trị kỹ thuật không có quyền nhân sự – AC12).
  const employee = await (await request.post(`${apiUrl}/api/v1/Employee`, { headers: bearer(await devToken(request, fullUser)), data: { code, name: `Tài khoản E2E ${code}` } })).json();
  const login = code.toLowerCase();

  await loginAs(page, users.admin);
  await page.goto('/iam/users');
  await page.getByRole('button', { name: 'Thêm mới' }).click();
  const m = modal(page);
  await expect(m).toContainText('Tạo tài khoản nhân viên');
  // Quản trị kỹ thuật không có quyền xem hồ sơ nhân viên (AC12) nhưng vẫn tra cứu được mã + họ tên qua tra cứu gọn của IAM (chốt 2026-12-10).
  const employeeBox = m.locator('[data-testid="account-employee"]');
  await employeeBox.click();
  await page.keyboard.type(code);
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: code }).click();
  await expect(employeeBox).toContainText(`Tài khoản E2E ${code}`);
  await m.getByLabel('Tên đăng nhập').fill(login);

  // Tự nhập: mật khẩu yếu và không khớp bị chặn ngay trên form.
  await m.getByText('Tự nhập mật khẩu').click();
  await m.getByLabel('Mật khẩu', { exact: true }).fill('abc12345');
  await m.getByLabel('Nhập lại mật khẩu').fill('abc');
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(m).toContainText('Mật khẩu chưa đạt chính sách.');
  await expect(m).toContainText('Hai mật khẩu không khớp.');

  // Hệ thống sinh: hiện một lần, đạt chính sách.
  await m.getByText('Hệ thống tạo mật khẩu tạm').click();
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(modal(page)).toContainText(`Đã tạo tài khoản ${login}`);
  const password = (await modal(page).locator('[data-testid="created-password"] code').innerText()).trim();
  expect(password).toMatch(/^(?=.*[A-Z])(?=.*[^A-Za-z0-9]).{12}$/);
  await modal(page).getByRole('button', { name: 'Đóng' }).click();
  await expect(page.locator('.ant-table-tbody tr').filter({ hasText: login })).toHaveCount(1);
  expect(employee.id).toBeTruthy();

  // Nhân viên vừa có tài khoản: tra cứu lại thấy "đã có tài khoản", không chọn được.
  await page.getByRole('button', { name: 'Thêm mới' }).click();
  await modal(page).locator('[data-testid="account-employee"]').click();
  await page.keyboard.type(code);
  const again = page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: code });
  await expect(again).toContainText('đã có tài khoản');
  await expect(again).toHaveClass(/ant-select-item-option-disabled/);
  await page.keyboard.press('Escape');
  expect(errors).toEqual([]);
});
