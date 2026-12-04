import { expect, test, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode, searchList } from './helpers';

/**
 * Phân ca bệnh viện (chốt 2026-11-14): các thẻ của màn hình Phân ca, tạo mẫu xoay ca qua giao diện, mở bảng phân ca dạng lưới (bảng lập qua API cho khoa
 * đầu tiên trong phạm vi) và trang Đổi ca. Dùng tài khoản thử toàn quyền `toanquyen` trên LocalDB.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content');

test('phân ca: thẻ định biên/mẫu/thuộc tính ca, tạo mẫu xoay ca, lưới bảng phân ca, trang đổi ca', async ({ page, request }) => {
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const token = await devToken(request, fullUser);
  const headers = bearer(token);
  // Ca mới + bảng phân ca nháp cho một khoa đang hoạt động (kỳ xa trong tương lai để không chồng bảng có sẵn).
  const shift = await (await request.post(`${apiUrl}/api/v1/Work_Shift`, { headers, data: { code: `E2E${run}`, name: 'Ca E2E', startTime: '07:00:00', endTime: '13:00:00', crossesMidnight: false, breakMinutes: 0 } })).json();
  const departments = await (await request.get(`${apiUrl}/api/v1/Department?Status=Active&Page_Size=50`, { headers })).json();
  const department = departments.items[0];
  const offset = 400 + Math.floor(Math.random() * 3000);
  const start = new Date(Date.UTC(2027, 0, 1) + offset * 86_400_000).toISOString().slice(0, 10);
  const end = new Date(Date.UTC(2027, 0, 7) + offset * 86_400_000).toISOString().slice(0, 10);
  const roster = await (await request.post(`${apiUrl}/api/v1/Roster`, { headers, data: { departmentId: department.id, startDate: start, endDate: end } })).json();
  expect(roster.roster.status).toBe('Draft');

  await loginAs(page, fullUser);
  await page.goto('/time/rosters');
  for (const tab of ['Định biên', 'Mẫu xoay ca', 'Thuộc tính ca', 'Bảng phân ca']) {
    await page.getByRole('tab', { name: tab }).click();
    await expect(page.locator('.ant-tabs-tabpane-active')).toBeVisible();
  }

  await page.getByRole('tab', { name: 'Mẫu xoay ca' }).click();
  await page.getByRole('button', { name: 'Thêm mẫu' }).click();
  const m = modal(page);
  await m.getByLabel('Mã').fill(`M${run}`);
  await m.getByLabel('Tên').fill('Mẫu E2E');
  await m.getByLabel('Chu kỳ').fill(`E2E${run},-,-`);
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(m).toBeHidden();
  await searchList(page.locator('.ant-tabs-tabpane-active'), `M${run}`);
  await expect(page.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: `M${run}` })).toContainText(`E2E${run} · – · –`);

  // Lưới bảng phân ca mở bằng ?open= (thông báo/duyệt dẫn tới).
  await page.goto(`/time/rosters?open=${roster.roster.id}`);
  const drawer = page.locator('.ant-drawer-open .ant-drawer-content');
  await expect(drawer.getByRole('button', { name: 'Xếp tự động' })).toBeVisible();
  await expect(drawer.locator('.ant-table-thead')).toContainText(start.slice(8, 10) + '/' + start.slice(5, 7));
  await drawer.locator('.ant-drawer-close').click();

  await page.goto('/time/swaps');
  await expect(page.getByText('Đổi ca / làm thay').first()).toBeVisible();

  // Dọn: hủy bảng nháp và ngừng ca thử.
  const fresh = await (await request.get(`${apiUrl}/api/v1/Roster/${roster.roster.id}`, { headers })).json();
  await request.post(`${apiUrl}/api/v1/Roster/${roster.roster.id}/Cancel`, { headers: { ...headers, 'If-Match': `"${fresh.roster.rowVersion}"` } });
  expect(shift.id).toBeTruthy();
  expect(errors, errors.join('\n')).toEqual([]);
});
