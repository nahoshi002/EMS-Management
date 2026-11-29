import {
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
  AuditOutlined,
  BankOutlined,
  CheckSquareOutlined,
  FileTextOutlined,
  HomeOutlined,
  IdcardOutlined,
  SafetyOutlined,
  TeamOutlined,
  UserOutlined,
} from '@ant-design/icons';
import type { ReactNode } from 'react';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';

export interface NavLeaf {
  path: string;
  label: string;
  icon: ReactNode;
  /** Hiện mục khi người dùng có ít nhất một quyền trong danh sách (rỗng = luôn hiện). */
  anyOf: readonly string[];
}

export interface NavGroup {
  key: string;
  label: string;
  icon: ReactNode;
  children: NavLeaf[];
}

export type NavItem = NavLeaf | NavGroup;

export const isGroup = (item: NavItem): item is NavGroup => 'children' in item;

export const NAV: NavItem[] = [
  { path: '/', label: vi.nav.home, icon: <HomeOutlined />, anyOf: [] },
  { path: '/approvals', label: vi.nav.approvals, icon: <CheckSquareOutlined />, anyOf: [P.workflowTask.decide] },
  {
    key: 'org',
    label: vi.nav.organization,
    icon: <ApartmentOutlined />,
    children: [
      { path: '/org/branches', label: vi.nav.branches, icon: <BankOutlined />, anyOf: [P.branch.read] },
      { path: '/org/departments', label: vi.nav.departments, icon: <ApartmentOutlined />, anyOf: [P.department.read] },
      { path: '/org/positions', label: vi.nav.positions, icon: <IdcardOutlined />, anyOf: [P.position.read] },
    ],
  },
  {
    key: 'hr',
    label: vi.nav.humanResource,
    icon: <TeamOutlined />,
    children: [
      { path: '/hr/employees', label: vi.nav.employees, icon: <TeamOutlined />, anyOf: [P.employee.read] },
      { path: '/hr/evaluations', label: vi.nav2.evaluations, icon: <AuditOutlined />, anyOf: [P.evaluation.read, P.evaluation.manage] },
      { path: '/hr/probations', label: vi.nav2.probations, icon: <IdcardOutlined />, anyOf: [P.probation.read, P.probation.manage] },
      { path: '/hr/change-requests', label: vi.nav2.changeRequests, icon: <AuditOutlined />, anyOf: [P.employee.read] },
      { path: '/hr/report', label: vi.reports.menuHr, icon: <AuditOutlined />, anyOf: [P.employee.report] },
    ],
  },
  {
    key: 'time',
    label: vi.time.group,
    icon: <ClockCircleOutlined />,
    children: [
      { path: '/time/attendance', label: vi.time.attendance, icon: <ClockCircleOutlined />, anyOf: [P.attendance.read] },
      { path: '/time/leaves', label: vi.time.leaves, icon: <CalendarOutlined />, anyOf: [P.leave.read, P.leave.create] },
      { path: '/time/schedule', label: vi.time.schedule, icon: <CalendarOutlined />, anyOf: [P.shiftAssignment.read] },
      { path: '/time/periods', label: vi.time.periods, icon: <AuditOutlined />, anyOf: [P.attendancePeriod.read] },
      { path: '/time/shifts', label: vi.time.shifts, icon: <ClockCircleOutlined />, anyOf: [P.workShift.read] },
      { path: '/time/raw', label: vi.time.raw, icon: <FileTextOutlined />, anyOf: [P.attendanceRaw.read] },
      { path: '/time/rosters', label: vi.time.roster.title, icon: <CalendarOutlined />, anyOf: [P.roster.read] },
      { path: '/time/swaps', label: vi.time.swap.title, icon: <CalendarOutlined />, anyOf: [P.shiftSwap.create, P.shiftSwap.read] },
      { path: '/time/clocks', label: vi.time.clock.title, icon: <ClockCircleOutlined />, anyOf: [P.timeClock.read] },
      { path: '/time/geofences', label: vi.time.mobile.geofences, icon: <EnvironmentOutlined />, anyOf: [P.geofence.read] },
      { path: '/time/mobile-punches', label: vi.time.mobile.punches, icon: <MobileOutlined />, anyOf: [P.mobilePunch.review] },
    ],
  },
  {
    key: 'pay',
    label: vi.pay.group,
    icon: <DollarOutlined />,
    children: [
      { path: '/pay/periods', label: vi.pay.periods, icon: <DollarOutlined />, anyOf: [P.payrollPeriod.read] },
      { path: '/pay/policies', label: vi.pay.policies, icon: <AuditOutlined />, anyOf: [P.salaryPolicy.read] },
      { path: '/pay/payslips', label: vi.pay.payslips, icon: <IdcardOutlined />, anyOf: [P.payslip.read] },
    ],
  },
  {
    key: 'fin',
    label: vi.fin.group,
    icon: <AccountBookOutlined />,
    children: [
      { path: '/fin/requests', label: vi.fin.requests, icon: <AccountBookOutlined />, anyOf: [P.financeRequest.read, P.financeRequest.create] },
      { path: '/fin/payments', label: vi.fin.payments, icon: <DollarOutlined />, anyOf: [P.payment.read] },
      { path: '/fin/budgets', label: vi.fin.budgets, icon: <AuditOutlined />, anyOf: [P.budget.read] },
      { path: '/fin/budget-report', label: vi.reports.menuBudget, icon: <AuditOutlined />, anyOf: [P.budget.report] },
      { path: '/fin/debts', label: vi.fin.debts, icon: <AuditOutlined />, anyOf: [P.debt.read] },
    ],
  },
  {
    key: 'pur',
    label: vi.pur.group,
    icon: <ShoppingCartOutlined />,
    children: [
      { path: '/pur/requests', label: vi.pur.requests, icon: <ShoppingCartOutlined />, anyOf: [P.purchaseRequest.read, P.purchaseRequest.create] },
      { path: '/pur/orders', label: vi.pur.orders, icon: <FileTextOutlined />, anyOf: [P.purchaseOrder.read] },
      { path: '/pur/partners', label: vi.pur.partners, icon: <TeamOutlined />, anyOf: [P.partner.read, P.supplier.read] },
    ],
  },
  {
    key: 'inv',
    label: vi.inv.group,
    icon: <InboxOutlined />,
    children: [
      { path: '/inv/stock', label: vi.inv.stock, icon: <InboxOutlined />, anyOf: [P.item.read, P.warehouse.read] },
      { path: '/inv/movements', label: vi.inv.movements, icon: <FileTextOutlined />, anyOf: [P.stockMovement.read] },
      { path: '/inv/reservations', label: vi.inv.reservations, icon: <CalendarOutlined />, anyOf: [P.stockReservation.read] },
      { path: '/inv/counts', label: vi.inv.counts, icon: <AuditOutlined />, anyOf: [P.stockCount.manage, P.stockMovement.read] },
      { path: '/inv/items', label: vi.inv.items, icon: <ApartmentOutlined />, anyOf: [P.item.read] },
      { path: '/inv/warehouses', label: vi.inv.warehouses, icon: <BankOutlined />, anyOf: [P.warehouse.read] },
    ],
  },
  {
    key: 'prj',
    label: vi.prj.group,
    icon: <ProjectOutlined />,
    children: [
      { path: '/prj/projects', label: vi.prj.projects, icon: <ProjectOutlined />, anyOf: [P.project.read, P.project.create] },
      { path: '/prj/timesheets', label: vi.prj.timesheets, icon: <ClockCircleOutlined />, anyOf: [P.timesheet.read, P.timesheet.record] },
      { path: '/prj/report', label: vi.prj.report, icon: <AuditOutlined />, anyOf: [P.project.report] },
    ],
  },
  {
    key: 'rsk',
    label: vi.rsk.group,
    icon: <WarningOutlined />,
    children: [
      { path: '/rsk/risks', label: vi.rsk.risks, icon: <WarningOutlined />, anyOf: [P.risk.read] },
      { path: '/rsk/incidents', label: vi.rsk.incidents, icon: <AlertOutlined />, anyOf: [P.incident.read] },
      { path: '/rsk/actions', label: vi.rsk.actions, icon: <CheckSquareOutlined />, anyOf: [P.correctiveAction.read] },
      { path: '/rsk/report', label: vi.rsk.report, icon: <AuditOutlined />, anyOf: [P.rskReport.read] },
    ],
  },
  {
    key: 'crm',
    label: vi.crm.group,
    icon: <ContactsOutlined />,
    children: [
      { path: '/crm/customers', label: vi.crm.customers, icon: <ContactsOutlined />, anyOf: [P.customer.read, P.customer.create] },
      { path: '/crm/care', label: vi.crm.careTasks, icon: <CalendarOutlined />, anyOf: [P.customer.read] },
      { path: '/crm/care-programs', label: vi.crm.programs.title, icon: <CalendarOutlined />, anyOf: [P.customer.read] },
      { path: '/crm/zalo-followers', label: vi.crm.care.zaloOa.followersTitle, icon: <ContactsOutlined />, anyOf: [P.customer.read] },
      { path: '/crm/report', label: vi.crm.report, icon: <AuditOutlined />, anyOf: [P.crmReport.read] },
    ],
  },
  {
    key: 'case',
    label: vi.cs.group,
    icon: <CustomerServiceOutlined />,
    children: [
      { path: '/case/cases', label: vi.cs.cases, icon: <CustomerServiceOutlined />, anyOf: [P.caseFile.read] },
      { path: '/case/sla', label: vi.cs.slaPolicies, icon: <ClockCircleOutlined />, anyOf: [P.slaPolicy.manage] },
      { path: '/case/report', label: vi.cs.report, icon: <AuditOutlined />, anyOf: [P.caseReport.read] },
    ],
  },
  {
    key: 'sys',
    label: vi.sys.group,
    icon: <SettingOutlined />,
    children: [
      { path: '/sys/workflows', label: vi.sys.workflows, icon: <ApartmentOutlined />, anyOf: [P.workflowDefinition.read] },
      { path: '/sys/instances', label: vi.sys.instances, icon: <FileTextOutlined />, anyOf: [P.workflowInstance.read] },
      { path: '/sys/report', label: vi.sys.report, icon: <AuditOutlined />, anyOf: [P.workflowInstance.report] },
      { path: '/sys/delegations', label: vi.sys.delegations, icon: <TeamOutlined />, anyOf: [P.delegation.read] },
      { path: '/sys/imports', label: vi.sys.imports, icon: <InboxOutlined />, anyOf: [P.importBatch.read] },
      { path: '/sys/integration', label: vi.sys.integration, icon: <SafetyOutlined />, anyOf: [P.integrationMessage.read] },
      { path: '/sys/settings', label: vi.sys.settings.title, icon: <SettingOutlined />, anyOf: [P.setting.read] },
      { path: '/sys/admin-tools', label: vi.adminTools.title, icon: <ToolOutlined />, anyOf: [P.adminOverride.read, P.adminOverride.workflow, P.adminOverride.edit] },
    ],
  },
  {
    key: 'cer',
    label: vi.nav2.credentialGroup,
    icon: <SafetyCertificateOutlined />,
    children: [
      { path: '/cer/credentials', label: vi.nav2.credentials, icon: <IdcardOutlined />, anyOf: [P.credential.read, P.credential.create] },
      { path: '/cer/types', label: vi.nav2.credentialTypes, icon: <SafetyCertificateOutlined />, anyOf: [P.credentialType.manage, P.credential.read] },
      { path: '/cer/requirements', label: vi.nav2.positionRequirements, icon: <IdcardOutlined />, anyOf: [P.positionRequirement.manage, P.credential.read] },
      { path: '/cer/competency', label: vi.nav2.competency, icon: <AuditOutlined />, anyOf: [P.cerReport.read] },
    ],
  },
  {
    key: 'trn',
    label: vi.nav2.trainingGroup,
    icon: <BookOutlined />,
    children: [
      { path: '/trn/courses', label: vi.nav2.courses, icon: <CalendarOutlined />, anyOf: [P.course.read] },
      { path: '/trn/needs', label: vi.nav2.needs, icon: <BookOutlined />, anyOf: [P.need.read, P.need.create] },
      { path: '/trn/commitments', label: vi.nav2.commitments, icon: <SafetyCertificateOutlined />, anyOf: [P.commitment.read] },
      { path: '/trn/report', label: vi.nav2.trainingReport, icon: <AuditOutlined />, anyOf: [P.trnReport.read] },
    ],
  },
  {
    key: 'ast',
    label: vi.nav2.equipmentGroup,
    icon: <ToolOutlined />,
    children: [
      { path: '/ast/equipment', label: vi.nav2.equipment, icon: <ToolOutlined />, anyOf: [P.equipment.read] },
      { path: '/ast/maintenance', label: vi.ast.maintenanceList, icon: <ToolOutlined />, anyOf: [P.equipment.read] },
      { path: '/ast/types', label: vi.nav2.equipmentTypes, icon: <ApartmentOutlined />, anyOf: [P.equipmentType.read] },
      { path: '/ast/report', label: vi.reports.menuEquipment, icon: <AuditOutlined />, anyOf: [P.equipment.report] },
      { path: '/eqc/certificates', label: vi.nav2.certificates, icon: <ExperimentOutlined />, anyOf: [P.certificate.read] },
      { path: '/eqc/requirements', label: vi.nav2.requirements, icon: <SafetyOutlined />, anyOf: [P.requirement.read] },
    ],
  },
  {
    key: 'iam',
    label: vi.nav.security,
    icon: <SafetyOutlined />,
    children: [
      { path: '/iam/users', label: vi.nav.users, icon: <UserOutlined />, anyOf: [P.user.read] },
      { path: '/iam/roles', label: vi.nav.roles, icon: <AuditOutlined />, anyOf: [P.role.read] },
    ],
  },
  {
    key: 'doc',
    label: vi.nav.documents,
    icon: <FileTextOutlined />,
    children: [
      { path: '/doc/documents', label: vi.document.registry, icon: <FileTextOutlined />, anyOf: [P.document.read] },
      { path: '/doc/my', label: vi.document.my, icon: <FileTextOutlined />, anyOf: [P.document.read] },
      { path: '/doc/types', label: vi.document.types, icon: <FileTextOutlined />, anyOf: [P.document.read] },
      { path: '/doc/report', label: vi.document.report, icon: <FileTextOutlined />, anyOf: [P.document.report] },
    ],
  },
  {
    key: 'eml',
    label: vi.nav2.emailGroup,
    icon: <MailOutlined />,
    children: [
      { path: '/eml/campaigns', label: vi.nav2.campaigns, icon: <MailOutlined />, anyOf: [P.campaign.read] },
      { path: '/eml/queue', label: vi.nav2.emailQueue, icon: <InboxOutlined />, anyOf: [P.emailMessage.read] },
      { path: '/eml/templates', label: vi.nav2.templates, icon: <FileTextOutlined />, anyOf: [P.emailTemplate.read] },
      { path: '/eml/channel-messages', label: vi.crm.care.monitor, icon: <MailOutlined />, anyOf: [P.channelMessage.read] },
    ],
  },
  { path: '/notifications', label: vi.nav2.notifications, icon: <BellOutlined />, anyOf: [] },
];

/** Lọc menu theo quyền; nhóm rỗng bị ẩn. */
export function visibleNav(canAny: (perms: readonly string[]) => boolean): NavItem[] {
  return NAV.flatMap((item): NavItem[] => {
    if (!isGroup(item)) return canAny(item.anyOf) ? [item] : [];
    const children = item.children.filter((c) => canAny(c.anyOf));
    return children.length > 0 ? [{ ...item, children }] : [];
  });
}
