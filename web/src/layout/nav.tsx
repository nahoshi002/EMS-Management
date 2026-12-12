import {
  BarChartOutlined,
  LineChartOutlined,
  ApartmentOutlined,
  EnvironmentOutlined,
  MobileOutlined,
  AccountBookOutlined,
  AlertOutlined,
  ContactsOutlined,
  CustomerServiceOutlined,
  ProjectOutlined,
  SettingOutlined,
  WarningOutlined,
  ShoppingCartOutlined,
  InboxOutlined,
  ClockCircleOutlined,
  DollarOutlined,
  BellOutlined,
  BookOutlined,
  CalendarOutlined,
  ExperimentOutlined,
  MailOutlined,
  SafetyCertificateOutlined,
  ToolOutlined,
  TranslationOutlined,
  AuditOutlined,
  BankOutlined,
  CheckSquareOutlined,
  FileTextOutlined,
  HomeOutlined,
  IdcardOutlined,
  SafetyOutlined,
  ScanOutlined,
  TeamOutlined,
  UserOutlined,
} from '@ant-design/icons';
import type { ReactNode } from 'react';
import { P } from '@/auth/permissions';
import { tx } from '@/i18n';

export type NavSection = 'business' | 'reports' | 'admin';

export interface NavLeaf {
  path: string;
  label: string;
  icon: ReactNode;
  /** Hiện mục khi người dùng có ít nhất một quyền trong danh sách (rỗng = luôn hiện). */
  anyOf: readonly string[];
  /** Nhóm tiêu đề trên menu (không có = khu "việc của tôi" trên cùng). */
  section?: NavSection;
}

export interface NavGroup {
  key: string;
  label: string;
  icon: ReactNode;
  children: NavLeaf[];
  section?: NavSection;
}

export type NavItem = NavLeaf | NavGroup;

export const isGroup = (item: NavItem): item is NavGroup => 'children' in item;

export const SECTION_LABEL: Record<NavSection, () => string> = {
  business: () => tx.nav.sectionBusiness,
  reports: () => tx.nav.sectionReports,
  admin: () => tx.nav.sectionAdmin,
};

/**
 * Menu trái (sắp xếp lại 2026-12-06 theo chức năng):
 * - trên cùng: việc của tôi (trang chủ, việc cần duyệt, thông báo);
 * - Nghiệp vụ: con người (nhân sự → chứng chỉ → đào tạo → chấm công → lương), tài chính – mua sắm – kho – thiết bị,
 *   văn bản – dự án – rủi ro, khách hàng – khiếu nại – email; trong nhóm: việc hằng ngày trước, danh mục/cấu hình sau;
 * - Báo cáo: mọi báo cáo gom một nhóm (mỗi mục vẫn theo quyền báo cáo riêng);
 * - Quản trị (dưới cùng): tổ chức, tài khoản – phân quyền, quy trình – cấu hình hệ thống.
 */
export const NAV: NavItem[] = [
  { path: '/', label: tx.nav.home, icon: <HomeOutlined />, anyOf: [] },
  { path: '/approvals', label: tx.nav.approvals, icon: <CheckSquareOutlined />, anyOf: [P.workflowTask.decide] },
  { path: '/notifications', label: tx.nav2.notifications, icon: <BellOutlined />, anyOf: [] },
  {
    key: 'hr',
    section: 'business',
    label: tx.nav.humanResource,
    icon: <TeamOutlined />,
    children: [
      { path: '/hr/employees', label: tx.nav.employees, icon: <TeamOutlined />, anyOf: [P.employee.read] },
      { path: '/hr/change-requests', label: tx.nav2.changeRequests, icon: <AuditOutlined />, anyOf: [P.employee.read] },
      { path: '/hr/probations', label: tx.nav2.probations, icon: <IdcardOutlined />, anyOf: [P.probation.read, P.probation.manage] },
      // C2 (chốt 2026-12-12): việc tiếp nhận giao cho người có quyền cấp tài khoản / giao thiết bị / ghi danh đào tạo (và nhân sự quản lý tiếp nhận).
      { path: '/hr/hiring-tasks', label: tx.nav2.hiringTasks, icon: <CheckSquareOutlined />, anyOf: [P.probation.read, P.probation.manage, P.user.create, P.equipmentAssignment.manage, P.enrollment.manage] },
      { path: '/hr/evaluations', label: tx.nav2.evaluations, icon: <AuditOutlined />, anyOf: [P.evaluation.read, P.evaluation.manage] },
    ],
  },
  {
    key: 'cer',
    section: 'business',
    label: tx.nav2.credentialGroup,
    icon: <SafetyCertificateOutlined />,
    children: [
      { path: '/cer/credentials', label: tx.nav2.credentials, icon: <IdcardOutlined />, anyOf: [P.credential.read, P.credential.create] },
      { path: '/cer/requirements', label: tx.nav2.positionRequirements, icon: <IdcardOutlined />, anyOf: [P.positionRequirement.manage, P.credential.read] },
      { path: '/cer/types', label: tx.nav2.credentialTypes, icon: <SafetyCertificateOutlined />, anyOf: [P.credentialType.manage, P.credential.read] },
    ],
  },
  {
    key: 'trn',
    section: 'business',
    label: tx.nav2.trainingGroup,
    icon: <BookOutlined />,
    children: [
      { path: '/trn/courses', label: tx.nav2.courses, icon: <CalendarOutlined />, anyOf: [P.course.read] },
      { path: '/trn/needs', label: tx.nav2.needs, icon: <BookOutlined />, anyOf: [P.need.read, P.need.create] },
      { path: '/trn/commitments', label: tx.nav2.commitments, icon: <SafetyCertificateOutlined />, anyOf: [P.commitment.read] },
    ],
  },
  {
    key: 'time',
    section: 'business',
    label: tx.time.group,
    icon: <ClockCircleOutlined />,
    children: [
      { path: '/time/attendance', label: tx.time.attendance, icon: <ClockCircleOutlined />, anyOf: [P.attendance.read] },
      { path: '/time/leaves', label: tx.time.leaves, icon: <CalendarOutlined />, anyOf: [P.leave.read, P.leave.create] },
      { path: '/time/swaps', label: tx.time.swap.title, icon: <CalendarOutlined />, anyOf: [P.shiftSwap.create, P.shiftSwap.read] },
      { path: '/time/schedule', label: tx.time.schedule, icon: <CalendarOutlined />, anyOf: [P.shiftAssignment.read] },
      { path: '/time/rosters', label: tx.time.roster.title, icon: <CalendarOutlined />, anyOf: [P.roster.read] },
      { path: '/time/periods', label: tx.time.periods, icon: <AuditOutlined />, anyOf: [P.attendancePeriod.read] },
      { path: '/time/mobile-punches', label: tx.time.mobile.punches, icon: <MobileOutlined />, anyOf: [P.mobilePunch.review] },
      { path: '/time/raw', label: tx.time.raw, icon: <FileTextOutlined />, anyOf: [P.attendanceRaw.read] },
      { path: '/time/shifts', label: tx.time.shifts, icon: <ClockCircleOutlined />, anyOf: [P.workShift.read] },
      { path: '/time/clocks', label: tx.time.clock.title, icon: <ClockCircleOutlined />, anyOf: [P.timeClock.read] },
      { path: '/time/geofences', label: tx.time.mobile.geofences, icon: <EnvironmentOutlined />, anyOf: [P.geofence.read] },
      { path: '/time/face-profiles', label: tx.time.face.title, icon: <ScanOutlined />, anyOf: [P.face.manage] },
    ],
  },
  {
    key: 'pay',
    section: 'business',
    label: tx.pay.group,
    icon: <DollarOutlined />,
    children: [
      { path: '/pay/periods', label: tx.pay.periods, icon: <DollarOutlined />, anyOf: [P.payrollPeriod.read] },
      { path: '/pay/payslips', label: tx.pay.payslips, icon: <IdcardOutlined />, anyOf: [P.payslip.read] },
      { path: '/pay/policies', label: tx.pay.policies, icon: <AuditOutlined />, anyOf: [P.salaryPolicy.read] },
      { path: '/pay/bank-templates', label: tx.pay.bank.templates, icon: <BankOutlined />, anyOf: [P.bankFile.manage, P.bankFile.export] },
    ],
  },
  {
    key: 'fin',
    section: 'business',
    label: tx.fin.group,
    icon: <AccountBookOutlined />,
    children: [
      { path: '/fin/requests', label: tx.fin.requests, icon: <AccountBookOutlined />, anyOf: [P.financeRequest.read, P.financeRequest.create] },
      { path: '/fin/payments', label: tx.fin.payments, icon: <DollarOutlined />, anyOf: [P.payment.read] },
      { path: '/fin/debts', label: tx.fin.debts, icon: <AuditOutlined />, anyOf: [P.debt.read] },
      { path: '/fin/budgets', label: tx.fin.budgets, icon: <AuditOutlined />, anyOf: [P.budget.read] },
    ],
  },
  {
    key: 'pur',
    section: 'business',
    label: tx.pur.group,
    icon: <ShoppingCartOutlined />,
    children: [
      { path: '/pur/requests', label: tx.pur.requests, icon: <ShoppingCartOutlined />, anyOf: [P.purchaseRequest.read, P.purchaseRequest.create] },
      { path: '/pur/orders', label: tx.pur.orders, icon: <FileTextOutlined />, anyOf: [P.purchaseOrder.read] },
      { path: '/pur/partners', label: tx.pur.partners, icon: <TeamOutlined />, anyOf: [P.partner.read, P.supplier.read] },
    ],
  },
  {
    key: 'inv',
    section: 'business',
    label: tx.inv.group,
    icon: <InboxOutlined />,
    children: [
      { path: '/inv/stock', label: tx.inv.stock, icon: <InboxOutlined />, anyOf: [P.item.read, P.warehouse.read] },
      { path: '/inv/movements', label: tx.inv.movements, icon: <FileTextOutlined />, anyOf: [P.stockMovement.read] },
      { path: '/inv/reservations', label: tx.inv.reservations, icon: <CalendarOutlined />, anyOf: [P.stockReservation.read] },
      { path: '/inv/counts', label: tx.inv.counts, icon: <AuditOutlined />, anyOf: [P.stockCount.manage, P.stockMovement.read] },
      { path: '/inv/items', label: tx.inv.items, icon: <ApartmentOutlined />, anyOf: [P.item.read] },
      { path: '/inv/warehouses', label: tx.inv.warehouses, icon: <BankOutlined />, anyOf: [P.warehouse.read] },
    ],
  },
  {
    key: 'ast',
    section: 'business',
    label: tx.nav2.equipmentGroup,
    icon: <ToolOutlined />,
    children: [
      { path: '/ast/equipment', label: tx.nav2.equipment, icon: <ToolOutlined />, anyOf: [P.equipment.read] },
      { path: '/ast/maintenance', label: tx.ast.maintenanceList, icon: <ToolOutlined />, anyOf: [P.equipment.read] },
      { path: '/eqc/certificates', label: tx.nav2.certificates, icon: <ExperimentOutlined />, anyOf: [P.certificate.read] },
      { path: '/eqc/requirements', label: tx.nav2.requirements, icon: <SafetyOutlined />, anyOf: [P.requirement.read] },
      { path: '/ast/types', label: tx.nav2.equipmentTypes, icon: <ApartmentOutlined />, anyOf: [P.equipmentType.read] },
    ],
  },
  {
    key: 'doc',
    section: 'business',
    label: tx.nav.documents,
    icon: <FileTextOutlined />,
    children: [
      { path: '/doc/my', label: tx.document.my, icon: <FileTextOutlined />, anyOf: [P.document.read] },
      { path: '/doc/documents', label: tx.document.registry, icon: <FileTextOutlined />, anyOf: [P.document.read] },
      { path: '/doc/types', label: tx.document.types, icon: <FileTextOutlined />, anyOf: [P.document.read] },
    ],
  },
  {
    key: 'prj',
    section: 'business',
    label: tx.prj.group,
    icon: <ProjectOutlined />,
    children: [
      { path: '/prj/projects', label: tx.prj.projects, icon: <ProjectOutlined />, anyOf: [P.project.read, P.project.create] },
      { path: '/prj/timesheets', label: tx.prj.timesheets, icon: <ClockCircleOutlined />, anyOf: [P.timesheet.read, P.timesheet.record] },
    ],
  },
  {
    key: 'rsk',
    section: 'business',
    label: tx.rsk.group,
    icon: <WarningOutlined />,
    children: [
      { path: '/rsk/risks', label: tx.rsk.risks, icon: <WarningOutlined />, anyOf: [P.risk.read] },
      { path: '/rsk/incidents', label: tx.rsk.incidents, icon: <AlertOutlined />, anyOf: [P.incident.read] },
      { path: '/rsk/actions', label: tx.rsk.actions, icon: <CheckSquareOutlined />, anyOf: [P.correctiveAction.read] },
    ],
  },
  {
    key: 'crm',
    section: 'business',
    label: tx.crm.group,
    icon: <ContactsOutlined />,
    children: [
      { path: '/crm/customers', label: tx.crm.customers, icon: <ContactsOutlined />, anyOf: [P.customer.read, P.customer.create] },
      { path: '/crm/care', label: tx.crm.careTasks, icon: <CalendarOutlined />, anyOf: [P.customer.read] },
      { path: '/crm/care-programs', label: tx.crm.programs.title, icon: <CalendarOutlined />, anyOf: [P.customer.read] },
      { path: '/crm/zalo-followers', label: tx.crm.care.zaloOa.followersTitle, icon: <ContactsOutlined />, anyOf: [P.customer.read] },
    ],
  },
  {
    key: 'case',
    section: 'business',
    label: tx.cs.group,
    icon: <CustomerServiceOutlined />,
    children: [
      { path: '/case/cases', label: tx.cs.cases, icon: <CustomerServiceOutlined />, anyOf: [P.caseFile.read] },
      { path: '/case/sla', label: tx.cs.slaPolicies, icon: <ClockCircleOutlined />, anyOf: [P.slaPolicy.manage] },
    ],
  },
  {
    key: 'eml',
    section: 'business',
    label: tx.nav2.emailGroup,
    icon: <MailOutlined />,
    children: [
      { path: '/eml/campaigns', label: tx.nav2.campaigns, icon: <MailOutlined />, anyOf: [P.campaign.read] },
      { path: '/eml/templates', label: tx.nav2.templates, icon: <FileTextOutlined />, anyOf: [P.emailTemplate.read] },
      { path: '/eml/channel-messages', label: tx.crm.care.monitor, icon: <MailOutlined />, anyOf: [P.channelMessage.read] },
      { path: '/eml/queue', label: tx.nav2.emailQueue, icon: <InboxOutlined />, anyOf: [P.emailMessage.read] },
    ],
  },
  {
    key: 'reports',
    section: 'reports',
    label: tx.nav.reportsGroup,
    icon: <BarChartOutlined />,
    // Thứ tự: con người – tài sản – tài chính – điều hành; mỗi người chỉ thấy báo cáo thuộc quyền của mình.
    children: [
      { path: '/hr/report', label: tx.nav.reportItems.hr, icon: <TeamOutlined />, anyOf: [P.employee.report] },
      { path: '/cer/competency', label: tx.nav.reportItems.competency, icon: <SafetyCertificateOutlined />, anyOf: [P.cerReport.read] },
      { path: '/trn/report', label: tx.nav.reportItems.training, icon: <BookOutlined />, anyOf: [P.trnReport.read] },
      { path: '/ast/report', label: tx.nav.reportItems.equipment, icon: <ToolOutlined />, anyOf: [P.equipment.report] },
      { path: '/fin/budget-report', label: tx.nav.reportItems.budget, icon: <AccountBookOutlined />, anyOf: [P.budget.report] },
      { path: '/doc/report', label: tx.nav.reportItems.documents, icon: <FileTextOutlined />, anyOf: [P.document.report] },
      { path: '/prj/report', label: tx.nav.reportItems.project, icon: <ProjectOutlined />, anyOf: [P.project.report] },
      { path: '/rsk/report', label: tx.nav.reportItems.risk, icon: <WarningOutlined />, anyOf: [P.rskReport.read] },
      { path: '/crm/report', label: tx.nav.reportItems.crm, icon: <ContactsOutlined />, anyOf: [P.crmReport.read] },
      { path: '/case/report', label: tx.nav.reportItems.cases, icon: <CustomerServiceOutlined />, anyOf: [P.caseReport.read] },
      { path: '/sys/report', label: tx.nav.reportItems.workflow, icon: <LineChartOutlined />, anyOf: [P.workflowInstance.report] },
    ],
  },
  {
    key: 'org',
    section: 'admin',
    label: tx.nav.organization,
    icon: <ApartmentOutlined />,
    children: [
      { path: '/org/branches', label: tx.nav.branches, icon: <BankOutlined />, anyOf: [P.branch.read] },
      { path: '/org/departments', label: tx.nav.departments, icon: <ApartmentOutlined />, anyOf: [P.department.read] },
      { path: '/org/positions', label: tx.nav.positions, icon: <IdcardOutlined />, anyOf: [P.position.read] },
    ],
  },
  {
    key: 'iam',
    section: 'admin',
    label: tx.nav.security,
    icon: <SafetyOutlined />,
    children: [
      { path: '/iam/users', label: tx.nav.users, icon: <UserOutlined />, anyOf: [P.user.read] },
      { path: '/iam/roles', label: tx.nav.roles, icon: <AuditOutlined />, anyOf: [P.role.read] },
    ],
  },
  {
    key: 'sys',
    section: 'admin',
    label: tx.sys.group,
    icon: <SettingOutlined />,
    children: [
      { path: '/sys/workflows', label: tx.sys.workflows, icon: <ApartmentOutlined />, anyOf: [P.workflowDefinition.read] },
      { path: '/sys/instances', label: tx.sys.instances, icon: <FileTextOutlined />, anyOf: [P.workflowInstance.read] },
      { path: '/sys/delegations', label: tx.sys.delegations, icon: <TeamOutlined />, anyOf: [P.delegation.read] },
      { path: '/sys/imports', label: tx.sys.imports, icon: <InboxOutlined />, anyOf: [P.importBatch.read] },
      { path: '/sys/integration', label: tx.sys.integration, icon: <SafetyOutlined />, anyOf: [P.integrationMessage.read] },
      { path: '/sys/settings', label: tx.sys.settings.title, icon: <SettingOutlined />, anyOf: [P.setting.read] },
      { path: '/sys/languages', label: tx.languageLibrary.title, icon: <TranslationOutlined />, anyOf: [P.language.manage] },
      { path: '/sys/admin-tools', label: tx.adminTools.title, icon: <ToolOutlined />, anyOf: [P.adminOverride.read, P.adminOverride.workflow, P.adminOverride.edit] },
    ],
  },
];

/** Lọc menu theo quyền; nhóm rỗng bị ẩn. */
export function visibleNav(canAny: (perms: readonly string[]) => boolean): NavItem[] {
  return NAV.flatMap((item): NavItem[] => {
    if (!isGroup(item)) return canAny(item.anyOf) ? [item] : [];
    const children = item.children.filter((c) => canAny(c.anyOf));
    return children.length > 0 ? [{ ...item, children }] : [];
  });
}
