import { useQuery } from '@tanstack/react-query';
import { useMemo } from 'react';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { usePersonNames } from './personNames';

export interface Option {
  value: string;
  label: string;
}

const MAX = 200; // PageRequest.MaxPageSize

const label = (x: { code: string; name: string }) => `${x.code} · ${x.name}`;

/** Danh mục dùng cho ô chọn; chỉ gọi khi có quyền đọc (tránh 403 vô ích). */
export function useBranchOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['branch', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Branch', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.branch.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

export function useDepartmentOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['department', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Department', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.department.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

export function usePositionOptions(departmentId?: string | null) {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['position', 'options', departmentId ?? null],
    queryFn: () =>
      unwrap(
        api.GET('/api/v1/Position', {
          params: { query: { Page_Size: MAX, Sort_By: 'code', ...(departmentId ? { Department_ID: departmentId } : {}) } },
        }),
      ),
    enabled: can(P.position.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

export function useEmployeeOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['employee', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Employee', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.employee.read),
    staleTime: 60_000,
  });
  const options = useOptions(q.data?.items);
  return useMemo(() => ({ ...options, loaded: q.isSuccess }), [options, q.isSuccess]);
}

export function useRoleOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['role', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Role', { params: { query: { Page_Size: MAX, Sort_By: 'code', Status: 'Active' } } })),
    enabled: can(P.role.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

export function useUserOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['user', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/User', { params: { query: { Page_Size: MAX, Sort_By: 'loginName' } } })),
    enabled: can(P.user.read),
    staleTime: 60_000,
  });
  const base = useOptions(q.data?.items.map((u) => ({ id: u.id, code: u.loginName, name: u.type })));
  // Tên hiển thị lấy từ /Person_Name (không cần IAM.User.Read) – lỗi UI 2026-11-22; danh sách chọn vẫn theo IAM.User.Read.
  const person = usePersonNames();
  return { options: base.options, name: (id: string | null | undefined) => (id ? (person(id) ?? base.name(id)) : '') };
}

export function useEquipmentTypeOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['equipmentType', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment_Type', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.equipmentType.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

export function useEquipmentOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['equipment', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.equipment.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

export function useCredentialTypeOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['credentialType', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Credential_Type')),
    enabled: can(P.credential.read) || can(P.credentialType.manage) || can(P.course.read),
    staleTime: 60_000,
  });
  return useOptions(q.data);
}

export function useCourseOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['course', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Training_Course')),
    enabled: can(P.course.read),
    staleTime: 60_000,
  });
  return useOptions(q.data);
}

export function useWorkShiftOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['workShift', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Work_Shift', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.workShift.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

/** Kỳ công (mọi phiên bản) – nhãn "mã vN". */
export function useAttendancePeriodOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['attendancePeriod', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Attendance_Period')),
    enabled: can(P.attendancePeriod.read),
    staleTime: 30_000,
  });
  return useOptions(q.data?.map((p) => ({ id: p.id, code: p.code, name: `v${p.versionNumber}` })));
}

export function usePartnerOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['partner', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Partner', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.partner.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

/** Nhà cung cấp (Supplier_ID) – nhãn theo đối tác. */
export function useSupplierOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['supplier', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Supplier')),
    enabled: can(P.supplier.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.map((s) => ({ id: s.supplier.id, code: s.partnerCode, name: s.partnerName })));
}

export function useItemOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['item', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Item', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.item.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

export function useWarehouseOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['warehouse', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Warehouse', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.warehouse.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

export function useProjectOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['project', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Project', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.project.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items);
}

/** Khách hàng – nhãn theo mã/tên đối tác do API-CRM-01 trả kèm (không cần quyền đọc đối tác PUR). */
export function useCustomerOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['customer', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Customer', { params: { query: { Page_Size: MAX } } })),
    enabled: can(P.customer.read),
    staleTime: 60_000,
  });
  return useOptions(q.data?.items.map((c) => ({ id: c.customer.id, code: c.partnerCode, name: c.partnerName })));
}

function useOptions(items: { id: string; code: string; name: string }[] | undefined) {
  return useMemo(() => {
    const options: Option[] = (items ?? []).map((x) => ({ value: x.id, label: label(x) }));
    const byId = new Map(options.map((o) => [o.value, o.label]));
    return { options, name: (id: string | null | undefined) => (id ? (byId.get(id) ?? id.slice(0, 8)) : '') };
  }, [items]);
}

/** Lọc Select theo nhãn (không phân biệt hoa thường, bỏ dấu). */
export function filterOption(input: string, option?: { label?: unknown }): boolean {
  const norm = (s: string) => s.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase();
  return norm(String(option?.label ?? '')).includes(norm(input));
}
