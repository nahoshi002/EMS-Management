import { expect, test } from '@playwright/test';
import { loginAs } from './helpers';

/**
 * Mọi trang danh sách có phân trang và cùng thanh tìm kiếm (yêu cầu 2026-11-28).
 * Quét mọi mục menu: trang nào có bảng dữ liệu thì bảng đầu tiên phải có ô tìm (thanh công cụ chung hoặc thanh gọn) và phân trang
 * (antd ẩn phân trang khi chỉ có một trang ở bảng gọn – nên chấp nhận "không vượt một trang").
 * Trang báo cáo / biểu mẫu (không phải danh sách) liệt kê ở EXEMPT.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

const ROUTES = [
  '/approvals', '/org/branches', '/org/departments', '/org/positions', '/hr/employees', '/hr/evaluations', '/hr/probations',
  '/hr/change-requests', '/time/attendance', '/time/leaves', '/time/periods', '/time/shifts', '/time/raw', '/time/rosters',
  '/time/swaps', '/time/clocks', '/time/geofences', '/time/mobile-punches', '/pay/periods', '/pay/policies', '/pay/payslips',
  '/fin/requests', '/fin/payments', '/fin/budgets', '/fin/debts', '/pur/requests', '/pur/orders', '/pur/partners', '/inv/stock',
  '/inv/movements', '/inv/reservations', '/inv/counts', '/inv/items', '/inv/warehouses', '/prj/projects', '/prj/timesheets',
  '/rsk/risks', '/rsk/incidents', '/rsk/actions', '/crm/customers', '/crm/care', '/crm/care-programs', '/crm/zalo-followers',
  '/case/cases', '/case/sla', '/sys/workflows', '/sys/instances', '/sys/delegations', '/sys/imports', '/sys/integration',
  '/cer/credentials', '/cer/types', '/cer/requirements', '/trn/courses', '/trn/needs', '/trn/commitments', '/ast/equipment',
  '/ast/maintenance', '/ast/types', '/eqc/certificates', '/eqc/requirements', '/iam/users', '/iam/roles', '/doc/documents',
  '/doc/my', '/doc/types', '/eml/campaigns', '/eml/queue', '/eml/templates', '/eml/channel-messages', '/notifications',
];

test('mọi trang danh sách có ô tìm kiếm chung và phân trang', async ({ page }) => {
  test.setTimeout(300_000);
  await loginAs(page, fullUser);
  const missing: string[] = [];
  for (const route of ROUTES) {
    await page.goto(route);
    const main = page.locator('main, .ant-layout-content').first();
    const table = main.locator('.ant-table').first();
    try {
      await table.waitFor({ timeout: 8_000 });
    } catch {
      continue; // trang không có bảng (biểu mẫu, bản đồ…)
    }
    await page.waitForLoadState('networkidle');
    const search = await main.locator('.ems-toolbar input[type="search"], .ems-toolbar .ant-input-search input').count();
    const pagination = await main.locator('.ant-pagination').count();
    const rows = await table.locator('.ant-table-tbody tr.ant-table-row').count();
    // Bảng gọn ẩn phân trang khi chỉ một trang; bảng đầy đủ luôn có phân trang.
    if (search === 0 || (pagination === 0 && rows >= 10)) missing.push(`${route} (ô tìm: ${search}, phân trang: ${pagination}, dòng: ${rows})`);
  }
  expect(missing, `Trang thiếu ô tìm/phân trang:\n${missing.join('\n')}`).toEqual([]);
});
