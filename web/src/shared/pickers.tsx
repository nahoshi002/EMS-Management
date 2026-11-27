import { useQuery } from '@tanstack/react-query';
import { Input, Select, Space } from 'antd';
import { useEffect, useState } from 'react';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { filterOption, useUserOptions } from './lookups';
import { rememberPersonNames, usePersonNames } from './personNames';

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
export const uuidRule = { pattern: UUID, message: 'UUID' };

interface ValueProps {
  value?: string | null;
  onChange?: (value: string | null) => void;
  disabled?: boolean;
}

/** Ô nhập ID khi người dùng không có quyền tra cứu danh mục (API vẫn kiểm tra tồn tại và quyền). */
function UuidInput({ value, onChange, disabled }: ValueProps) {
  return (
    <Input
      value={value ?? ''}
      disabled={disabled}
      placeholder={vi.shared.uuidHint}
      onChange={(e) => onChange?.(e.target.value.trim() || null)}
    />
  );
}

function useDebounced<T>(value: T, ms = 300): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const id = setTimeout(() => setDebounced(value), ms);
    return () => clearTimeout(id);
  }, [value, ms]);
  return debounced;
}

const employeeLabel = (e: { code: string; name: string }) => `${e.code} · ${e.name}`;

/**
 * Tìm nhân viên phía máy chủ (theo mã/tên, 20 kết quả) – không giới hạn 200 người đầu như danh mục tải sẵn. Nhãn của giá trị đang chọn lấy riêng nếu chưa có trong
 * kết quả tìm.
 */
function useEmployeeSearch(selected: string[]) {
  const { can } = useAuth();
  const [search, setSearch] = useState('');
  const term = useDebounced(search.trim());
  const enabled = can(P.employee.read);
  const results = useQuery({
    queryKey: ['employee', 'search', term],
    queryFn: () => unwrap(api.GET('/api/v1/Employee', { params: { query: { Page_Size: 20, Sort_By: 'code', ...(term ? { Search: term } : {}) } } })),
    enabled,
    staleTime: 30_000,
  });
  const [known, setKnown] = useState<Record<string, string>>({});
  const missing = selected.filter((id) => UUID.test(id) && !known[id] && !results.data?.items.some((e) => e.id === id));
  useQuery({
    queryKey: ['employee', 'labels', missing],
    queryFn: async () => {
      const found = await Promise.all(missing.map((id) => unwrap(api.GET('/api/v1/Employee/{id}', { params: { path: { id } } })).catch(() => null)));
      setKnown((prev) => ({ ...prev, ...Object.fromEntries(found.filter((e) => e).map((e) => [e!.id, employeeLabel(e!)])) }));
      return found.length;
    },
    enabled: enabled && missing.length > 0,
  });
  const options = [
    ...(results.data?.items ?? []).map((e) => ({ value: e.id, label: employeeLabel(e) })),
    ...selected.filter((id) => known[id] && !results.data?.items.some((e) => e.id === id)).map((id) => ({ value: id, label: known[id] })),
  ];
  const remember = (ids: string[]) =>
    setKnown((prev) => ({ ...prev, ...Object.fromEntries(options.filter((o) => ids.includes(o.value)).map((o) => [o.value, o.label])) }));
  return { enabled, options, loading: results.isFetching, setSearch, remember };
}

/** Chọn nhân viên – tìm phía máy chủ (cần HR.Employee.Read; không có thì nhập ID). */
export function EmployeeSelect(props: ValueProps & { allowClear?: boolean; placeholder?: string; style?: React.CSSProperties }) {
  const s = useEmployeeSearch(props.value ? [props.value] : []);
  if (!s.enabled) return <UuidInput {...props} />;
  return (
    <Select
      showSearch
      allowClear={props.allowClear ?? true}
      filterOption={false}
      onSearch={s.setSearch}
      loading={s.loading}
      options={s.options}
      placeholder={props.placeholder ?? vi.shared.searchEmployee}
      style={{ width: '100%', ...props.style }} /* không tràn khỏi ô bao (thanh lọc đặt độ rộng ở thẻ div ngoài) */
      value={props.value ?? undefined}
      disabled={props.disabled}
      onChange={(v: string | undefined) => { if (v) s.remember([v]); props.onChange?.(v ?? null); s.setSearch(''); }}
    />
  );
}

/** Chọn nhiều nhân viên – tìm phía máy chủ. */
export function EmployeeMultiSelect({ value, onChange, disabled }: { value?: string[]; onChange?: (value: string[]) => void; disabled?: boolean }) {
  const s = useEmployeeSearch(value ?? []);
  if (!s.enabled) return <Select mode="tags" style={{ width: '100%' }} value={value} onChange={onChange} disabled={disabled} placeholder={vi.shared.uuidHint} />;
  return (
    <Select
      style={{ width: '100%' }}
      mode="multiple"
      showSearch
      filterOption={false}
      onSearch={s.setSearch}
      loading={s.loading}
      options={s.options}
      placeholder={vi.shared.searchEmployee}
      value={value}
      disabled={disabled}
      onChange={(v: string[]) => { s.remember(v); onChange?.(v); }}
    />
  );
}

/** Chọn đơn vị (cần ORG.Department.Read để tra cứu; không có thì nhập ID). */
export function DepartmentSelect(props: ValueProps & { allowClear?: boolean; placeholder?: string }) {
  const { can } = useAuth();
  // Chỉ đơn vị đang hoạt động (đơn vị nháp chưa duyệt không dùng làm tham chiếu).
  const q = useQuery({
    queryKey: ['department', 'options', 'active'],
    queryFn: () => unwrap(api.GET('/api/v1/Department', { params: { query: { Page_Size: 200, Sort_By: 'code', Status: 'Active' } } })),
    enabled: can(P.department.read),
    staleTime: 60_000,
  });
  const options = (q.data?.items ?? []).map((d) => ({ value: d.id, label: `${d.code} · ${d.name}` }));
  if (!can(P.department.read)) return <UuidInput {...props} />;
  return (
    <Select
      showSearch
      allowClear={props.allowClear ?? true}
      filterOption={filterOption}
      placeholder={props.placeholder ?? vi.shared.pickDepartment}
      style={{ width: '100%' }}
      options={options}
      value={props.value ?? undefined}
      disabled={props.disabled}
      onChange={(v) => props.onChange?.(v ?? null)}
    />
  );
}

/**
 * Chọn tài khoản. Có IAM.User.Read: danh mục tài khoản. Không có: tìm người phía máy chủ theo mã/họ tên nhân viên hoặc tên đăng nhập
 * (GET /Person_Name/Search – chỉ tài khoản nội bộ đang hoạt động; ui-gaps 2026-11-22, trước đây phải nhập ID).
 */
export function UserSelect(props: ValueProps) {
  const { can } = useAuth();
  const users = useUserOptions();
  if (!can(P.user.read)) return <PersonSearchSelect {...props} />;
  return (
    <Select
      style={{ width: '100%' }}
      showSearch
      allowClear
      filterOption={filterOption}
      options={users.options}
      value={props.value ?? undefined}
      disabled={props.disabled}
      onChange={(v) => props.onChange?.(v ?? null)}
    />
  );
}

const SEARCH_MIN = 2; // = SearchPersonNamesQuery.MinLength

function PersonSearchSelect({ value, onChange, disabled }: ValueProps) {
  const [search, setSearch] = useState('');
  const term = useDebounced(search.trim());
  const name = usePersonNames();
  const results = useQuery({
    queryKey: ['personName', 'search', term],
    queryFn: async () => {
      const rows = await unwrap(api.GET('/api/v1/Person_Name/Search', { params: { query: { Search: term } } }));
      rememberPersonNames(rows);
      return rows;
    },
    enabled: term.length >= SEARCH_MIN,
    staleTime: 30_000,
  });
  const options = (results.data ?? []).map((p) => ({ value: p.userId, label: p.name }));
  if (value && !options.some((o) => o.value === value)) options.unshift({ value, label: name(value) ?? value.slice(0, 8) });
  return (
    <Select
      style={{ width: '100%' }}
      showSearch
      allowClear
      filterOption={false}
      onSearch={setSearch}
      loading={results.isFetching}
      placeholder={vi.shared.searchPerson}
      notFoundContent={term.length < SEARCH_MIN ? vi.shared.searchPersonHint : undefined}
      options={options}
      value={value ?? undefined}
      disabled={disabled}
      onChange={(v: string | undefined) => { onChange?.(v ?? null); setSearch(''); }}
    />
  );
}

function useDocumentSearch(search: string, enabled: boolean) {
  return useQuery({
    queryKey: ['document', 'search', search],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Document', { params: { query: { Page_Size: 20, ...(search ? { Search: search } : {}) } } })),
    enabled,
    staleTime: 30_000,
  });
}

/** Chọn văn bản DOC (tìm theo mã/tên). Không có DOC.Document.Read thì nhập ID. */
export function DocumentSelect(props: ValueProps) {
  const { can } = useAuth();
  const [search, setSearch] = useState('');
  const q = useDocumentSearch(search, can(P.document.read));
  if (!can(P.document.read)) return <UuidInput {...props} />;
  const options = (q.data?.items ?? []).map((d) => ({ value: d.id, label: `${d.code} · ${d.name} (${vi.status[d.status] ?? d.status})` }));
  if (props.value && !options.some((o) => o.value === props.value)) options.unshift({ value: props.value, label: props.value });
  return (
    <Select
      style={{ width: '100%' }}
      showSearch
      allowClear
      filterOption={false}
      placeholder={vi.shared.pickDocument}
      onSearch={setSearch}
      loading={q.isFetching}
      options={options}
      value={props.value ?? undefined}
      disabled={props.disabled}
      onChange={(v) => props.onChange?.(v ?? null)}
    />
  );
}

/** Chọn phiên bản tệp của một văn bản (bằng chứng EQC, đính kèm email). */
export function DocumentVersionSelect(props: ValueProps) {
  const { can } = useAuth();
  const [documentId, setDocumentId] = useState<string | null>(null);
  const versions = useQuery({
    queryKey: ['document', 'versions', documentId],
    queryFn: () => unwrap(api.GET('/api/v1/Document/{id}/Versions', { params: { path: { id: documentId! } } })),
    enabled: documentId !== null && can(P.document.read),
  });
  if (!can(P.document.read)) return <UuidInput {...props} />;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <DocumentSelect
        value={documentId}
        onChange={(v) => {
          setDocumentId(v);
          props.onChange?.(null);
        }}
      />
      <Select
        style={{ width: '100%' }}
        placeholder={vi.shared.documentVersion}
        disabled={!documentId || props.disabled}
        loading={versions.isFetching}
        value={props.value ?? undefined}
        onChange={(v) => props.onChange?.(v ?? null)}
        options={(versions.data ?? []).map((v) => ({ value: v.id, label: `v${v.versionNumber} · ${v.fileName}` }))}
      />
    </Space>
  );
}
