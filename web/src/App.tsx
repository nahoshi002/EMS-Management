import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { App as AntApp, ConfigProvider } from 'antd';
import viVN from 'antd/locale/vi_VN';
import type { ReactNode } from 'react';
import { createBrowserRouter, RouterProvider, type RouteObject } from 'react-router-dom';
import { ApiError } from '@/api/problem';
import { emsTheme } from '@/shared/theme';
import { AuthProvider } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { EquipmentPage } from '@/features/ast/EquipmentPage';
import { MaintenancePage } from '@/features/ast/MaintenancePage';
import { EquipmentTypesPage } from '@/features/ast/EquipmentTypesPage';
import { CompetencyPage, CredentialsPage, CredentialTypesPage, PositionRequirementsPage } from '@/features/cer/CerPages';
import { DocumentsPage } from '@/features/doc/DocumentsPage';
import { DocumentReportPage } from '@/features/doc/DocumentReportPage';
import { BudgetReportPage, EquipmentReportPage, HrReportPage } from '@/features/reports/ManagementReports';
import { DocumentTypesPage } from '@/features/doc/DocumentTypesPage';
import { MyDocumentsPage } from '@/features/doc/MyDocumentsPage';
import { CampaignsPage } from '@/features/eml/CampaignsPage';
import { NotificationsPage } from '@/features/eml/NotificationsPage';
import { TemplatesPage } from '@/features/eml/TemplatesPage';
import { ChannelMessagesPage, ZaloFollowersPage } from '@/features/crm/CareChannels';
import { EmailQueuePage } from '@/features/eml/EmailQueuePage';
import { MySigningPage } from '@/features/self/MySigningPage';
import { CertificatesPage } from '@/features/eqc/CertificatesPage';
import { RequirementsPage } from '@/features/eqc/RequirementsPage';
import { EvaluationsPage } from '@/features/hr/EvaluationsPage';
import { ProbationsPage } from '@/features/hr/ProbationsPage';
import { ChangeRequestsPage, MyProfilePage } from '@/features/self/SelfPages';
import { CoursesPage } from '@/features/trn/CoursesPage';
import { NeedsPage, TrainingReportPage } from '@/features/trn/NeedsAndReport';
import { CommitmentsPage } from '@/features/trn/CommitmentsPage';
import { AttendancePage, AttendancePeriodsPage, RawPunchesPage } from '@/features/time/AttendancePages';
import { LeavesPage } from '@/features/time/LeavesPage';
import { TimeClocksPage } from '@/features/time/TimeClocksPage';
import { GeofencesPage, MobilePunchesPage } from '@/features/time/MobilePunchPages';
import { RostersPage } from '@/features/time/RosterPages';
import { SwapsPage } from '@/features/time/SwapsPage';
import { SchedulePage, WorkShiftsPage } from '@/features/time/ShiftPages';
import { PayrollPeriodsPage, PayslipsPage } from '@/features/pay/PayrollPages';
import { SalaryPoliciesPage } from '@/features/pay/PolicyPages';
import { BudgetsPage } from '@/features/fin/BudgetsPage';
import { DebtsPage, FinanceRequestsPage, PaymentsPage } from '@/features/fin/RequestsAndPayments';
import { CaseReportPage, SlaPoliciesPage } from '@/features/case/CasePages';
import { CasesPage } from '@/features/case/CasesPage';
import { CareProgramsPage } from '@/features/crm/CareProgramsPage';
import { PublicSurveyPage } from '@/features/crm/PublicSurveyPage';
import { CareTasksPage, CrmReportPage } from '@/features/crm/CrmPages';
import { CustomersPage } from '@/features/crm/CustomersPage';
import { ProjectsPage } from '@/features/prj/ProjectsPage';
import { ProjectReportPage, TimesheetsPage } from '@/features/prj/TimesheetPages';
import { ActionsPage } from '@/features/rsk/ActionsPage';
import { IncidentsPage } from '@/features/rsk/IncidentsPage';
import { RiskReportPage } from '@/features/rsk/RiskReportPage';
import { RisksPage } from '@/features/rsk/RisksPage';
import { PartnersPage } from '@/features/pur/PartnersPage';
import { PurchaseOrdersPage } from '@/features/pur/PurchaseOrdersPage';
import { PurchaseRequestsPage } from '@/features/pur/PurchaseRequestsPage';
import { ItemsPage, StockPage, WarehousesPage } from '@/features/inv/CatalogPages';
import { MovementsPage, ReservationsPage, StockCountsPage } from '@/features/inv/StockOperations';
import { EmployeesPage } from '@/features/hr/EmployeesPage';
import { RolesPage } from '@/features/iam/RolesPage';
import { UsersPage } from '@/features/iam/UsersPage';
import { BranchesPage } from '@/features/org/BranchesPage';
import { DepartmentsPage } from '@/features/org/DepartmentsPage';
import { PositionsPage } from '@/features/org/PositionsPage';
import { ApprovalInboxPage } from '@/features/sys/ApprovalInboxPage';
import { ImportsPage } from '@/features/sys/ImportsPage';
import { InstancesPage, WorkflowReportPage } from '@/features/sys/InstancesPage';
import { DelegationsPage, IntegrationPage } from '@/features/sys/SysPages';
import { SettingsPage } from '@/features/sys/SettingsPage';
import { AdminToolsPage } from '@/features/sys/AdminToolsPage';
import { WorkflowsPage } from '@/features/sys/WorkflowsPage';
import { AppLayout } from '@/layout/AppLayout';
import { PortalLayout } from '@/layout/PortalLayout';
import { PortalCaseDetailPage, PortalCasesPage, PortalNotificationsPage, PortalProfilePage } from '@/features/portal/PortalPages';
import { NotFound, RequireAuth, RequirePermission } from '@/layout/guards';
import { HomePage } from '@/pages/HomePage';
import { AuthCallbackPage } from '@/pages/AuthCallbackPage';
import { LoginPage } from '@/pages/LoginPage';

export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 15_000,
        refetchOnWindowFocus: false,
        // Lỗi 4xx là kết quả nghiệp vụ/quyền – không thử lại.
        retry: (count, error) => !(error instanceof ApiError && error.status < 500) && count < 2,
      },
    },
  });
}

const guard = (anyOf: readonly string[], page: ReactNode) => <RequirePermission anyOf={anyOf}>{page}</RequirePermission>;

export const routes: RouteObject[] = [
  { path: '/login', element: <LoginPage /> },
  // KT-01: máy chủ OIDC chuyển về kèm mã ủy quyền.
  { path: '/auth/callback', element: <AuthCallbackPage /> },
  // Khảo sát hài lòng công khai (chốt 2026-11-14): không đăng nhập.
  { path: '/survey/:token', element: <PublicSurveyPage /> },
  {
    // Cổng EXT (chốt 2026-11-14): tài khoản đối tác chỉ dùng khu này.
    path: '/portal',
    element: (
      <RequireAuth>
        <PortalLayout />
      </RequireAuth>
    ),
    children: [
      { index: true, element: guard([P.portal.cases], <PortalCasesPage />) },
      { path: 'cases/:id', element: guard([P.portal.cases], <PortalCaseDetailPage />) },
      { path: 'profile', element: guard([P.portal.profile], <PortalProfilePage />) },
      { path: 'notifications', element: <PortalNotificationsPage /> },
      { path: '*', element: <NotFound /> },
    ],
  },
  {
    path: '/',
    element: (
      <RequireAuth>
        <AppLayout />
      </RequireAuth>
    ),
    children: [
      { index: true, element: <HomePage /> },
      { path: 'approvals', element: guard([P.workflowTask.decide], <ApprovalInboxPage />) },
      { path: 'org/branches', element: guard([P.branch.read], <BranchesPage />) },
      { path: 'org/departments', element: guard([P.department.read], <DepartmentsPage />) },
      { path: 'org/positions', element: guard([P.position.read], <PositionsPage />) },
      { path: 'hr/employees', element: guard([P.employee.read], <EmployeesPage />) },
      { path: 'hr/report', element: guard([P.employee.report], <HrReportPage />) },
      { path: 'iam/users', element: guard([P.user.read], <UsersPage />) },
      { path: 'iam/roles', element: guard([P.role.read], <RolesPage />) },
      { path: 'doc/documents', element: guard([P.document.read], <DocumentsPage />) },
      { path: 'doc/my', element: guard([P.document.read], <MyDocumentsPage />) },
      { path: 'doc/types', element: guard([P.document.read], <DocumentTypesPage />) },
      { path: 'doc/report', element: guard([P.document.report], <DocumentReportPage />) },
      { path: 'hr/evaluations', element: guard([P.evaluation.read, P.evaluation.manage], <EvaluationsPage />) },
      { path: 'hr/probations', element: guard([P.probation.read, P.probation.manage], <ProbationsPage />) },
      { path: 'hr/change-requests', element: guard([P.employee.read], <ChangeRequestsPage />) },
      { path: 'me/profile', element: <MyProfilePage /> },
      { path: 'me/signing', element: <MySigningPage /> },
      { path: 'cer/credentials', element: guard([P.credential.read, P.credential.create], <CredentialsPage />) },
      { path: 'cer/types', element: guard([P.credentialType.manage, P.credential.read], <CredentialTypesPage />) },
      { path: 'cer/requirements', element: guard([P.positionRequirement.manage, P.credential.read], <PositionRequirementsPage />) },
      { path: 'cer/competency', element: guard([P.cerReport.read], <CompetencyPage />) },
      { path: 'trn/courses', element: guard([P.course.read], <CoursesPage />) },
      { path: 'trn/needs', element: guard([P.need.read, P.need.create], <NeedsPage />) },
      { path: 'trn/report', element: guard([P.trnReport.read], <TrainingReportPage />) },
      { path: 'trn/commitments', element: guard([P.commitment.read], <CommitmentsPage />) },
      { path: 'ast/equipment', element: guard([P.equipment.read], <EquipmentPage />) },
      { path: 'ast/maintenance', element: guard([P.equipment.read], <MaintenancePage />) },
      { path: 'ast/report', element: guard([P.equipment.report], <EquipmentReportPage />) },
      { path: 'ast/types', element: guard([P.equipmentType.read], <EquipmentTypesPage />) },
      { path: 'eqc/certificates', element: guard([P.certificate.read], <CertificatesPage />) },
      { path: 'eqc/requirements', element: guard([P.requirement.read], <RequirementsPage />) },
      { path: 'eml/campaigns', element: guard([P.campaign.read], <CampaignsPage />) },
      { path: 'eml/templates', element: guard([P.emailTemplate.read], <TemplatesPage />) },
      { path: 'eml/queue', element: guard([P.emailMessage.read], <EmailQueuePage />) },
      { path: 'eml/channel-messages', element: guard([P.channelMessage.read], <ChannelMessagesPage />) },
      { path: 'notifications', element: <NotificationsPage /> },
      { path: 'time/attendance', element: guard([P.attendance.read], <AttendancePage />) },
      { path: 'time/leaves', element: guard([P.leave.read, P.leave.create], <LeavesPage />) },
      { path: 'time/schedule', element: guard([P.shiftAssignment.read], <SchedulePage />) },
      { path: 'time/periods', element: guard([P.attendancePeriod.read], <AttendancePeriodsPage />) },
      { path: 'time/shifts', element: guard([P.workShift.read], <WorkShiftsPage />) },
      { path: 'time/raw', element: guard([P.attendanceRaw.read], <RawPunchesPage />) },
      { path: 'time/clocks', element: guard([P.timeClock.read], <TimeClocksPage />) },
      { path: 'time/geofences', element: guard([P.geofence.read], <GeofencesPage />) },
      { path: 'time/mobile-punches', element: guard([P.mobilePunch.review], <MobilePunchesPage />) },
      { path: 'time/rosters', element: guard([P.roster.read], <RostersPage />) },
      { path: 'time/swaps', element: guard([P.shiftSwap.create, P.shiftSwap.read], <SwapsPage />) },
      { path: 'pay/periods', element: guard([P.payrollPeriod.read], <PayrollPeriodsPage />) },
      { path: 'pay/policies', element: guard([P.salaryPolicy.read], <SalaryPoliciesPage />) },
      { path: 'pay/payslips', element: guard([P.payslip.read], <PayslipsPage />) },
      { path: 'fin/requests', element: guard([P.financeRequest.read, P.financeRequest.create], <FinanceRequestsPage />) },
      { path: 'fin/payments', element: guard([P.payment.read], <PaymentsPage />) },
      { path: 'fin/budgets', element: guard([P.budget.read], <BudgetsPage />) },
      { path: 'fin/budget-report', element: guard([P.budget.report], <BudgetReportPage />) },
      { path: 'fin/debts', element: guard([P.debt.read], <DebtsPage />) },
      { path: 'pur/requests', element: guard([P.purchaseRequest.read, P.purchaseRequest.create], <PurchaseRequestsPage />) },
      { path: 'pur/orders', element: guard([P.purchaseOrder.read], <PurchaseOrdersPage />) },
      { path: 'pur/partners', element: guard([P.partner.read, P.supplier.read], <PartnersPage />) },
      { path: 'inv/stock', element: guard([P.item.read, P.warehouse.read], <StockPage />) },
      { path: 'inv/movements', element: guard([P.stockMovement.read], <MovementsPage />) },
      { path: 'inv/reservations', element: guard([P.stockReservation.read], <ReservationsPage />) },
      { path: 'inv/counts', element: guard([P.stockCount.manage, P.stockMovement.read], <StockCountsPage />) },
      { path: 'inv/items', element: guard([P.item.read], <ItemsPage />) },
      { path: 'inv/warehouses', element: guard([P.warehouse.read], <WarehousesPage />) },
      { path: 'prj/projects', element: guard([P.project.read, P.project.create], <ProjectsPage />) },
      { path: 'prj/timesheets', element: guard([P.timesheet.read, P.timesheet.record], <TimesheetsPage />) },
      { path: 'prj/report', element: guard([P.project.report], <ProjectReportPage />) },
      { path: 'rsk/risks', element: guard([P.risk.read], <RisksPage />) },
      { path: 'rsk/incidents', element: guard([P.incident.read], <IncidentsPage />) },
      { path: 'rsk/actions', element: guard([P.correctiveAction.read], <ActionsPage />) },
      { path: 'rsk/report', element: guard([P.rskReport.read], <RiskReportPage />) },
      { path: 'crm/customers', element: guard([P.customer.read, P.customer.create], <CustomersPage />) },
      { path: 'crm/care', element: guard([P.customer.read], <CareTasksPage />) },
      { path: 'crm/care-programs', element: guard([P.customer.read], <CareProgramsPage />) },
      { path: 'crm/zalo-followers', element: guard([P.customer.read], <ZaloFollowersPage />) },
      { path: 'crm/report', element: guard([P.crmReport.read], <CrmReportPage />) },
      { path: 'case/cases', element: guard([P.caseFile.read], <CasesPage />) },
      { path: 'case/sla', element: guard([P.slaPolicy.manage], <SlaPoliciesPage />) },
      { path: 'case/report', element: guard([P.caseReport.read], <CaseReportPage />) },
      { path: 'sys/workflows', element: guard([P.workflowDefinition.read], <WorkflowsPage />) },
      { path: 'sys/instances', element: guard([P.workflowInstance.read], <InstancesPage />) },
      { path: 'sys/report', element: guard([P.workflowInstance.report], <WorkflowReportPage />) },
      { path: 'sys/delegations', element: guard([P.delegation.read], <DelegationsPage />) },
      { path: 'sys/imports', element: guard([P.importBatch.read], <ImportsPage />) },
      { path: 'sys/integration', element: guard([P.integrationMessage.read], <IntegrationPage />) },
      { path: 'sys/settings', element: guard([P.setting.read], <SettingsPage />) },
      { path: 'sys/admin-tools', element: guard([P.adminOverride.read, P.adminOverride.workflow, P.adminOverride.edit], <AdminToolsPage />) },
      { path: '*', element: <NotFound /> },
    ],
  },
];

export function Providers({ client, children }: { client: QueryClient; children: ReactNode }) {
  return (
    <ConfigProvider locale={viVN} theme={emsTheme}>
      <AntApp>
        <QueryClientProvider client={client}>
          <AuthProvider>{children}</AuthProvider>
        </QueryClientProvider>
      </AntApp>
    </ConfigProvider>
  );
}

const queryClient = createQueryClient();
const router = createBrowserRouter(routes);

export function App() {
  return (
    <Providers client={queryClient}>
      <RouterProvider router={router} />
    </Providers>
  );
}
