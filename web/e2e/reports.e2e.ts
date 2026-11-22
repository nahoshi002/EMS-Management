import { expect, test } from '@playwright/test';
import { collectErrors, loginAs } from './helpers';

/** ui-gaps 2026-11-22: báo cáo dạng biểu đồ – mỗi màn mở được, có khung biểu đồ, không lỗi JS (tài khoản toàn quyền). */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const PAGES: [string, string][] = [
  ['/hr/report', 'Nhân sự theo đơn vị (phân công chính)'],
  ['/fin/budget-report', 'Ngân sách so với thực chi'],
  ['/ast/report', 'Thiết bị theo đơn vị'],
  ['/case/report', 'Tỉ lệ đúng hạn SLA'],
  ['/sys/report', 'Số hồ sơ trình theo loại'],
  ['/doc/report', 'Mức hoàn thành'],
  ['/trn/report', 'Từ đăng ký đến đạt'],
  ['/rsk/report', 'Hành động khắc phục'],
  ['/crm/report', 'Các tỉ lệ chính'],
];

test('các trang báo cáo dạng biểu đồ mở được và không lỗi', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, fullUser);
  for (const [path, title] of PAGES) {
    await page.goto(path);
    await expect(page.getByText(title, { exact: true }).first(), path).toBeVisible();
  }
  expect(errors, errors.join('\n')).toEqual([]);
});
