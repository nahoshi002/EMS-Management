import { Drawer, Tabs } from 'antd';
import type { Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { CredentialsPanel } from '@/features/cer/CredentialsPanel';
import { AssignmentsPanel } from './AssignmentsPanel';
import { ContractsPanel, DecisionsPanel, OffboardingPanel } from './PersonnelPanels';
import { HiringTasksPanel } from './HiringTasks';
import { PhotoEditor } from '@/shared/EmployeePhotoEditor';
import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '@/api/client';
import { BankAccountTable } from '@/features/self/BankAccount';
import { tx } from '@/i18n';

type Employee = Schemas['EmployeeDto'];
export type EmployeeTab = 'assignments' | 'contracts' | 'decisions' | 'credentials' | 'hiring' | 'offboarding' | 'bank';

/** Tài khoản nhận lương của nhân viên (bước 7): số TK che khi không có HR.Employee.BankAccount (B8). */
function BankAccountsPanel({ employeeId }: { employeeId: string }) {
  const q = useQuery({ queryKey: ['employee', employeeId, 'bank'], queryFn: () => unwrap(api.GET('/api/v1/Employee/{id}/Bank_Account', { params: { path: { id: employeeId } } })) });
  return <BankAccountTable rows={q.data ?? []} loading={q.isLoading} />;
}

/** Hồ sơ nhân viên: phân công, hợp đồng, quyết định, bằng cấp, bàn giao nghỉ việc (HR GĐ 3). Tab hiện theo quyền đọc. */
export function EmployeeDrawer({ employee, tab, onClose }: { employee: Employee | null; tab?: EmployeeTab; onClose: () => void }) {
  const { can } = useAuth();
  if (!employee) return <Drawer open={false} />;
  const items = [
    { key: 'assignments', label: tx.employee.assignments, children: <AssignmentsPanel employee={employee} /> },
    ...(can(P.contract.read) ? [{ key: 'contracts', label: tx.hr.contracts, children: <ContractsPanel employeeId={employee.id} /> }] : []),
    ...(can(P.decision.read) ? [{ key: 'decisions', label: tx.hr.decisions, children: <DecisionsPanel employeeId={employee.id} /> }] : []),
    ...(can(P.credential.read) ? [{ key: 'credentials', label: tx.hr.credentials, children: <CredentialsPanel employeeId={employee.id} /> }] : []),
    // C2: việc tiếp nhận (cấp tài khoản, bàn giao thiết bị, đào tạo hội nhập) – xem theo phạm vi quyền thử việc/tiếp nhận.
    ...(can(P.probation.read) || can(P.probation.manage) ? [{ key: 'hiring', label: tx.hr.hiringTasks, children: <HiringTasksPanel employeeId={employee.id} /> }] : []),
    ...(can(P.offboarding.read) ? [{ key: 'offboarding', label: tx.hr.offboarding, children: <OffboardingPanel employeeId={employee.id} /> }] : []),
    { key: 'bank', label: tx.self.bank.title, children: <BankAccountsPanel employeeId={employee.id} /> },
  ];
  return (
    <Drawer open onClose={onClose} width={1040} destroyOnHidden title={`${tx.hr.detail} · ${employee.code} ${employee.name}`}>
      {/* Ảnh đại diện (chốt 2026-11-14): Nhân sự có quyền sửa hồ sơ thay/gỡ ảnh không phù hợp (gỡ cần lý do). */}
      <div style={{ marginBottom: 16 }}>
        <PhotoEditor photoPath={`/api/v1/Employee/${employee.id}/Photo`} uploadPath={`/api/v1/Employee/${employee.id}/Photo`}
          removePath={`/api/v1/Employee/${employee.id}/Photo/Remove`} removeNeedsReason canEdit={can(P.employee.update)} />
      </div>
      <Tabs defaultActiveKey={tab ?? 'assignments'} items={items} destroyOnHidden />
    </Drawer>
  );
}
