import { UploadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Button, Input, Select, Space, Tooltip } from 'antd';
import { lazy, Suspense, useEffect, useState } from 'react';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { filterOption, useDocumentTitles, useUserOptions } from './lookups';
import { rememberPersonNames, usePersonNames } from './personNames';
import { tx } from '@/i18n';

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
      placeholder={tx.shared.uuidHint}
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
      placeholder={props.placeholder ?? tx.shared.searchEmployee}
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
  if (!s.enabled) return <Select mode="tags" style={{ width: '100%' }} value={value} onChange={onChange} disabled={disabled} placeholder={tx.shared.uuidHint} />;
  return (
    <Select
      style={{ width: '100%' }}
      mode="multiple"
      showSearch
      filterOption={false}
      onSearch={s.setSearch}
      loading={s.loading}
      options={s.options}
      placeholder={tx.shared.searchEmployee}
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
      placeholder={props.placeholder ?? tx.shared.pickDepartment}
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
      placeholder={tx.shared.searchPerson}
      notFoundContent={term.length < SEARCH_MIN ? tx.shared.searchPersonHint : undefined}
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

// Nạp lười: hộp thoại tạo văn bản thuộc phân hệ DOC, chỉ tải khi người dùng bấm "Tải tệp mới".
const CreateDocumentModal = lazy(() => import('@/features/doc/CreateDocumentModal').then((m) => ({ default: m.CreateDocumentModal })));
const AttachmentUploadModal = lazy(() => import('@/features/doc/AttachmentUploadModal').then((m) => ({ default: m.AttachmentUploadModal })));

/** Hồ sơ đang đính kèm (TN-12): điền mẫu tên và lấy đơn vị quản lý theo nhân viên. */
export interface DocumentSubject {
  employeeId?: string | null;
  employeeCode?: string | null;
  employeeName?: string | null;
  recordCode?: string | null;
}

/**
 * Chọn văn bản DOC (tìm theo mã/tên) hoặc tải tệp mới ngay tại chỗ (tạo văn bản kèm tệp một bước, cần DOC.Document.Create – máy chủ kiểm tra lại).
 * Không có DOC.Document.Read thì nhập ID. <paramref name="allowUpload"/> = false để chỉ cho chọn văn bản có sẵn.
 */
/**
 * Chọn văn bản có sẵn hoặc tải tệp mới. <c>context</c> = mã nơi đính kèm (vd CER.Credential, TN-12): có cấu hình thì hộp tải chỉ cần tệp + tên,
 * loại/hướng lấy theo cấu hình và hệ thống tự trình duyệt/phát hành; chưa cấu hình → hộp thêm văn bản đầy đủ.
 */
export function DocumentSelect(props: ValueProps & { allowUpload?: boolean; context?: string; subject?: DocumentSubject }) {
  const { can } = useAuth();
  const [search, setSearch] = useState('');
  const [uploading, setUploading] = useState(false);
  const [created, setCreated] = useState<{ value: string; label: string } | null>(null);
  const title = useDocumentTitles();
  const q = useDocumentSearch(search, can(P.document.read));
  const canUpload = (props.allowUpload ?? true) && can(P.document.create) && !props.disabled;
  if (!can(P.document.read)) return <UuidInput {...props} />;
  const options = (q.data?.items ?? []).map((d) => ({ value: d.id, label: `${d.code} · ${d.name} (${tx.status[d.status] ?? d.status})` }));
  if (props.value && !options.some((o) => o.value === props.value)) {
    options.unshift({ value: props.value, label: created?.value === props.value ? created.label : title(props.value) });
  }
  const select = (
    <Select
      style={{ width: '100%' }}
      showSearch
      allowClear
      filterOption={false}
      placeholder={canUpload ? tx.shared.pickOrUploadDocument : tx.shared.pickDocument}
      onSearch={setSearch}
      loading={q.isFetching}
      options={options}
      value={props.value ?? undefined}
      disabled={props.disabled}
      onChange={(v) => props.onChange?.(v ?? null)}
    />
  );
  if (!canUpload) return select;
  const onCreated = (id: string, label: string) => {
    setCreated({ value: id, label });
    setUploading(false);
    props.onChange?.(id);
  };
  return (
    <>
      <Space.Compact style={{ width: '100%' }}>
        {select}
        <Tooltip title={tx.shared.uploadDocumentHint}>
          <Button icon={<UploadOutlined />} onClick={() => setUploading(true)} data-testid="document-upload">{tx.shared.uploadDocument}</Button>
        </Tooltip>
      </Space.Compact>
      {uploading && (
        <Suspense fallback={null}>
          {props.context ? (
            <AttachmentUploadModal context={props.context} subject={props.subject} onClose={() => setUploading(false)} onCreated={onCreated} />
          ) : (
            <CreateDocumentModal open title={tx.shared.uploadDocumentTitle} defaultDirection="Internal" onClose={() => setUploading(false)} onCreated={onCreated} />
          )}
        </Suspense>
      )}
    </>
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
        placeholder={tx.shared.documentVersion}
        disabled={!documentId || props.disabled}
        loading={versions.isFetching}
        value={props.value ?? undefined}
        onChange={(v) => props.onChange?.(v ?? null)}
        options={(versions.data ?? []).map((v) => ({ value: v.id, label: `v${v.versionNumber} · ${v.fileName}` }))}
      />
    </Space>
  );
}
