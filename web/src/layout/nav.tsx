import {
  ApartmentOutlined,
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
      { path: '/trn/report', label: vi.nav2.trainingReport, icon: <AuditOutlined />, anyOf: [P.trnReport.read] },
    ],
  },
  {
    key: 'ast',
    label: vi.nav2.equipmentGroup,
    icon: <ToolOutlined />,
    children: [
      { path: '/ast/equipment', label: vi.nav2.equipment, icon: <ToolOutlined />, anyOf: [P.equipment.read] },
      { path: '/ast/types', label: vi.nav2.equipmentTypes, icon: <ApartmentOutlined />, anyOf: [P.equipmentType.read] },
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
  { path: '/doc/documents', label: vi.nav.documents, icon: <FileTextOutlined />, anyOf: [P.document.read] },
  {
    key: 'eml',
    label: vi.nav2.emailGroup,
    icon: <MailOutlined />,
    children: [
      { path: '/eml/campaigns', label: vi.nav2.campaigns, icon: <MailOutlined />, anyOf: [P.campaign.read] },
      { path: '/eml/templates', label: vi.nav2.templates, icon: <FileTextOutlined />, anyOf: [P.emailTemplate.read] },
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
