import { expect, test, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode } from './helpers';

/**
 * ui-gaps #6 (FR-INV-004/005): phiếu xuất chọn lô có sẵn (gợi ý theo vật tư) và trừ giữ chỗ còn mở; sửa phiếu nháp không làm mất lô.
 * Dữ liệu (kho, vật tư theo lô, phiếu nhập tạo lô, giữ chỗ) lập qua API bằng tài khoản thử toàn quyền `toanquyen` trên LocalDB.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content');
const drawer = (page: Page) => page.locator('.ant-drawer-open .ant-drawer-content');

async function pick(page: Page, scope: ReturnType<typeof modal>, placeholderOrLabel: string, text: string) {
  const select = scope.locator('.ant-select').filter({ has: page.locator(`.ant-select-selection-placeholder:text-is("${placeholderOrLabel}")`) }).first();
  await select.click();
  await page.keyboard.type(text);
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: text }).first().click();
}

test('chứng từ kho: xuất theo lô có sẵn + trừ giữ chỗ; sửa nháp giữ nguyên lô', async ({ page, request }) => {
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const headers = bearer(await devToken(request, fullUser));
  const post = async (path: string, data: unknown, extra: Record<string, string> = {}) => {
    const res = await request.post(`${apiUrl}/api/v1${path}`, { headers: { ...headers, ...extra }, data });
    expect(res.status(), `${path}: ${await res.text()}`).toBeLessThan(300);
    return res.json();
  };
  const departments = await (await request.get(`${apiUrl}/api/v1/Department?Status=Active&Page_Size=50`, { headers })).json();
  const department = departments.items[0];
  const warehouse = await post('/Warehouse', { departmentId: department.id, code: `KE${run}`, name: `Kho E2E ${run}` });
  const item = (await post('/Item', { code: `LO${run}`, name: 'Thuốc thử E2E', baseUnit: 'Lọ', trackingType: 'Lot' })).item;
  const lot = `L${run}`;
  const receipt = await post('/Stock_Movement', {
    type: 'Receipt', warehouseId: warehouse.id, number: `NK${run}`, occurredAt: new Date().toISOString(),
    lines: [{ itemId: item.id, quantity: 10, lotNumber: lot, expiryDate: '2030-12-31' }],
  });
  await post(`/Stock_Movement/${receipt.movement.id}/Submit`, null, { 'If-Match': `"${receipt.movement.rowVersion}"` });
  const reservation = await post('/Stock_Reservation', { warehouseId: warehouse.id, itemId: item.id, quantity: 3, departmentId: department.id });

  await loginAs(page, fullUser);
  await page.goto('/inv/movements');
  await page.getByRole('button', { name: 'Thêm mới' }).click();
  const m = modal(page);
  await m.locator('.ant-select').first().click(); // Loại chứng từ
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: /^Xuất$/ }).click();
  await m.getByLabel('Số chứng từ').fill(`XK${run}`);
  await m.getByLabel('Kho', { exact: true }).click();
  await page.keyboard.type(`KE${run}`);
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: `KE${run}` }).click();
  await pick(page, m, 'Vật tư', `LO${run}`);
  await m.getByPlaceholder('Số lượng').fill('3');
  // Ô số lô gợi ý lô có sẵn kèm hạn dùng.
  await m.getByRole('combobox', { name: 'Số lô (chọn hoặc nhập mới)' }).click();
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: `${lot} · Hạn dùng 31/12/2030` }).click();
  await m.getByRole('combobox', { name: 'Trừ giữ chỗ' }).click();
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: 'Còn giữ 3' }).click();
  await m.getByRole('button', { name: 'Lưu' }).click();

  const d = drawer(page);
  await expect(d.locator('.ant-table-tbody')).toContainText(lot); // cột lô hiện số lô thay vì mã rút gọn
  await d.getByRole('button', { name: 'Ghi sổ' }).click();
  await page.locator('.ant-popover:visible').getByRole('button', { name: 'Xác nhận' }).click();
  await expect(d.locator('.ant-descriptions')).toContainText('Đã ghi sổ');
  const reservations = await (await request.get(`${apiUrl}/api/v1/Stock_Reservation?Warehouse_ID=${warehouse.id}`, { headers })).json();
  const consumed = reservations.find((r: { reservation: { id: string } }) => r.reservation.id === reservation.reservation.id);
  expect(consumed.reservation.status).toBe('Consumed');
  await d.locator('.ant-drawer-close').click();

  // Sửa phiếu xuất nháp (lập qua API theo số lô): đổi số lượng, không nhập lại lô → vẫn lưu được và giữ lô.
  const draft = await post('/Stock_Movement', {
    type: 'Issue', warehouseId: warehouse.id, number: `XN${run}`, occurredAt: new Date().toISOString(), lines: [{ itemId: item.id, quantity: 1, lotNumber: lot }],
  });
  await page.getByRole('searchbox').first().fill(`XN${run}`);
  await page.keyboard.press('Enter');
  await page.locator('.ant-table-tbody tr').filter({ hasText: `XN${run}` }).getByRole('button', { name: 'Chi tiết' }).click();
  await d.getByRole('button', { name: 'Sửa' }).click();
  await expect(m.locator('.ant-select-auto-complete .ant-select-selection-placeholder')).toHaveText(lot);
  await m.getByPlaceholder('Số lượng').fill('2');
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(m).toBeHidden();
  const saved = await (await request.get(`${apiUrl}/api/v1/Stock_Movement/${draft.movement.id}`, { headers })).json();
  expect(saved.lines[0].quantity).toBe(2);
  expect(saved.lines[0].stockLotId).toBe(draft.lines[0].stockLotId);

  await post(`/Stock_Movement/${draft.movement.id}/Cancel`, null, { 'If-Match': `"${saved.movement.rowVersion}"` });
  expect(errors, errors.join('\n')).toEqual([]);
});
