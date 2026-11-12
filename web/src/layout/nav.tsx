import {
  ApartmentOutlined,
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
    children: [{ path: '/hr/employees', label: vi.nav.employees, icon: <TeamOutlined />, anyOf: [P.employee.read] }],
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
];

/** Lọc menu theo quyền; nhóm rỗng bị ẩn. */
export function visibleNav(canAny: (perms: readonly string[]) => boolean): NavItem[] {
  return NAV.flatMap((item): NavItem[] => {
    if (!isGroup(item)) return canAny(item.anyOf) ? [item] : [];
    const children = item.children.filter((c) => canAny(c.anyOf));
    return children.length > 0 ? [{ ...item, children }] : [];
  });
}
