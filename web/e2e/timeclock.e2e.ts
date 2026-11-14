import { expect, test, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode } from './helpers';

/**
 * Máy chấm công LAN (chốt 2026-11-14: ZKTeco tự đẩy ADMS/iClock): đăng ký máy qua giao diện → giả lập máy đẩy ATTLOG tới /iclock → nhật ký đồng bộ báo
 * PIN lạ → gán mã chấm công → xử lý lại lô. Dùng tài khoản thử toàn quyền `toanquyen` trên LocalDB.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content');
const drawer = (page: Page) => page.locator('.ant-drawer-open .ant-drawer-content');

test('máy chấm công: đăng ký, nhận dữ liệu máy đẩy, gán mã chấm công, xử lý lại lô lỗi', async ({ page, request }) => {
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const serial = `ZKE2E${run}`;
  const pin = `7${Date.now().toString().slice(-6)}`;
  // Nhân viên đích tạo qua API (mã chấm công gán qua giao diện).
  const token = await devToken(request, fullUser);
  const employee = await (await request.post(`${apiUrl}/api/v1/Employee`, { headers: bearer(token), data: { code: `CCE${run}`, name: `Chấm công E2E ${run}` } })).json();

  await loginAs(page, fullUser);
  await page.goto('/time/clocks');
  await page.getByRole('button', { name: 'Đăng ký máy' }).click();
  const m = modal(page);
  await m.getByLabel('Số serial (SN)').fill(serial);
  await m.getByLabel('Tên / vị trí đặt').fill(`Máy E2E ${run}`);
  await m.getByRole('button', { name: 'Lưu' }).click();
  const row = page.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: serial });
  await expect(row).toContainText('Mất kết nối'); // chưa liên lạc

  // Giả lập máy ZKTeco: bắt tay rồi đẩy ATTLOG với PIN chưa gán.
  const hello = await request.get(`${apiUrl}/iclock/cdata?SN=${serial}&options=all&pushver=2.4.1`);
  expect(await hello.text()).toContain(`GET OPTION FROM: ${serial}`);
  const push = await request.post(`${apiUrl}/iclock/cdata?SN=${serial}&table=ATTLOG&Stamp=1`, {
    headers: { 'Content-Type': 'text/plain' }, data: `${pin}\t2026-11-12 07:58:00\t0\t1\t0\t0\n`,
  });
  expect(await push.text()).toBe('OK: 1');

  await page.reload();
  await expect(row).toContainText('Đang kết nối');
  await row.getByRole('button', { name: 'Nhật ký đồng bộ' }).click();
  const d = drawer(page);
  const batch = d.locator('.ant-table-tbody tr.ant-table-row').first();
  await expect(batch).toContainText('1'); // 1 dòng lỗi
  await d.locator('.ant-drawer-close').click();

  // Gán mã chấm công cho nhân viên rồi xử lý lại lô lỗi.
  await page.getByRole('tab', { name: 'Mã chấm công' }).click();
  await page.getByRole('button', { name: 'Gán mã chấm công' }).click();
  const g = modal(page);
  const who = g.locator('.ant-form-item').filter({ hasText: 'Nhân viên' });
  await who.locator('.ant-select-selector').click();
  await who.locator('input').fill(`CCE${run}`);
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: `CCE${run}` }).first().click();
  await g.getByLabel('Mã chấm công (PIN)').fill(pin);
  await g.getByRole('button', { name: 'Lưu' }).click();
  await expect(page.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: pin })).toContainText('Đang dùng');

  await page.getByRole('tab', { name: 'Máy chấm công' }).click();
  await row.getByRole('button', { name: 'Nhật ký đồng bộ' }).click();
  await d.locator('.ant-table-tbody tr.ant-table-row').first().getByRole('button', { name: 'Xử lý lại' }).click();
  await page.locator('.ant-popover:visible').getByRole('button', { name: 'Xác nhận' }).click();
  await expect(d.locator('.ant-table-tbody tr.ant-table-row').first().locator('td').nth(3)).toHaveText('1'); // lượt mới sau xử lý lại (cột "Lượt mới")

  const raws = await request.get(`${apiUrl}/api/v1/Attendance_Raw?Employee_ID=${employee.id}&From=2026-11-12T00:00:00%2B07:00&To=2026-11-13T00:00:00%2B07:00`,
    { headers: bearer(token) });
  expect((await raws.json()).length).toBe(1);
  expect(errors, errors.join('\n')).toEqual([]);
});
