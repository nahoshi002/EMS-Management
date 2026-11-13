import { expect, test } from '@playwright/test';
import { collectErrors, loginAs, openMenu, users } from './helpers';

/** [nhóm menu, mục, đường dẫn] – mỗi trang phải mở được, có tiêu đề, không có thông báo lỗi và không lỗi JS. */
const pages: Record<string, [string, string, string][]> = {
  [users.prjRsk]: [
    ['Dự án', 'Dự án', '/prj/projects'],
    ['Dự án', 'Báo cáo tiến độ', '/prj/report'],
    ['Rủi ro', 'Sổ rủi ro', '/rsk/risks'],
    ['Rủi ro', 'Sự cố', '/rsk/incidents'],
    ['Rủi ro', 'Hành động khắc phục', '/rsk/actions'],
    ['Rủi ro', 'Báo cáo rủi ro', '/rsk/report'],
    ['Khiếu nại', 'Hồ sơ khiếu nại', '/case/cases'],
    ['Khiếu nại', 'Chính sách SLA', '/case/sla'],
    ['Khiếu nại', 'Báo cáo khiếu nại', '/case/report'],
  ],
  [users.crm]: [
    ['Khách hàng', 'Khách hàng', '/crm/customers'],
    ['Khách hàng', 'Lịch chăm sóc', '/crm/care'],
    ['Khách hàng', 'Báo cáo khách hàng', '/crm/report'],
    ['Khiếu nại', 'Hồ sơ khiếu nại', '/case/cases'],
  ],
  [users.admin]: [
    ['Quản trị hệ thống', 'Quy trình duyệt', '/sys/workflows'],
    ['Quản trị hệ thống', 'Hồ sơ đang trình', '/sys/instances'],
    ['Quản trị hệ thống', 'Báo cáo quy trình', '/sys/report'],
    ['Quản trị hệ thống', 'Ủy quyền', '/sys/delegations'],
    ['Quản trị hệ thống', 'Nhập dữ liệu', '/sys/imports'],
    ['Quản trị hệ thống', 'Sổ tích hợp', '/sys/integration'],
  ],
};

for (const [user, list] of Object.entries(pages)) {
  test(`${user}: mở được mọi trang GĐ 6 / SYS theo quyền`, async ({ page }) => {
    const errors = collectErrors(page);
    await loginAs(page, user);
    for (const [group, item, path] of list) {
      await test.step(`${group} › ${item}`, async () => {
        await openMenu(page, group, item);
        await expect(page).toHaveURL(new RegExp(`${path}$`));
        await expect(page.locator('.ant-card-head-title').first()).toBeVisible();
        await expect(page.locator('.ant-spin-spinning')).toHaveCount(0);
        await expect(page.locator('.ant-alert-error')).toHaveCount(0);
      });
    }
    expect(errors, errors.join('\n')).toEqual([]);
  });
}

test('menu ẩn nhóm không có quyền', async ({ page }) => {
  await loginAs(page, users.crm);
  const groups = page.locator('.ant-menu-submenu-title');
  await expect(groups.filter({ hasText: 'Khách hàng' })).toHaveCount(1);
  await expect(groups.filter({ hasText: 'Dự án' })).toHaveCount(0);
  await expect(groups.filter({ hasText: 'Quản trị hệ thống' })).toHaveCount(0);
});

test('vào thẳng trang không có quyền → trang báo không có quyền', async ({ page }) => {
  await loginAs(page, users.crm);
  await page.evaluate(() => { window.history.pushState({}, '', '/sys/workflows'); window.dispatchEvent(new PopStateEvent('popstate')); });
  await expect(page.getByText(/không có quyền/i).first()).toBeVisible();
});
