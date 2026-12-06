import { expect, test } from '@playwright/test';
import { collectErrors, loginAs, openMenu, users } from './helpers';

/** [nhóm menu, mục, đường dẫn] – mỗi trang phải mở được, có tiêu đề, không có thông báo lỗi và không lỗi JS. Báo cáo gom vào nhóm "Báo cáo & thống kê" (2026-12-06). */
const pages: Record<string, [string, string, string][]> = {
  [users.prjRsk]: [
    ['Dự án', 'Dự án', '/prj/projects'],
    ['Báo cáo & thống kê', 'Tiến độ dự án', '/prj/report'],
    ['Rủi ro', 'Sổ rủi ro', '/rsk/risks'],
    ['Rủi ro', 'Sự cố', '/rsk/incidents'],
    ['Rủi ro', 'Hành động khắc phục', '/rsk/actions'],
    ['Báo cáo & thống kê', 'Rủi ro', '/rsk/report'],
    ['Khiếu nại', 'Hồ sơ khiếu nại', '/case/cases'],
    ['Khiếu nại', 'Chính sách SLA', '/case/sla'],
    ['Báo cáo & thống kê', 'Khiếu nại', '/case/report'],
  ],
  [users.crm]: [
    ['Khách hàng', 'Khách hàng', '/crm/customers'],
    ['Khách hàng', 'Lịch chăm sóc', '/crm/care'],
    ['Báo cáo & thống kê', 'Khách hàng', '/crm/report'],
    ['Khiếu nại', 'Hồ sơ khiếu nại', '/case/cases'],
  ],
  [users.admin]: [
    ['Quản trị hệ thống', 'Quy trình duyệt', '/sys/workflows'],
    ['Quản trị hệ thống', 'Hồ sơ đang trình', '/sys/instances'],
    ['Báo cáo & thống kê', 'Quy trình duyệt', '/sys/report'],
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

test('menu trái và nội dung chính cuộn độc lập; logo và thanh tiêu đề luôn hiển thị', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 480 }); // menu toàn quyền dài hơn màn hình
  await loginAs(page, process.env.E2E_FULL_USER ?? 'toanquyen');
  await page.goto('/crm/customers');
  const nav = page.locator('.ant-layout-sider nav');
  const content = page.locator('main.ant-layout-content');
  await expect(nav.locator('.ant-menu-item').first()).toBeVisible();
  const size = await nav.evaluate((el) => ({ scroll: el.scrollHeight, client: el.clientHeight }));
  expect(size.scroll).toBeGreaterThan(size.client);
  // Trang không cuộn cả cửa sổ; cuộn menu không làm nội dung (và ngược lại) dịch chuyển.
  expect(await page.evaluate(() => document.documentElement.scrollHeight <= window.innerHeight + 1)).toBe(true);
  const contentTop = await content.evaluate((el) => el.scrollTop);
  await nav.evaluate((el) => { el.scrollTop = el.scrollHeight; });
  expect(await nav.evaluate((el) => el.scrollTop)).toBeGreaterThan(0);
  expect(await content.evaluate((el) => el.scrollTop)).toBe(contentTop);
  // Logo (rà soát giao diện 2026-11-22: biểu tượng EMS + tên, tên đầy đủ ở title) luôn hiển thị.
  await expect(page.locator('.ant-layout-sider [title="EMS · NAH Management"]')).toBeInViewport();
  await expect(page.locator('header.ant-layout-header')).toBeInViewport();
});

test('trang tổng quan: ô theo quyền, không phân hệ lỗi, bấm ô mở danh sách', async ({ page }) => {
  const errors = collectErrors(page);
  await loginAs(page, process.env.E2E_FULL_USER ?? 'toanquyen');
  await page.goto('/');
  await expect(page.locator('[data-widget="SYS.My_Pending_Tasks"]')).toBeVisible();
  await expect(page.getByText('Chưa tính được số liệu của')).toHaveCount(0);
  expect(await page.locator('[data-widget]').count()).toBeGreaterThan(30);
  await page.locator('[data-widget="CASE.Open"]').click();
  // ui-gaps 2026-11-22: ô mở danh sách ĐÃ LỌC đúng điều kiện đếm (trước đây mở danh sách trơn).
  await expect(page).toHaveURL(/\/case\/cases\?Open_Only=true$/);
  await expect(page.getByText('Đang lọc: Đang mở')).toBeVisible();
  expect(errors).toEqual([]);
});

test('trang tổng quan: người dùng PRJ/RSK chỉ thấy ô thuộc quyền của mình', async ({ page }) => {
  await loginAs(page, users.prjRsk);
  await page.goto('/');
  await expect(page.locator('[data-widget="EML.My_Unread_Notifications"]')).toBeVisible();
  await expect(page.locator('[data-widget="RSK.Actions_Overdue"]')).toBeVisible();
  await expect(page.locator('[data-widget="PAY.Latest_Gross"]')).toHaveCount(0);
  await expect(page.locator('[data-widget="IAM.Users_Locked"]')).toHaveCount(0);
});
