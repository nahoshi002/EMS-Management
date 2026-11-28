import { expect, test, type Page } from '@playwright/test';
import { collectErrors, loginAs, uniqueCode } from './helpers';

/**
 * Chăm sóc khách hàng tự động (chốt 2026-11-14): tạo nhóm động qua giao diện → xem thành viên → tạo chương trình sinh nhật gắn nhóm (nháp) → sửa.
 * Duyệt SYS không thuộc phạm vi test này (cần quy trình "Care_Program" trên LocalDB). Dùng tài khoản thử toàn quyền `toanquyen`.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content');
const drawer = (page: Page) => page.locator('.ant-drawer-open .ant-drawer-content');

test('chương trình chăm sóc: nhóm động, xem thành viên, chương trình sinh nhật nháp', async ({ page }) => {
  const errors = collectErrors(page);
  const run = uniqueCode('');
  await loginAs(page, fullUser);
  await page.goto('/crm/care-programs');

  await page.getByRole('tab', { name: 'Nhóm khách hàng động' }).click();
  await page.getByRole('button', { name: 'Thêm nhóm' }).click();
  const s = modal(page);
  await s.getByLabel('Mã', { exact: true }).fill(`NE${run}`);
  await s.getByLabel('Tên', { exact: true }).fill(`Nhóm E2E ${run}`);
  await s.getByLabel('Không tương tác (ngày)').fill('3650');
  await s.getByRole('button', { name: 'Lưu' }).click();
  // Dữ liệu thử tích lũy (> 20 nhóm): tìm theo mã trước khi kiểm tra dòng.
  await page.locator('.ant-tabs-tabpane-active').getByRole('searchbox').fill(`NE${run}`);
  await page.locator('.ant-tabs-tabpane-active').getByRole('searchbox').press('Enter'); // thanh tìm chung: tìm khi Enter (2026-11-28)
  const segRow = page.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: `NE${run}` });
  await expect(segRow).toContainText('Không tương tác (ngày): 3650');
  await segRow.getByRole('button', { name: 'Thành viên hiện tại' }).click();
  await expect(drawer(page)).toContainText(`Nhóm E2E ${run}`);
  await drawer(page).locator('.ant-drawer-close').click();

  await page.getByRole('tab', { name: 'Chương trình', exact: true }).click();
  await page.getByRole('button', { name: 'Thêm chương trình' }).click();
  const p = modal(page);
  await p.getByLabel('Mã', { exact: true }).fill(`CT${run}`);
  await p.getByLabel('Tên', { exact: true }).fill(`Chúc mừng sinh nhật ${run}`);
  const seg = p.locator('.ant-form-item').filter({ hasText: 'Nhóm động' });
  await seg.locator('.ant-select-selector').click();
  await seg.locator('input').fill(`NE${run}`);
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: `NE${run}` }).first().click();
  await p.getByLabel('Số ngày').fill('3');
  await p.getByLabel('Nội dung mẫu').fill('Chúc {{Contact_Name}} sinh nhật vui vẻ!');
  await p.getByRole('button', { name: 'Lưu' }).click();
  await page.locator('.ant-tabs-tabpane-active').getByRole('searchbox').fill(`CT${run}`);
  await page.locator('.ant-tabs-tabpane-active').getByRole('searchbox').press('Enter');
  const row = page.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: `CT${run}` });
  await expect(row).toContainText('Sinh nhật');
  await expect(row).toContainText(`Nhóm E2E ${run}`);
  await expect(row).toContainText('Nháp');

  await row.getByRole('button', { name: 'Sửa' }).click();
  await modal(page).getByLabel('Số ngày').fill('5');
  await modal(page).getByRole('button', { name: 'Lưu' }).click();
  await expect(row).toContainText('5');
  await row.getByRole('button', { name: 'Các lần chạy' }).click();
  await expect(drawer(page)).toContainText(`Chúc mừng sinh nhật ${run}`);
  expect(errors).toEqual([]);
});

test('khảo sát công khai: mở không cần đăng nhập, mã sai báo không hợp lệ', async ({ page }) => {
  const errors = collectErrors(page);
  await page.goto('/survey/ma-khong-ton-tai');
  await expect(page.getByText('Đường dẫn khảo sát không đúng hoặc không còn hiệu lực.')).toBeVisible();
  await expect(page).toHaveURL(/\/survey\/ma-khong-ton-tai$/); // không chuyển sang đăng nhập
  expect(errors.filter((e) => !e.includes('404'))).toEqual([]);
});
