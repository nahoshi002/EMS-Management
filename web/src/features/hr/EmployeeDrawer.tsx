import { Drawer, Tabs } from 'antd';
import type { Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { CredentialsPanel } from '@/features/cer/CredentialsPanel';
import { AssignmentsPanel } from './AssignmentsPanel';
import { ContractsPanel, DecisionsPanel, OffboardingPanel } from './PersonnelPanels';
import { PhotoEditor } from '@/shared/EmployeePhoto';

type Employee = Schemas['EmployeeDto'];
export type EmployeeTab = 'assignments' | 'contracts' | 'decisions' | 'credentials' | 'offboarding';

/** Hồ sơ nhân viên: phân công, hợp đồng, quyết định, bằng cấp, bàn giao nghỉ việc (HR GĐ 3). Tab hiện theo quyền đọc. */
export function EmployeeDrawer({ employee, tab, onClose }: { employee: Employee | null; tab?: EmployeeTab; onClose: () => void }) {
  const { can } = useAuth();
  if (!employee) return <Drawer open={false} />;
  const items = [
    { key: 'assignments', label: vi.employee.assignments, children: <AssignmentsPanel employee={employee} /> },
    ...(can(P.contract.read) ? [{ key: 'contracts', label: vi.hr.contracts, children: <ContractsPanel employeeId={employee.id} /> }] : []),
    ...(can(P.decision.read) ? [{ key: 'decisions', label: vi.hr.decisions, children: <DecisionsPanel employeeId={employee.id} /> }] : []),
    ...(can(P.credential.read) ? [{ key: 'credentials', label: vi.hr.credentials, children: <CredentialsPanel employeeId={employee.id} /> }] : []),
    ...(can(P.offboarding.read) ? [{ key: 'offboarding', label: vi.hr.offboarding, children: <OffboardingPanel employeeId={employee.id} /> }] : []),
  ];
  return (
    <Drawer open onClose={onClose} width={1040} destroyOnHidden title={`${vi.hr.detail} · ${employee.code} ${employee.name}`}>
      {/* Ảnh đại diện (chốt 2026-11-14): Nhân sự có quyền sửa hồ sơ thay/gỡ ảnh không phù hợp (gỡ cần lý do). */}
      <div style={{ marginBottom: 16 }}>
        <PhotoEditor photoPath={`/api/v1/Employee/${employee.id}/Photo`} uploadPath={`/api/v1/Employee/${employee.id}/Photo`}
          removePath={`/api/v1/Employee/${employee.id}/Photo/Remove`} removeNeedsReason canEdit={can(P.employee.update)} />
      </div>
      <Tabs defaultActiveKey={tab ?? 'assignments'} items={items} destroyOnHidden />
    </Drawer>
  );
}
