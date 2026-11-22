import { useQuery } from '@tanstack/react-query';
import { Form, Input, Select, Space } from 'antd';
import { useEffect, useState } from 'react';
import { api, rawFetch, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime } from './dates';
import { DocumentSelect, EmployeeSelect } from './pickers';

/**
 * Chọn hồ sơ theo loại (tìm theo mã/tên phía máy chủ) thay cho ô nhập UUID (ui-gaps 2026-11-22). Loại chưa có danh sách tra cứu hoặc người dùng
 * thiếu quyền đọc → ô nhập ID như trước (API vẫn kiểm tra tồn tại và quyền).
 */
type Row = Record<string, unknown>;
interface SourceDef {
  path: string;
  perm: string;
  /** Hồ sơ trong dòng danh sách/chi tiết (một số API bọc: {case: …}, {customer: …}). */
  pick?: (row: Row) => Row;
  label: (record: Row, row: Row) => string;
}

const str = (v: unknown) => (v === null || v === undefined ? '' : String(v));
const codeName = (r: Row) => [str(r.code ?? r.number), str(r.name ?? r.title)].filter(Boolean).join(' · ');
const short = (s: string, n = 60) => (s.length > n ? `${s.slice(0, n)}…` : s);

export const RESOURCE_SOURCES: Record<string, SourceDef> = {
  Project: { path: '/api/v1/Project', perm: P.project.read, label: codeName },
  Risk: { path: '/api/v1/Risk', perm: P.risk.read, pick: (r) => (r.risk as Row) ?? r, label: codeName },
  Incident: {
    path: '/api/v1/Incident', perm: P.incident.read, pick: (r) => (r.incident as Row) ?? r,
    label: (r) => `${formatDateTime(str(r.occurredAt))} · ${short(str(r.description))}`,
  },
  Case: {
    path: '/api/v1/Case', perm: P.caseFile.read, pick: (r) => (r.case as Row) ?? r,
    label: (r, row) => [str(r.number), str(row.customerName)].filter(Boolean).join(' · '),
  },
  Equipment: { path: '/api/v1/Equipment', perm: P.equipment.read, pick: (r) => (r.equipment as Row) ?? r, label: codeName },
  Department: { path: '/api/v1/Department', perm: P.department.read, label: codeName },
  Customer: {
    path: '/api/v1/Customer', perm: P.customer.read, pick: (r) => (r.customer as Row) ?? r,
    label: (_, row) => [str(row.partnerCode), str(row.partnerName)].filter(Boolean).join(' · '),
  },
  Purchase_Order: { path: '/api/v1/Purchase_Order', perm: P.purchaseOrder.read, pick: (r) => (r.order as Row) ?? r, label: codeName },
  Corrective_Action: { path: '/api/v1/Corrective_Action', perm: P.correctiveAction.read, pick: (r) => (r.action as Row) ?? r, label: codeName },
  Budget: { path: '/api/v1/Budget', perm: P.budget.read, pick: (r) => (r.budget as Row) ?? r, label: codeName },
  Workflow_Definition: { path: '/api/v1/Workflow_Definition', perm: P.workflowDefinition.read, label: codeName },
};

/** Hồ sơ trong một phần tử: theo pick, hoặc đối tượng con đầu tiên có id. */
function recordOf(def: SourceDef, row: Row): Row {
  const picked = def.pick?.(row);
  if (picked && picked.id) return picked;
  if (row.id) return row;
  return (Object.values(row).find((v) => v && typeof v === 'object' && 'id' in (v as Row)) as Row) ?? row;
}

function useDebounced<T>(value: T, ms = 300): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const id = setTimeout(() => setDebounced(value), ms);
    return () => clearTimeout(id);
  }, [value, ms]);
  return debounced;
}

async function getJson(path: string): Promise<unknown> {
  return (await rawFetch(path)).json();
}

interface Props {
  type: string | null | undefined;
  value?: string | null;
  onChange?: (value: string | null) => void;
  disabled?: boolean;
  placeholder?: string;
}

export function ResourceSelect({ type, value, onChange, disabled, placeholder }: Props) {
  const { can } = useAuth();
  const def = type ? RESOURCE_SOURCES[type] : undefined;
  const allowed = !!def && can(def.perm);
  const [search, setSearch] = useState('');
  const term = useDebounced(search.trim());
  const list = useQuery({
    queryKey: ['resourceSelect', type, term],
    queryFn: async () => {
      const qs = new URLSearchParams({ Page_Size: '20', ...(term ? { Search: term } : {}) });
      const data = (await getJson(`${def!.path}?${qs}`)) as { items?: Row[] } | Row[];
      return Array.isArray(data) ? data : (data.items ?? []);
    },
    enabled: allowed,
    staleTime: 30_000,
  });
  const listed = (list.data ?? []).map((row) => ({ row, record: recordOf(def!, row) }));
  const known = listed.some((x) => x.record.id === value);
  const single = useQuery({
    queryKey: ['resourceSelect', type, 'one', value],
    queryFn: async () => {
      const row = (await getJson(`${def!.path}/${value}`)) as Row;
      const record = recordOf(def!, row);
      return def!.label(record, row) || value!;
    },
    enabled: allowed && !!value && !known,
    retry: false,
    staleTime: 60_000,
  });

  if (type === 'Employee') return <EmployeeSelect value={value} onChange={onChange} disabled={disabled} allowClear />;
  if (type === 'Document') return <DocumentSelect value={value} onChange={onChange} disabled={disabled} />;
  if (!allowed) {
    return (
      <Input value={value ?? ''} disabled={disabled || !type} placeholder={type ? vi.shared.uuidHint : vi.shared.pickTypeFirst}
        onChange={(e) => onChange?.(e.target.value.trim() || null)} />
    );
  }
  const options = listed.map(({ row, record }) => ({ value: str(record.id), label: def!.label(record, row) || str(record.id) }));
  if (value && !known) options.unshift({ value, label: single.data ?? value });
  return (
    <Select
      showSearch
      allowClear
      filterOption={false}
      placeholder={placeholder ?? vi.shared.searchResource}
      onSearch={setSearch}
      loading={list.isFetching}
      options={options}
      value={value ?? undefined}
      disabled={disabled}
      onChange={(v) => onChange?.(v ?? null)}
      notFoundContent={list.isFetching ? vi.common.loading : vi.common.empty}
    />
  );
}

/** Công việc của dự án (chọn dự án rồi chọn việc) – liên kết hành động khắc phục với việc dự án. */
export function ProjectTaskSelect({ value, onChange, disabled }: { value?: string | null; onChange?: (v: string | null) => void; disabled?: boolean }) {
  const { can } = useAuth();
  const [projectId, setProjectId] = useState<string | null>(null);
  const tasks = useQuery({
    queryKey: ['project', 'tasks', projectId],
    queryFn: () => unwrap(api.GET('/api/v1/Project/{id}/Project_Task', { params: { path: { id: projectId! } } })),
    enabled: !!projectId && can(P.project.read),
  });
  // Mở form đã có công việc: tra công việc để hiện tên và chọn sẵn dự án (thay vì hiện mã thô – lỗi UI 2026-11-22).
  const currentTask = useQuery({
    queryKey: ['projectTask', 'detail', value],
    queryFn: () => unwrap(api.GET('/api/v1/Project_Task/{id}', { params: { path: { id: value! } } })),
    enabled: !!value && !projectId && can(P.project.read),
    staleTime: 60_000,
  });
  const currentProject = currentTask.data?.task.projectId;
  useEffect(() => {
    if (currentProject && !projectId) setProjectId(currentProject);
  }, [currentProject, projectId]);
  if (!can(P.project.read)) return <ResourceSelect type={null} value={value} onChange={onChange} disabled={disabled} />;
  return (
    <Space.Compact style={{ width: '100%' }}>
      <div style={{ width: '50%' }}>
        <ResourceSelect type="Project" value={projectId} disabled={disabled} placeholder={vi.shared.pickProject}
          onChange={(v) => { setProjectId(v); onChange?.(null); }} />
      </div>
      <Select
        style={{ width: '50%' }}
        allowClear
        showSearch
        optionFilterProp="label"
        disabled={disabled || (!projectId && !value)}
        placeholder={vi.shared.pickTask}
        value={value ?? undefined}
        options={[
          ...(tasks.data ?? []).map((t) => ({ value: t.id, label: t.name })),
          ...(value && !(tasks.data ?? []).some((t) => t.id === value) ? [{ value, label: currentTask.data?.task.name ?? value.slice(0, 8) }] : []),
        ]}
        onChange={(v) => onChange?.(v ?? null)}
      />
    </Space.Compact>
  );
}

/** Như ResourceSelect nhưng loại hồ sơ lấy từ ô <paramref name="typeField"/> của cùng form (liên kết hồ sơ đa loại). */
export function ResourceByTypeSelect({ typeField, value, onChange, disabled }: { typeField: string } & Omit<Props, 'type'>) {
  const form = Form.useFormInstance();
  const type = Form.useWatch(typeField, form) as string | undefined;
  const [lastType, setLastType] = useState(type);
  useEffect(() => {
    if (type !== lastType) {
      setLastType(type);
      if (lastType !== undefined) onChange?.(null); // đổi loại → bỏ hồ sơ đã chọn
    }
  }, [type, lastType, onChange]);
  return <ResourceSelect type={type?.trim()} value={value} onChange={onChange} disabled={disabled} />;
}
