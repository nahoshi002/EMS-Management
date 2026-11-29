import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs } from './helpers';

/**
 * ui-gaps 2026-11-22: thẻ trang chủ mở danh sách ĐÃ LỌC đúng điều kiện đếm. Với mỗi thẻ có đường dẫn kèm bộ lọc tới một danh sách phân trang,
 * gọi API danh sách với cùng tham số → tổng số phải bằng số trên thẻ (tài khoản toàn quyền `toanquyen`).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const LIST_API: Record<string, string> = {
  '/rsk/risks': '/api/v1/Risk',
  '/rsk/actions': '/api/v1/Corrective_Action',
  '/case/cases': '/api/v1/Case',
  '/iam/users': '/api/v1/User',
  '/sys/imports': '/api/v1/Import_Batch',
  '/sys/integration': '/api/v1/Integration_Message',
  '/prj/projects': '/api/v1/Project',
  '/pur/requests': '/api/v1/Purchase_Request',
  '/pur/orders': '/api/v1/Purchase_Order',
  '/pay/periods': '/api/v1/Payroll_Period',
  '/fin/requests': '/api/v1/Finance_Request',
  '/fin/debts': '/api/v1/Debt',
  '/ast/equipment': '/api/v1/Equipment',
  '/crm/customers': '/api/v1/Customer',
  '/hr/employees': '/api/v1/Employee',
  '/notifications': '/api/v1/Notification',
  '/eqc/certificates': '/api/v1/Equipment_Certificate',
  '/rsk/incidents': '/api/v1/Incident',
  '/ast/maintenance': '/api/v1/Maintenance_Request',
};

test('số trên thẻ trang chủ = tổng số của danh sách đã lọc mà thẻ mở ra', async ({ request }) => {
  const headers = bearer(await devToken(request, fullUser));
  const dashboard = await (await request.get(`${apiUrl}/api/v1/Me/Dashboard`, { headers })).json();
  const mismatches: string[] = [];
  let checked = 0;
  for (const w of dashboard.widgets as { key: string; value: number | null; link: string | null }[]) {
    if (!w.link?.includes('?') || w.value === null) continue;
    const [path, query] = w.link.split('?');
    const listApi = LIST_API[path];
    if (!listApi) continue;
    const res = await request.get(`${apiUrl}${listApi}?${query}&Page_Size=1`, { headers });
    expect(res.ok(), `${w.key}: ${listApi}?${query} → ${res.status()}`).toBeTruthy();
    const total = (await res.json()).totalCount;
    checked++;
    if (total !== w.value) mismatches.push(`${w.key}: thẻ ${w.value}, danh sách ${total} (${w.link})`);
  }
  expect(checked).toBeGreaterThan(8);
  expect(mismatches).toEqual([]);
});

test('bấm thẻ "Hành động quá hạn" → danh sách mở sẵn bộ lọc Quá hạn', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, fullUser);
  await page.goto('/rsk/actions?Overdue=true');
  await expect(page.getByRole('checkbox', { name: 'Quá hạn' })).toBeChecked();
  await page.goto('/case/cases?Open_Only=true');
  await expect(page.getByText('Đang lọc: Đang mở')).toBeVisible();
  await page.getByText('Đang lọc: Đang mở').locator('..').locator('.anticon-close').click();
  await expect(page.getByText('Đang lọc: Đang mở')).toBeHidden();
  await expect(page).not.toHaveURL(/Open_Only/);
  expect(errors, errors.join('\n')).toEqual([]);
});

test('ô "Yêu cầu bảo trì đang mở" → màn Phiếu bảo trì lọc sẵn Đang mở', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, fullUser);
  await page.goto('/');
  await page.locator('[data-widget="AST.Maintenance_Open"]').click();
  await expect(page).toHaveURL(/\/ast\/maintenance\?Open_Only=true$/);
  await expect(page.getByText('Đang lọc: Đang mở')).toBeVisible();
  await expect(page.locator('.ant-card-head-title', { hasText: 'Phiếu bảo trì' })).toBeVisible();
  expect(errors, errors.join('\n')).toEqual([]);
});
