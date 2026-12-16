import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { App as AntApp } from 'antd';
import { lazy, Suspense, type ReactNode } from 'react';
import { Spin } from 'antd';
import { createBrowserRouter, RouterProvider, type RouteObject } from 'react-router-dom';
import { ApiError } from '@/api/problem';
import { ThemeModeProvider } from '@/shared/ThemeMode';
import { antdLocale } from '@/shared/antdLocale';
import { AuthProvider } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { AppLayout } from '@/layout/AppLayout';
import { NotFound, RequireAuth, RequirePermission } from '@/layout/guards';
import { HomePage } from '@/pages/HomePage';

// Tách mã theo trang (tối ưu 2026-11-29): mỗi trang tính năng là một gói riêng, nạp khi mở lần đầu – trang đăng nhập / khảo sát
// công khai không phải tải toàn bộ ứng dụng.
const EquipmentPage = lazy(() => import('@/features/ast/EquipmentPage').then((m) => ({ default: m.EquipmentPage })));
const MaintenancePage = lazy(() => import('@/features/ast/MaintenancePage').then((m) => ({ default: m.MaintenancePage })));
const EquipmentTypesPage = lazy(() => import('@/features/ast/EquipmentTypesPage').then((m) => ({ default: m.EquipmentTypesPage })));
const CompetencyPage = lazy(() => import('@/features/cer/CerPages').then((m) => ({ default: m.CompetencyPage })));
const CredentialsPage = lazy(() => import('@/features/cer/CerPages').then((m) => ({ default: m.CredentialsPage })));
const CredentialTypesPage = lazy(() => import('@/features/cer/CerPages').then((m) => ({ default: m.CredentialTypesPage })));
const PositionRequirementsPage = lazy(() => import('@/features/cer/CerPages').then((m) => ({ default: m.PositionRequirementsPage })));
const DocumentsPage = lazy(() => import('@/features/doc/DocumentsPage').then((m) => ({ default: m.DocumentsPage })));
const DocumentReportPage = lazy(() => import('@/features/doc/DocumentReportPage').then((m) => ({ default: m.DocumentReportPage })));
const BudgetReportPage = lazy(() => import('@/features/reports/ManagementReports').then((m) => ({ default: m.BudgetReportPage })));
const EquipmentReportPage = lazy(() => import('@/features/reports/ManagementReports').then((m) => ({ default: m.EquipmentReportPage })));
const HrReportPage = lazy(() => import('@/features/reports/ManagementReports').then((m) => ({ default: m.HrReportPage })));
const DocumentTypesPage = lazy(() => import('@/features/doc/DocumentTypesPage').then((m) => ({ default: m.DocumentTypesPage })));
const MyDocumentsPage = lazy(() => import('@/features/doc/MyDocumentsPage').then((m) => ({ default: m.MyDocumentsPage })));
const CampaignsPage = lazy(() => import('@/features/eml/CampaignsPage').then((m) => ({ default: m.CampaignsPage })));
const NotificationsPage = lazy(() => import('@/features/eml/NotificationsPage').then((m) => ({ default: m.NotificationsPage })));
const TemplatesPage = lazy(() => import('@/features/eml/TemplatesPage').then((m) => ({ default: m.TemplatesPage })));
const ChannelMessagesPage = lazy(() => import('@/features/crm/CareChannels').then((m) => ({ default: m.ChannelMessagesPage })));
const ZaloFollowersPage = lazy(() => import('@/features/crm/CareChannels').then((m) => ({ default: m.ZaloFollowersPage })));
const EmailQueuePage = lazy(() => import('@/features/eml/EmailQueuePage').then((m) => ({ default: m.EmailQueuePage })));
const MySigningPage = lazy(() => import('@/features/self/MySigningPage').then((m) => ({ default: m.MySigningPage })));
const CertificatesPage = lazy(() => import('@/features/eqc/CertificatesPage').then((m) => ({ default: m.CertificatesPage })));
const RequirementsPage = lazy(() => import('@/features/eqc/RequirementsPage').then((m) => ({ default: m.RequirementsPage })));
const EvaluationsPage = lazy(() => import('@/features/hr/EvaluationsPage').then((m) => ({ default: m.EvaluationsPage })));
const MyHiringTasksPage = lazy(() => import('@/features/hr/HiringTasks').then((m) => ({ default: m.MyHiringTasksPage })));
const ProbationsPage = lazy(() => import('@/features/hr/ProbationsPage').then((m) => ({ default: m.ProbationsPage })));
const ChangeRequestsPage = lazy(() => import('@/features/self/SelfPages').then((m) => ({ default: m.ChangeRequestsPage })));
const MyProfilePage = lazy(() => import('@/features/self/SelfPages').then((m) => ({ default: m.MyProfilePage })));
const CoursesPage = lazy(() => import('@/features/trn/CoursesPage').then((m) => ({ default: m.CoursesPage })));
const NeedsPage = lazy(() => import('@/features/trn/NeedsAndReport').then((m) => ({ default: m.NeedsPage })));
const TrainingReportPage = lazy(() => import('@/features/trn/NeedsAndReport').then((m) => ({ default: m.TrainingReportPage })));
const CommitmentsPage = lazy(() => import('@/features/trn/CommitmentsPage').then((m) => ({ default: m.CommitmentsPage })));
const AttendancePage = lazy(() => import('@/features/time/AttendancePages').then((m) => ({ default: m.AttendancePage })));
const AttendancePeriodsPage = lazy(() => import('@/features/time/AttendancePages').then((m) => ({ default: m.AttendancePeriodsPage })));
const RawPunchesPage = lazy(() => import('@/features/time/AttendancePages').then((m) => ({ default: m.RawPunchesPage })));
const LeavesPage = lazy(() => import('@/features/time/LeavesPage').then((m) => ({ default: m.LeavesPage })));
const TimeClocksPage = lazy(() => import('@/features/time/TimeClocksPage').then((m) => ({ default: m.TimeClocksPage })));
const GeofencesPage = lazy(() => import('@/features/time/MobilePunchPages').then((m) => ({ default: m.GeofencesPage })));
const FaceProfilesPage = lazy(() => import('@/features/time/FacePages').then((m) => ({ default: m.FaceProfilesPage })));
const MobilePunchesPage = lazy(() => import('@/features/time/MobilePunchPages').then((m) => ({ default: m.MobilePunchesPage })));
const RostersPage = lazy(() => import('@/features/time/RosterPages').then((m) => ({ default: m.RostersPage })));
const SwapsPage = lazy(() => import('@/features/time/SwapsPage').then((m) => ({ default: m.SwapsPage })));
const SchedulePage = lazy(() => import('@/features/time/ShiftPages').then((m) => ({ default: m.SchedulePage })));
const WorkShiftsPage = lazy(() => import('@/features/time/ShiftPages').then((m) => ({ default: m.WorkShiftsPage })));
const PayrollPeriodsPage = lazy(() => import('@/features/pay/PayrollPages').then((m) => ({ default: m.PayrollPeriodsPage })));
const PayslipsPage = lazy(() => import('@/features/pay/PayrollPages').then((m) => ({ default: m.PayslipsPage })));
const BankFileTemplatesPage = lazy(() => import('@/features/pay/BankPayments').then((m) => ({ default: m.BankFileTemplatesPage })));
const SalaryPoliciesPage = lazy(() => import('@/features/pay/PolicyPages').then((m) => ({ default: m.SalaryPoliciesPage })));
const BudgetsPage = lazy(() => import('@/features/fin/BudgetsPage').then((m) => ({ default: m.BudgetsPage })));
const DebtsPage = lazy(() => import('@/features/fin/RequestsAndPayments').then((m) => ({ default: m.DebtsPage })));
const FinanceRequestsPage = lazy(() => import('@/features/fin/RequestsAndPayments').then((m) => ({ default: m.FinanceRequestsPage })));
const PaymentsPage = lazy(() => import('@/features/fin/RequestsAndPayments').then((m) => ({ default: m.PaymentsPage })));
const CaseReportPage = lazy(() => import('@/features/case/CasePages').then((m) => ({ default: m.CaseReportPage })));
const SlaPoliciesPage = lazy(() => import('@/features/case/CasePages').then((m) => ({ default: m.SlaPoliciesPage })));
const CasesPage = lazy(() => import('@/features/case/CasesPage').then((m) => ({ default: m.CasesPage })));
const CareProgramsPage = lazy(() => import('@/features/crm/CareProgramsPage').then((m) => ({ default: m.CareProgramsPage })));
const PublicSurveyPage = lazy(() => import('@/features/crm/PublicSurveyPage').then((m) => ({ default: m.PublicSurveyPage })));
const CareTasksPage = lazy(() => import('@/features/crm/CrmPages').then((m) => ({ default: m.CareTasksPage })));
const CrmReportPage = lazy(() => import('@/features/crm/CrmPages').then((m) => ({ default: m.CrmReportPage })));
const CustomersPage = lazy(() => import('@/features/crm/CustomersPage').then((m) => ({ default: m.CustomersPage })));
const ProjectsPage = lazy(() => import('@/features/prj/ProjectsPage').then((m) => ({ default: m.ProjectsPage })));
const ProjectReportPage = lazy(() => import('@/features/prj/TimesheetPages').then((m) => ({ default: m.ProjectReportPage })));
const TimesheetsPage = lazy(() => import('@/features/prj/TimesheetPages').then((m) => ({ default: m.TimesheetsPage })));
const ActionsPage = lazy(() => import('@/features/rsk/ActionsPage').then((m) => ({ default: m.ActionsPage })));
const IncidentsPage = lazy(() => import('@/features/rsk/IncidentsPage').then((m) => ({ default: m.IncidentsPage })));
const RiskReportPage = lazy(() => import('@/features/rsk/RiskReportPage').then((m) => ({ default: m.RiskReportPage })));
const RisksPage = lazy(() => import('@/features/rsk/RisksPage').then((m) => ({ default: m.RisksPage })));
const PartnersPage = lazy(() => import('@/features/pur/PartnersPage').then((m) => ({ default: m.PartnersPage })));
const PurchaseOrdersPage = lazy(() => import('@/features/pur/PurchaseOrdersPage').then((m) => ({ default: m.PurchaseOrdersPage })));
const PurchaseRequestsPage = lazy(() => import('@/features/pur/PurchaseRequestsPage').then((m) => ({ default: m.PurchaseRequestsPage })));
const ItemsPage = lazy(() => import('@/features/inv/CatalogPages').then((m) => ({ default: m.ItemsPage })));
const StockPage = lazy(() => import('@/features/inv/CatalogPages').then((m) => ({ default: m.StockPage })));
const WarehousesPage = lazy(() => import('@/features/inv/CatalogPages').then((m) => ({ default: m.WarehousesPage })));
const MovementsPage = lazy(() => import('@/features/inv/StockOperations').then((m) => ({ default: m.MovementsPage })));
const ReservationsPage = lazy(() => import('@/features/inv/StockOperations').then((m) => ({ default: m.ReservationsPage })));
const StockCountsPage = lazy(() => import('@/features/inv/StockOperations').then((m) => ({ default: m.StockCountsPage })));
const EmployeesPage = lazy(() => import('@/features/hr/EmployeesPage').then((m) => ({ default: m.EmployeesPage })));
const RolesPage = lazy(() => import('@/features/iam/RolesPage').then((m) => ({ default: m.RolesPage })));
const UsersPage = lazy(() => import('@/features/iam/UsersPage').then((m) => ({ default: m.UsersPage })));
const BranchesPage = lazy(() => import('@/features/org/BranchesPage').then((m) => ({ default: m.BranchesPage })));
const DepartmentsPage = lazy(() => import('@/features/org/DepartmentsPage').then((m) => ({ default: m.DepartmentsPage })));
const PositionsPage = lazy(() => import('@/features/org/PositionsPage').then((m) => ({ default: m.PositionsPage })));
const ApprovalInboxPage = lazy(() => import('@/features/sys/ApprovalInboxPage').then((m) => ({ default: m.ApprovalInboxPage })));
const ImportsPage = lazy(() => import('@/features/sys/ImportsPage').then((m) => ({ default: m.ImportsPage })));
const InstancesPage = lazy(() => import('@/features/sys/InstancesPage').then((m) => ({ default: m.InstancesPage })));
const WorkflowReportPage = lazy(() => import('@/features/sys/InstancesPage').then((m) => ({ default: m.WorkflowReportPage })));
const DelegationsPage = lazy(() => import('@/features/sys/SysPages').then((m) => ({ default: m.DelegationsPage })));
const IntegrationPage = lazy(() => import('@/features/sys/SysPages').then((m) => ({ default: m.IntegrationPage })));
const LanguageLibraryPage = lazy(() => import('@/features/sys/LanguageLibraryPage').then((m) => ({ default: m.LanguageLibraryPage })));
const SettingsPage = lazy(() => import('@/features/sys/SettingsPage').then((m) => ({ default: m.SettingsPage })));
const AdminToolsPage = lazy(() => import('@/features/sys/AdminToolsPage').then((m) => ({ default: m.AdminToolsPage })));
const WorkflowsPage = lazy(() => import('@/features/sys/WorkflowsPage').then((m) => ({ default: m.WorkflowsPage })));
// Tối ưu 2026-12-06: cổng khách hàng, trang đăng nhập và trang nhận mã OIDC không nằm trong gói khởi động của cán bộ đã đăng nhập.
const PortalLayout = lazy(() => import('@/layout/PortalLayout').then((m) => ({ default: m.PortalLayout })));
const LoginPage = lazy(() => import('@/pages/LoginPage').then((m) => ({ default: m.LoginPage })));
const AuthCallbackPage = lazy(() => import('@/pages/AuthCallbackPage').then((m) => ({ default: m.AuthCallbackPage })));
const PortalCaseDetailPage = lazy(() => import('@/features/portal/PortalPages').then((m) => ({ default: m.PortalCaseDetailPage })));
const PortalCasesPage = lazy(() => import('@/features/portal/PortalPages').then((m) => ({ default: m.PortalCasesPage })));
const PortalNotificationsPage = lazy(() => import('@/features/portal/PortalPages').then((m) => ({ default: m.PortalNotificationsPage })));
const PortalProfilePage = lazy(() => import('@/features/portal/PortalPages').then((m) => ({ default: m.PortalProfilePage })));

/** Chờ nạp gói của trang (bên trong layout nên menu, thanh tiêu đề không nháy). */
export function PageFallback() {
  return <Spin size="large" style={{ display: 'block', marginTop: 120 }} />;
}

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
  { path: '/login', element: <Suspense fallback={<PageFallback />}><LoginPage /></Suspense> },
  // KT-01: máy chủ OIDC chuyển về kèm mã ủy quyền.
  { path: '/auth/callback', element: <Suspense fallback={<PageFallback />}><AuthCallbackPage /></Suspense> },
  // Khảo sát hài lòng công khai (chốt 2026-11-14): không đăng nhập.
  { path: '/survey/:token', element: <Suspense fallback={<PageFallback />}><PublicSurveyPage /></Suspense> },
  {
    // Cổng EXT (chốt 2026-11-14): tài khoản đối tác chỉ dùng khu này.
    path: '/portal',
    element: (
      <RequireAuth>
        <Suspense fallback={<PageFallback />}><PortalLayout /></Suspense>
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
      // C2: việc tiếp nhận của tôi – người phụ trách là tài khoản có quyền cấp tài khoản / giao thiết bị / ghi danh đào tạo, hoặc người lập hồ sơ.
      { path: 'hr/hiring-tasks', element: <MyHiringTasksPage /> },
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
      { path: 'time/face-profiles', element: guard([P.face.manage], <FaceProfilesPage />) },
      { path: 'time/rosters', element: guard([P.roster.read], <RostersPage />) },
      { path: 'time/swaps', element: guard([P.shiftSwap.create, P.shiftSwap.read], <SwapsPage />) },
      { path: 'pay/periods', element: guard([P.payrollPeriod.read], <PayrollPeriodsPage />) },
      { path: 'pay/policies', element: guard([P.salaryPolicy.read], <SalaryPoliciesPage />) },
      { path: 'pay/payslips', element: guard([P.payslip.read], <PayslipsPage />) },
      { path: 'pay/bank-templates', element: guard([P.bankFile.manage, P.bankFile.export], <BankFileTemplatesPage />) },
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
      { path: 'sys/languages', element: guard([P.language.manage], <LanguageLibraryPage />) },
      { path: 'sys/admin-tools', element: guard([P.adminOverride.read, P.adminOverride.workflow, P.adminOverride.edit], <AdminToolsPage />) },
      { path: '*', element: <NotFound /> },
    ],
  },
];

export function Providers({ client, children }: { client: QueryClient; children: ReactNode }) {
  return (
    <ThemeModeProvider locale={antdLocale()}>
      <AntApp>
        <QueryClientProvider client={client}>
          <AuthProvider>{children}</AuthProvider>
        </QueryClientProvider>
      </AntApp>
    </ThemeModeProvider>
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
