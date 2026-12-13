import { expect, type APIRequestContext, type Locator, type Page } from '@playwright/test';

export const apiUrl = process.env.E2E_API_URL ?? 'http://localhost:5080';
export const companyCode = process.env.E2E_COMPANY ?? 'NAH';

/** Tài khoản thử trên LocalDB (xem memory/README): mỗi tài khoản đại diện một nhóm quyền. */
export const users = {
  admin: 'admin', // IAM/ORG + toàn bộ SYS
  crm: 'xl8889', // CRM/CASE/EML
  prjRsk: 'rm95984', // PRJ/RSK/CASE
  importer: 'nhap24467', // nhập Nhân viên
} as const;

/** Nhân viên có tài khoản đang hoạt động (chọn người phụ trách/hướng dẫn theo nhân viên – chốt 2026-11-13). */
/**
 * Máy chấm công khi API chạy trong Docker (bộ e2e – scripts/e2e-docker.mjs): API thấy yêu cầu từ máy này dưới IP cổng mạng Docker
 * (không phải 127.0.0.1), và với tới máy giả lập (chỉ nghe 127.0.0.1) qua host.docker.internal = 192.168.65.254. Chạy API trực tiếp thì cả hai là 127.0.0.1.
 */
export const clockPushIp = process.env.E2E_CLOCK_PUSH_IP ?? '127.0.0.1';
export const clockSimulatorHost = process.env.E2E_CLOCK_SIM_HOST ?? '127.0.0.1';

export const employeeWithAccount = process.env.E2E_EMPLOYEE_WITH_ACCOUNT ?? 'NV58450';

/** Đăng nhập Dev-Token qua giao diện (phiên lưu sessionStorage nên mỗi test đăng nhập lại). */
export async function loginAs(page: Page, loginName: string): Promise<void> {
  await page.goto('/login');
  await page.getByLabel('Mã công ty').fill(companyCode);
  await page.getByLabel('Tên đăng nhập').fill(loginName);
  await page.locator('form').getByRole('button', { name: 'Đăng nhập' }).click(); // nút trong form Dev-Token (ngoài form là nút OIDC)
  await expect(page).not.toHaveURL(/\/login/);
  await expect(page.getByText(loginName).first()).toBeVisible();
}

/** Mở một mục menu bên trái (tự mở nhóm nếu đang thu gọn). */
export async function openMenu(page: Page, group: string | null, item: string): Promise<void> {
  // Nhóm và mục con có thể trùng tên ("Khách hàng", "Dự án") → phân biệt bằng class của antd.
  const scope = group
    ? page.locator('.ant-menu-submenu').filter({ has: page.locator('> .ant-menu-submenu-title', { hasText: new RegExp(`^${group}$`) }) })
    : page.locator('.ant-menu').first();
  if (group && !(await scope.evaluate((el) => el.classList.contains('ant-menu-submenu-open')))) {
    await scope.locator('> .ant-menu-submenu-title').click();
  }
  await scope.locator('.ant-menu-item').filter({ hasText: new RegExp(`^${item}$`) }).first().click();
}

/**
 * Gõ từ khóa vào ô tìm của thanh công cụ danh sách trong phạm vi (trang hoặc tab đang mở) – dữ liệu thử tích lũy qua nhiều lần chạy làm dòng vừa tạo
 * có thể nằm ở trang 2.
 */
export async function searchList(scope: Page | Locator, text: string): Promise<void> {
  // Bảng gọn (ClientTable) chỉ hiện ô tìm khi có hơn 10 dòng: CSDL mới nạp mẫu thì mọi dòng đã ở trang 1, không cần tìm.
  await scope.locator('.ant-table-tbody').first().waitFor();
  const box = scope.locator('.ems-toolbar input').first();
  if (await box.count() === 0) return;
  await box.fill(text);
  await box.press('Enter');
}

/** Ghi lỗi console/trang để test khẳng định không có lỗi JS khi thao tác. */
export function collectErrors(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => { if (m.type() === 'error') errors.push(`${m.text()} @ ${m.location().url}`); });
  return errors;
}

export async function devToken(request: APIRequestContext, loginName: string): Promise<string> {
  const res = await request.post(`${apiUrl}/api/v1/Auth/Dev-Token`, { data: { companyCode, loginName } });
  expect(res.status()).toBe(200);
  return ((await res.json()) as { accessToken: string }).accessToken;
}

export const bearer = (token: string) => ({ Authorization: `Bearer ${token}` });

/** Mã duy nhất cho dữ liệu tạo trong test (dữ liệu thử để lại trên LocalDB). */
export const uniqueCode = (prefix: string) => `${prefix}${Date.now().toString(36).toUpperCase()}`;
