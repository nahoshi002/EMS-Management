import { useQuery } from '@tanstack/react-query';
import { useCallback, useMemo, useRef, useState } from 'react';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { usePersonNames } from './personNames';
import { employeeLabel, useEmployeeLabelsVersion } from './employeeLabels';
import { tx } from '@/i18n';
import { fold, UUID_RE } from './text';

/**
 * Danh mục tham chiếu (đơn vị, nhân viên, tài khoản…) giữ 10 phút (tối ưu 2026-11-29; trước đây 30–60 giây → mỗi lần chuyển trang tải lại tới 200 dòng
 * mỗi danh mục). Thêm/sửa/ngừng qua giao diện vẫn làm mới ngay vì mutation invalidate theo nhánh khóa của thực thể.
 */
const LOOKUP_STALE = 10 * 60_000;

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
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data?.items);
}

export function useDepartmentOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['department', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Department', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.department.read),
    staleTime: LOOKUP_STALE,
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
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data?.items);
}

export function useEmployeeOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['employee', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Employee', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.employee.read),
    staleTime: LOOKUP_STALE,
  });
  const options = useOptions(q.data?.items);
  // Danh mục chỉ có 200 người đầu (PageRequest.MaxPageSize): người ngoài danh mục tra theo lô (tối ưu 2026-12-06), vẽ lại khi có kết quả.
  const labelsVersion = useEmployeeLabelsVersion();
  const enabled = can(P.employee.read);
  return useMemo(() => ({
    ...options,
    loaded: q.isSuccess,
    name: (id: string | null | undefined) => {
      if (!id) return '';
      const listed = options.byId(id);
      if (listed || !enabled || !q.isSuccess || !UUID_RE.test(id)) return listed ?? id.slice(0, 8);
      return employeeLabel(id) ?? id.slice(0, 8);
    },
  }), [options, q.isSuccess, enabled, labelsVersion]); // eslint-disable-line react-hooks/exhaustive-deps
}

export function useRoleOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['role', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Role', { params: { query: { Page_Size: MAX, Sort_By: 'code', Status: 'Active' } } })),
    enabled: can(P.role.read),
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data?.items);
}

export function useUserOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['user', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/User', { params: { query: { Page_Size: MAX, Sort_By: 'loginName' } } })),
    enabled: can(P.user.read),
    staleTime: LOOKUP_STALE,
  });
  const base = useOptions(q.data?.items, (u) => ({ id: u.id, code: u.loginName, name: u.type }));
  // Tên hiển thị lấy từ /Person_Name (không cần IAM.User.Read) – lỗi UI 2026-11-22; danh sách chọn vẫn theo IAM.User.Read.
  const person = usePersonNames();
  return useMemo(() => ({ options: base.options, name: (id: string | null | undefined) => (id ? (person(id) ?? base.name(id)) : '') }), [base, person]);
}

export function useEquipmentTypeOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['equipmentType', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment_Type', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.equipmentType.read),
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data?.items);
}

export function useEquipmentOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['equipment', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.equipment.read),
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data?.items);
}

export function useCredentialTypeOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['credentialType', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Credential_Type')),
    enabled: can(P.credential.read) || can(P.credentialType.manage) || can(P.course.read),
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data);
}

export function useCourseOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['course', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Training_Course')),
    enabled: can(P.course.read),
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data);
}

export function useWorkShiftOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['workShift', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Work_Shift', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.workShift.read),
    staleTime: LOOKUP_STALE,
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
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data, (p) => ({ id: p.id, code: p.code, name: `v${p.versionNumber}` }));
}

export function usePartnerOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['partner', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Partner', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.partner.read),
    staleTime: LOOKUP_STALE,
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
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data, (s) => ({ id: s.supplier.id, code: s.partnerCode, name: s.partnerName }));
}

export function useItemOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['item', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Item', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.item.read),
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data?.items);
}

export function useWarehouseOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['warehouse', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Warehouse', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.warehouse.read),
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data?.items);
}

export function useProjectOptions() {
  const { can } = useAuth();
  const q = useQuery({
    queryKey: ['project', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Project', { params: { query: { Page_Size: MAX, Sort_By: 'code' } } })),
    enabled: can(P.project.read),
    staleTime: LOOKUP_STALE,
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
    staleTime: LOOKUP_STALE,
  });
  return useOptions(q.data?.items, (c) => ({ id: c.customer.id, code: c.partnerCode, name: c.partnerName }));
}

type LookupRow = { id: string; code: string; name: string };

/** Danh sách chọn + tra tên theo mã; chỉ tính lại khi dữ liệu gốc đổi (<paramref name="map"/> là hàm ánh xạ, không cần ổn định). */
function useOptions<T = LookupRow>(rows: readonly T[] | undefined, map?: (row: T) => LookupRow) {
  const mapRef = useRef(map);
  mapRef.current = map;
  return useMemo(() => {
    const items = (rows ?? []).map((r) => (mapRef.current ? mapRef.current(r) : (r as unknown as LookupRow)));
    const options: Option[] = items.map((x) => ({ value: x.id, label: label(x) }));
    const byId = new Map(options.map((o) => [o.value, o.label]));
    return {
      options,
      name: (id: string | null | undefined) => (id ? (byId.get(id) ?? id.slice(0, 8)) : ''),
      /** Nhãn khi có trong danh mục, không có → undefined (để tra thêm). */
      byId: (id: string) => byId.get(id),
    };
  }, [rows]);
}

/** Lọc Select theo nhãn (không phân biệt hoa thường, bỏ dấu). */
export function filterOption(input: string, option?: { label?: unknown }): boolean {
  // fold bỏ dấu cả "đ" (sửa lỗi 2026-11-29: gõ "dong" trước đây không ra "Đông").
  return fold(String(option?.label ?? '')).includes(fold(input));
}

/**
 * Tên văn bản theo mã (rà soát hiển thị 2026-12-10): màn so sánh khi trùng sửa hiện "số hiệu – tên" thay cho 8 ký tự GUID. Tải từng văn bản khi cần
 * (không quyền xem → "Văn bản không xem được"); trả "…" trong lúc tải rồi vẽ lại.
 */
export function useDocumentTitles(): (id: unknown) => string {
  const cache = useRef(new Map<string, string>());
  const [, setVersion] = useState(0);
  return useCallback((value: unknown) => {
    if (!value) return '—';
    const id = String(value);
    const hit = cache.current.get(id);
    if (hit) return hit;
    cache.current.set(id, '…');
    unwrap(api.GET('/api/v1/Document/{id}', { params: { path: { id } } }))
      .then((d) => cache.current.set(id, `${d.code} – ${d.name}`))
      .catch(() => cache.current.set(id, tx.shared.documentUnavailable))
      .finally(() => setVersion((v) => v + 1));
    return '…';
  }, []);
}
