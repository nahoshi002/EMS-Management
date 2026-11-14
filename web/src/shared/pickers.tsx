import { useQuery } from '@tanstack/react-query';
import { Input, Select, Space } from 'antd';
import { useState } from 'react';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { filterOption, useEmployeeOptions, useUserOptions } from './lookups';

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

/** Chọn nhân viên (cần HR.Employee.Read để tra cứu; không có thì nhập ID). */
export function EmployeeSelect(props: ValueProps & { allowClear?: boolean }) {
  const { can } = useAuth();
  const employees = useEmployeeOptions();
  if (!can(P.employee.read)) return <UuidInput {...props} />;
  return (
    <Select
      showSearch
      allowClear={props.allowClear ?? true}
      filterOption={filterOption}
      options={employees.options}
      value={props.value ?? undefined}
      disabled={props.disabled}
      onChange={(v) => props.onChange?.(v ?? null)}
    />
  );
}

/** Chọn đơn vị (cần ORG.Department.Read để tra cứu; không có thì nhập ID). */
export function DepartmentSelect(props: ValueProps & { allowClear?: boolean }) {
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
      options={options}
      value={props.value ?? undefined}
      disabled={props.disabled}
      onChange={(v) => props.onChange?.(v ?? null)}
    />
  );
}

/** Chọn tài khoản (cần IAM.User.Read; không có thì nhập ID). */
export function UserSelect(props: ValueProps) {
  const { can } = useAuth();
  const users = useUserOptions();
  if (!can(P.user.read)) return <UuidInput {...props} />;
  return (
    <Select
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
