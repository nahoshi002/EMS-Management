import { expect, test, type Page } from '@playwright/test';
import { collectErrors, employeeWithAccount, loginAs, openMenu, uniqueCode, users } from './helpers';

/** Hộp thoại đang mở (antd giữ các hộp thoại đã đóng trong DOM khi chuyển cảnh). */
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content');
const drawer = (page: Page) => page.locator('.ant-drawer-open .ant-drawer-content');

async function confirmPop(page: Page) {
  await page.locator('.ant-popover:visible').getByRole('button', { name: 'Xác nhận' }).click();
}

test('CRM: tạo khách hàng trên đối tác mới (người phụ trách chọn theo nhân viên) rồi thêm người liên hệ', async ({ page }) => {
  const errors = collectErrors(page);
  const code = uniqueCode('KHE2E');
  await loginAs(page, users.crm);
  await openMenu(page, 'Khách hàng', 'Khách hàng');
  await page.getByRole('button', { name: 'Thêm mới' }).click();

  const m = modal(page);
  await m.getByText('Đối tác mới').click();
  await m.getByLabel('Mã', { exact: true }).fill(code);
  await m.getByLabel('Tên', { exact: true }).fill(`Khách hàng E2E ${code}`);
  await m.getByLabel('Mã số thuế').fill(`E2E${Date.now()}`);
  // Người phụ trách chọn theo nhân viên có tài khoản (chốt 2026-11-13).
  const owner = m.locator('.ant-form-item').filter({ hasText: 'Người phụ trách' });
  await owner.locator('.ant-select-selector').click();
  await owner.locator('input').fill(employeeWithAccount);
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: employeeWithAccount }).first().click();
  await m.getByRole('button', { name: 'Lưu' }).click();

  const d = drawer(page);
  await expect(d.locator('.ant-drawer-title')).toContainText(code);
  await expect(d.getByText('Nháp').first()).toBeVisible();

  await d.getByRole('button', { name: 'Thêm người liên hệ' }).click();
  const c = modal(page);
  await c.getByLabel('Tên', { exact: true }).fill('Người liên hệ E2E');
  await c.getByLabel('Điện thoại').fill(`09${Date.now().toString().slice(-8)}`);
  await c.getByRole('button', { name: 'Lưu' }).click();
  await expect(d.getByRole('cell', { name: 'Người liên hệ E2E' })).toBeVisible();
  expect(errors, errors.join('\n')).toEqual([]);
});

test('RSK: ghi nhận sự cố rồi bắt đầu điều tra', async ({ page }) => {
  const errors = collectErrors(page);
  const text = `Sự cố E2E ${uniqueCode('')}`;
  await loginAs(page, users.prjRsk);
  await openMenu(page, 'Rủi ro', 'Sự cố');
  await page.getByRole('button', { name: 'Thêm mới' }).click();

  const m = modal(page);
  await m.getByLabel('Sự việc').fill(text);
  await m.getByLabel('Ảnh hưởng').fill('Không ảnh hưởng (dữ liệu thử)');
  await m.getByLabel('Phản ứng ban đầu').fill('Ghi nhận để kiểm thử');
  await m.getByRole('button', { name: 'Lưu' }).click();

  const d = drawer(page);
  await expect(d.getByText(text)).toBeVisible();
  await expect(d.getByText('Mới ghi nhận').first()).toBeVisible();
  await d.getByRole('button', { name: 'Bắt đầu điều tra' }).click();
  await confirmPop(page);
  await expect(d.getByText('Đang điều tra').first()).toBeVisible();
  expect(errors, errors.join('\n')).toEqual([]);
});

test('SYS: nhập Nhân viên – bước kiểm tra báo lỗi từng dòng, không ghi, rồi hủy lô', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, users.importer);
  await openMenu(page, 'Quản trị hệ thống', 'Nhập dữ liệu');

  await page.locator('.ant-card').first().locator('.ant-select').click();
  await expect(page.locator('.ant-select-item-option-disabled').first()).toBeVisible(); // loại thiếu quyền bị làm mờ
  await page.locator('.ant-select-item-option').filter({ hasText: /^Employee$/ }).click();
  await expect(page.getByText('Cột của mẫu:')).toBeVisible();

  await page.locator('.ant-card').first().locator('input[type=file]').setInputFiles({
    name: 'e2e-loi.csv', mimeType: 'text/csv', buffer: Buffer.from('Employee_Code,Employee_Name\n,Thiếu mã\n', 'utf8'),
  });
  await page.getByRole('button', { name: 'Tải tệp và kiểm tra' }).click();

  const card = page.locator('.ant-card').first();
  await expect(card.getByText('Đã kiểm tra').first()).toBeVisible();
  await expect(card.getByRole('cell', { name: /Code/ })).toBeVisible();
  await expect(card.getByRole('button', { name: 'Ghi dữ liệu' })).toHaveCount(0); // không có dòng hợp lệ

  const row = page.locator('.ant-card').nth(1).locator('.ant-table-tbody tr').first();
  await expect(row).toContainText('Đã kiểm tra');
  await row.getByRole('button', { name: 'Hủy' }).click();
  await confirmPop(page);
  await expect(row).toContainText('Đã hủy');
  expect(errors, errors.join('\n')).toEqual([]);
});
