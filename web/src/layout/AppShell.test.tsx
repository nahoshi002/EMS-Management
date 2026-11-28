import { screen } from '@testing-library/react';
import { render } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { describe, expect, it, vi as vitest } from 'vitest';
import { vi } from '@/i18n/vi';

const PERMISSIONS = vitest.hoisted(() => ({ list: [] as string[] }));

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
vitest.hoisted(() => {
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    if (url.pathname === '/api/v1/Me') {
      return new Response(JSON.stringify({ userId: 'u1', companyId: 'c1', loginName: 'tester', type: 'Employee', permissions: PERMISSIONS.list }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      });
    }
    // Trang chủ = trang tổng quan (chốt 2026-11-14): đúng hình dạng DashboardDto.
    if (url.pathname === '/api/v1/Me/Dashboard') {
      return new Response(JSON.stringify({ generatedAt: '2026-11-14T07:00:00Z', widgets: [], failedModules: [] }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      });
    }
    return new Response(JSON.stringify({ items: [], pageNumber: 1, pageSize: 20, totalCount: 0 }), { status: 200, headers: { 'Content-Type': 'application/json' } });
  }) as unknown as typeof fetch;
});

const { createQueryClient, Providers, routes } = await import('@/App');
const { tokenStore } = await import('@/auth/tokenStore');

function renderAt(path: string, permissions: string[]) {
  PERMISSIONS.list = permissions;
  tokenStore.set({ accessToken: 't', expiresAt: new Date(Date.now() + 3_600_000).toISOString() });
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  return render(
    <Providers client={createQueryClient()}>
      <RouterProvider router={router} />
    </Providers>,
  );
}

const TIME_PAY = [
  'PAY.PayrollPeriod.Read',
  'PAY.SalaryPolicy.Read',
  'PAY.Payslip.Read',
  'PAY.PayrollLine.Read',
  'TIME.Attendance.Read',
  'TIME.LeaveRequest.Read',
  'TIME.ShiftAssignment.Read',
  'TIME.AttendancePeriod.Read',
  'TIME.WorkShift.Read',
  'TIME.AttendanceRaw.Read',
  'HR.Employee.Read',
  'FIN.FinanceRequest.Read', 'FIN.Payment.Read', 'FIN.Budget.Read', 'FIN.Debt.Read', 'FIN.Report.Read',
  'PUR.PurchaseRequest.Read', 'PUR.PurchaseOrder.Read', 'PUR.Partner.Read', 'PUR.Supplier.Read',
  'INV.Item.Read', 'INV.Warehouse.Read', 'INV.StockMovement.Read', 'INV.StockReservation.Read', 'INV.StockCount.Manage',
  'PRJ.Project.Read', 'PRJ.Timesheet.Read', 'PRJ.Project.Report', 'RSK.Risk.Read', 'RSK.Incident.Read', 'RSK.CorrectiveAction.Read', 'RSK.Report.Read',
  'CRM.Customer.Read', 'CRM.Report.Read', 'CASE.Case.Read', 'CASE.SlaPolicy.Manage', 'CASE.Report.Read',
  'SYS.WorkflowDefinition.Read', 'SYS.WorkflowInstance.Read', 'SYS.WorkflowInstance.Report', 'IAM.Delegation.Read', 'SYS.ImportBatch.Read', 'SYS.IntegrationMessage.Read',
  'HR.EmployeeProbation.Read',
  'TRN.TrainingCommitment.Read',
  'TRN.TrainingCommitment.Manage',
  'TIME.TimeClock.Read',
  'TIME.Roster.Read', 'TIME.ShiftSwap.Read',
  'EML.ChannelMessage.Read',
  'TIME.Geofence.Read', 'TIME.MobilePunch.Review',
  'SYS.Setting.Read',
];

describe('khung ứng dụng sau đăng nhập (mọi trang GĐ 4–6 hiển thị được)', () => {
  it('trang chủ hiển thị với quyền TIME/PAY', async () => {
    renderAt('/', TIME_PAY);
    expect(await screen.findByText(vi.home.welcome('tester'))).toBeInTheDocument();
  });

  it.each(['/pay/periods', '/pay/policies', '/pay/payslips', '/time/attendance', '/time/leaves', '/time/schedule', '/time/periods', '/time/shifts', '/time/raw',
    '/fin/requests', '/fin/payments', '/fin/budgets', '/fin/debts', '/pur/requests', '/pur/orders', '/pur/partners',
    '/inv/stock', '/inv/movements', '/inv/reservations', '/inv/counts', '/inv/items', '/inv/warehouses',
    '/prj/projects', '/prj/timesheets', '/prj/report', '/rsk/risks', '/rsk/incidents', '/rsk/actions', '/rsk/report',
    '/crm/customers', '/crm/care', '/crm/report', '/case/cases', '/case/sla', '/case/report',
    '/sys/workflows', '/sys/instances', '/sys/report', '/sys/delegations', '/sys/imports', '/sys/integration', '/hr/probations', '/hr/change-requests', '/me/profile', '/me/signing', '/trn/commitments', '/time/clocks', '/time/rosters', '/time/swaps', '/eml/channel-messages', '/eml/queue', '/crm/care-programs', '/crm/zalo-followers', '/sys/settings', '/doc/my', '/doc/types', '/doc/report', '/time/geofences', '/time/mobile-punches', '/sys/admin-tools'])(
    '%s hiển thị được',
    async (path) => {
      renderAt(path, TIME_PAY);
      expect(await screen.findAllByText('tester')).not.toHaveLength(0);
    },
  );
});
