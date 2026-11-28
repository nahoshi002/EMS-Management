import { expect, test } from '@playwright/test';
import { collectErrors, loginAs } from './helpers';

/**
 * Lọc theo cột + tìm nâng cao (chốt 2026-11-28, ADR-0011) trên màn Đơn vị của dữ liệu mẫu (BGD, KLS, KHC, KNOI, KNGOAI, PTC).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('lọc trên cột Mã, tìm nâng cao theo Tên, lưu và áp bộ lọc đã lưu', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, fullUser);
  await page.goto('/org/departments');
  const rows = page.locator('.ant-table-tbody tr.ant-table-row');
  await expect(rows.first()).toBeVisible();

  // Ô lọc trên cột "Mã": chứa "KN" → Khoa Nội, Khoa Ngoại.
  await page.locator('th').filter({ hasText: 'Mã' }).first().locator('.ant-table-filter-trigger').click();
  await page.locator('.ant-dropdown:visible input').fill('KN');
  await page.locator('.ant-dropdown:visible').getByRole('button', { name: /Lọc$/ }).click();
  await expect(rows).toHaveCount(2);
  await expect(page.getByRole('button', { name: /Tìm nâng cao/ })).toContainText('Tìm nâng cao');

  // Tìm nâng cao: thêm điều kiện Tên chứa "Ngoại" (giữ điều kiện Mã) → 1 dòng; lưu bộ lọc.
  await page.getByRole('button', { name: /Tìm nâng cao/ }).click();
  const drawer = page.locator('.ant-drawer-open .ant-drawer-content').last();
  await drawer.getByRole('button', { name: 'Thêm điều kiện' }).click();
  await drawer.locator('.ant-select-selector').nth(2).click(); // dòng 2: ô Cột (dòng 1 là Mã + điều kiện)
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: /^Tên$/ }).first().click();
  await drawer.getByLabel('Giá trị').last().fill('Ngoại');
  await drawer.getByLabel('Tên bộ lọc').fill('Khoa Ngoại E2E');
  await drawer.getByRole('button', { name: 'Lưu bộ lọc' }).click();
  await drawer.getByRole('button', { name: /Lọc$/ }).click();
  await expect(rows).toHaveCount(1);
  await expect(rows.first()).toContainText('KNGOAI');

  // Xóa lọc → hiện lại mọi đơn vị; áp lại bộ lọc đã lưu → 1 dòng.
  await page.getByRole('button', { name: 'Xóa mọi điều kiện lọc' }).click();
  await expect.poll(() => rows.count()).toBeGreaterThan(2);
  await page.getByRole('button', { name: 'Bộ lọc đã lưu' }).hover();
  await page.getByRole('menuitem', { name: 'Khoa Ngoại E2E' }).click();
  await expect(rows).toHaveCount(1);

  // Xuất Excel áp đúng bộ lọc cột đang dùng: gửi Filter, tệp có đúng 1 dòng dữ liệu.
  const exported = page.waitForResponse((r) => r.url().includes('/api/v1/Export?'));
  await page.getByRole('button', { name: 'Xuất Excel' }).click();
  const response = await exported;
  expect(response.status()).toBe(200);
  expect(decodeURIComponent(response.url())).toContain('Filter=name~Ngoại');
  expect(response.headers()['x-export-rows']).toBe('1');
  expect(errors).toEqual([]);
});
