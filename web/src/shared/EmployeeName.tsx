import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { useEmployeeOptions } from './lookups';

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/**
 * Tên nhân viên trong bảng/chi tiết: lấy từ danh mục tải sẵn (200 người đầu theo mã); người ngoài danh mục thì tra riêng theo ID
 * (ui-gaps #7 – trước đây hiện 8 ký tự đầu của ID). Thiếu quyền HR.Employee.Read → hiện ID rút gọn như cũ.
 */
export function EmployeeName({ id, fallback = '' }: { id: string | null | undefined; fallback?: string }) {
  const { can } = useAuth();
  const list = useEmployeeOptions();
  const listed = id ? list.options.find((o) => o.value === id)?.label : undefined;
  const single = useQuery({
    queryKey: ['employee', 'label', id],
    queryFn: () => unwrap(api.GET('/api/v1/Employee/{id}', { params: { path: { id: id! } } })),
    enabled: !!id && UUID.test(id) && !listed && list.loaded && can(P.employee.read),
    staleTime: 5 * 60_000,
    retry: false,
  });
  if (!id) return <>{fallback}</>;
  if (listed) return <>{listed}</>;
  if (single.data) return <>{`${single.data.code} · ${single.data.name}`}</>;
  return <>{id.slice(0, 8)}</>;
}
