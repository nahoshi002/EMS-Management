import { PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, AutoComplete, Button, Card, Descriptions, Drawer, Form, Input, Space, Table, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime, toIsoOffset } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ConfirmButton, ExportButton } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { ApprovalModes } from './ApprovalModes';
import { emptyPlan, jsonToPlan, PlanEditor, planToJson, type PlanValues } from './PlanEditor';

type Definition = Schemas['WorkflowDefinitionDto'];
type Version = Schemas['WorkflowVersionDto'];
const required = [{ required: true, message: vi.common.required }];

/** Loại hồ sơ có quy trình duyệt (bỏ các loại chỉ dùng làm liên kết) – cho mục Chế độ duyệt (ADR-0010). */
const NOT_APPROVABLE = new Set(["Employee_Credential", "Training_Commitment", "Time_Clock_Device", "Portal_Case", "Workflow_Definition"]);
const approvalTypes = Object.entries(vi.approval.resourceTypes).filter(([value]) => !NOT_APPROVABLE.has(value)).map(([value, label]) => ({ value, label }));

export const resourceTypeOptions = Object.entries(vi.approval.resourceTypes).map(([value, label]) => ({ value, label: `${value} – ${label}` }));
export const resourceTypeLabel = (t: string) => (vi.approval.resourceTypes as Record<string, string>)[t] ?? t;

/** UI-SYS, FR-SYS-001/002: quy trình duyệt theo loại hồ sơ; phiên bản nháp → kích hoạt từ ngày hiệu lực; ngừng dùng không xóa. */
export function WorkflowsPage() {
  const { can } = useAuth();
  const [filter, setFilter] = useState<string>();
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<Definition | null>(null);
  const q = useQuery({
    queryKey: ['workflowDefinition', 'list', filter],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Definition', { params: { query: filter ? { Resource_Type: filter } : {} } })),
  });
  const toggle = useApiMutation(
    (d: Definition) => d.status === 'Active'
      ? unwrap(api.POST('/api/v1/Workflow_Definition/{id}/Deactivate', { params: { path: { id: d.id } }, headers: ifMatch(d.rowVersion) }))
      : unwrap(api.POST('/api/v1/Workflow_Definition/{id}/Activate', { params: { path: { id: d.id } }, headers: ifMatch(d.rowVersion) })),
    { invalidate: [['workflowDefinition']] },
  );
  const manage = can(P.workflowDefinition.manage);
  return (
    <Space direction="vertical" size="middle" style={{ width: "100%" }}>
    <Card title={vi.sys.workflows} extra={manage && <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>{vi.common.create}</Button>}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <AutoComplete allowClear placeholder={vi.sys.resourceType} style={{ width: 280 }} options={resourceTypeOptions}
            onChange={(v?: string) => setFilter(v?.trim() || undefined)} filterOption={(i, o) => String(o?.value ?? '').toLowerCase().includes(i.toLowerCase())} />
        </div>
        <div className="ems-toolbar-actions">
          <ExportButton type="Workflow_Definition" params={{ Resource_Type: filter }} />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table<Definition> rowKey="id" loading={q.isFetching} dataSource={q.data ?? []} pagination={false} columns={[
        { title: vi.common.code, dataIndex: 'code', width: 160 },
        { title: vi.common.name, dataIndex: 'name' },
        { title: vi.sys.resourceType, dataIndex: 'resourceType', render: (t: string) => <>{t} <span style={{ color: '#888' }}>({resourceTypeLabel(t)})</span></> },
        { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
        {
          title: '', width: 210, render: (_, d) => (
            <Space>
              <Button size="small" onClick={() => setViewing(d)}>{vi.sys.versions}</Button>
              {manage && (
                <ConfirmButton title="?" onConfirm={() => toggle.mutate(d)}>{d.status === 'Active' ? vi.common.deactivate : vi.common.activate}</ConfirmButton>
              )}
            </Space>
          ),
        },
      ]} />
      <FormModal<Schemas['CreateWorkflowDefinitionRequest']> open={creating} title={`${vi.common.create} ${vi.sys.workflows.toLowerCase()}`}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Workflow_Definition', { body: { ...v, resourceType: v.resourceType.trim() } }))}
        invalidate={[['workflowDefinition']]} onClose={() => setCreating(false)}>
        <Form.Item name="code" label={vi.common.code} rules={required}><Input /></Form.Item>
        <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="resourceType" label={vi.sys.resourceType} rules={required}>
          <AutoComplete options={resourceTypeOptions} filterOption={(i, o) => String(o?.value ?? '').toLowerCase().includes(i.toLowerCase())} />
        </Form.Item>
      </FormModal>
      <VersionsDrawer definition={viewing} onClose={() => setViewing(null)} />
    </Card>
    <ApprovalModes resourceTypes={approvalTypes} />
    </Space>
  );
}

function PlanSummary({ definition }: { definition: string }) {
  const users = useUserOptions();
  const plan = jsonToPlan(definition, new Date().toISOString());
  return (
    <Space direction="vertical" size={2}>
      {plan.steps.map((s) => (
        <span key={s.code}>
          <Tag>{s.order}</Tag><b>{s.code}</b>{s.name ? ` – ${s.name}` : ''}: {vi.sys.approverTypes[s.approverType] ?? s.approverType}
          {s.approverType === 'Role' && ` ${s.roleCode}`}
          {s.approverType === 'Users' && ` ${(s.userIds ?? []).map((id) => users.name(id)).join(', ')}`}
          {s.minAmount != null && <Tag color="gold" style={{ marginLeft: 6 }}>≥ {s.minAmount.toLocaleString('vi-VN')}</Tag>}
        </span>
      ))}
      {plan.forbidSelfFinalApproval && <span style={{ color: '#888' }}>{vi.sys.forbidSelf}</span>}
    </Space>
  );
}

function VersionsDrawer({ definition, onClose }: { definition: Definition | null; onClose: () => void }) {
  const { can } = useAuth();
  const [editing, setEditing] = useState<Version | 'new' | null>(null);
  const q = useQuery({
    queryKey: ['workflowDefinition', 'versions', definition?.id],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Definition/{id}/Versions', { params: { path: { id: definition!.id } } })),
    enabled: definition !== null,
  });
  const act = useApiMutation(
    ({ v, action }: { v: Version; action: 'Activate' | 'Retire' }) => action === 'Activate'
      ? unwrap(api.POST('/api/v1/Workflow_Version/{id}/Activate', { params: { path: { id: v.id } }, headers: ifMatch(v.rowVersion) }))
      : unwrap(api.POST('/api/v1/Workflow_Version/{id}/Retire', { params: { path: { id: v.id } }, headers: ifMatch(v.rowVersion) })),
    { invalidate: [['workflowDefinition']] },
  );
  const manage = can(P.workflowDefinition.manage);
  const current = editing !== 'new' ? editing : null;
  return (
    <Drawer open={definition !== null} onClose={onClose} width={1000} destroyOnHidden title={definition ? `${definition.code} · ${definition.name}` : ''}>
      {definition && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={vi.sys.resourceType}>{definition.resourceType} ({resourceTypeLabel(definition.resourceType)})</Descriptions.Item>
            <Descriptions.Item label={vi.common.status}><StatusTag status={definition.status} /></Descriptions.Item>
          </Descriptions>
          <Alert type="info" showIcon message={vi.sys.activateVersionHint} />
          {manage && <Button onClick={() => setEditing('new')}>{vi.sys.newVersion}</Button>}
          {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
          <Table<Version> rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={false} columns={[
            { title: 'v', dataIndex: 'versionNumber', width: 50 },
            { title: vi.sys.steps, dataIndex: 'definition', render: (d: string) => <PlanSummary definition={d} /> },
            { title: vi.sys.effectiveFrom, dataIndex: 'effectiveFrom', width: 150, render: formatDateTime },
            { title: vi.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
            {
              title: '', width: 200, render: (_, v) => manage && (
                <Space wrap>
                  {v.status === 'Draft' && <Button size="small" onClick={() => setEditing(v)}>{vi.common.edit}</Button>}
                  {v.status === 'Draft' && <ConfirmButton title={vi.sys.activateVersionHint} onConfirm={() => act.mutate({ v, action: 'Activate' })}>{vi.common.activate}</ConfirmButton>}
                  {v.status === 'Active' && <ConfirmButton title={`${vi.sys.retire}?`} onConfirm={() => act.mutate({ v, action: 'Retire' })}>{vi.sys.retire}</ConfirmButton>}
                </Space>
              ),
            },
          ]} />
          <FormModal<PlanValues> open={editing !== null} width={900} title={current ? `${vi.common.edit} v${current.versionNumber}` : vi.sys.newVersion}
            initialValues={current ? jsonToPlan(current.definition, current.effectiveFrom) : emptyPlan()}
            versioned={current ? {
              rowVersion: current.rowVersion,
              reload: async () => {
                const x = (await unwrap(api.GET('/api/v1/Workflow_Definition/{id}/Versions', { params: { path: { id: definition.id } } }))).find((y) => y.id === current.id);
                if (!x) throw new Error(vi.common.notFound);
                return { values: jsonToPlan(x.definition, x.effectiveFrom), rowVersion: x.rowVersion };
              },
              compare: [
                { name: 'effectiveFrom', label: vi.sys.effectiveFrom, format: (v) => (v ? (v as Dayjs).format('DD/MM/YYYY HH:mm') : '—') },
                { name: 'forbidSelfFinalApproval', label: vi.sys.forbidSelf },
                { name: 'steps', label: vi.sys.steps, format: (v) => (Array.isArray(v) ? (v as { code?: string }[]).map((s) => s.code).join(' → ') : '—') },
              ],
            } : undefined}
            onSubmit={(v, rv) => {
              const body = { definition: planToJson(v) as unknown, effectiveFrom: toIsoOffset(v.effectiveFrom) ?? '' };
              return current
                ? unwrap(api.PATCH('/api/v1/Workflow_Version/{id}', { params: { path: { id: current.id } }, body, headers: ifMatch(rv ?? current.rowVersion) }))
                : unwrap(api.POST('/api/v1/Workflow_Definition/{id}/Versions', { params: { path: { id: definition.id } }, body }));
            }}
            invalidate={[['workflowDefinition']]} onClose={() => setEditing(null)}>
            <PlanEditor />
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}
