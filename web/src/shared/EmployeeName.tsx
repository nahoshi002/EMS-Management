import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { employeeLabel, useEmployeeLabelsVersion } from './employeeLabels';
import { useEmployeeOptions } from './lookups';
import { UUID_RE } from './text';

/**
 * Tên nhân viên trong bảng/chi tiết: lấy từ danh mục tải sẵn (200 người đầu theo mã); người ngoài danh mục thì tra theo lô (ui-gaps #7,
 * employeeLabels.ts). Thiếu quyền HR.Employee.Read → hiện ID rút gọn như cũ.
 */
export function EmployeeName({ id, fallback = '' }: { id: string | null | undefined; fallback?: string }) {
  const { can } = useAuth();
  const list = useEmployeeOptions();
  useEmployeeLabelsVersion();
  if (!id) return <>{fallback}</>;
  const listed = list.byId(id);
  if (listed) return <>{listed}</>;
  if (list.loaded && UUID_RE.test(id) && can(P.employee.read)) {
    const label = employeeLabel(id);
    if (label) return <>{label}</>;
  }
  return <>{id.slice(0, 8)}</>;
}
