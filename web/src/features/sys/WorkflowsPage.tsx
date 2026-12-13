import { useQuery } from '@tanstack/react-query';
import { Alert, AutoComplete, Button, Card, Descriptions, Drawer, Form, Input, Space, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime, toIsoOffset } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { ApprovalModes } from './ApprovalModes';
import { emptyPlan, jsonToPlan, levelSteps, PlanEditor, planToJson, type PlanValues } from './PlanEditor';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx, locale } from '@/i18n';

type Definition = Schemas['WorkflowDefinitionDto'];
type Version = Schemas['WorkflowVersionDto'];

/** Loại hồ sơ có quy trình duyệt (bỏ các loại chỉ dùng làm liên kết) – cho mục Chế độ duyệt (ADR-0010). */
const NOT_APPROVABLE = new Set(["Employee_Credential", "Training_Commitment", "Time_Clock_Device", "Portal_Case", "Workflow_Definition"]);
const approvalTypes = Object.entries(tx.approval.resourceTypes).filter(([value]) => !NOT_APPROVABLE.has(value)).map(([value, label]) => ({ value, label }));

export const resourceTypeOptions = Object.entries(tx.approval.resourceTypes).map(([value, label]) => ({ value, label: `${value} – ${label}` }));
export const resourceTypeLabel = (t: string) => (tx.approval.resourceTypes as Record<string, string>)[t] ?? t;

/** UI-SYS, FR-SYS-001/002: quy trình duyệt theo loại hồ sơ; phiên bản nháp → kích hoạt từ ngày hiệu lực; ngừng dùng không xóa. */
export function WorkflowsPage() {
  const { can } = useAuth();
  const [filter, setFilter] = useState<string>();
  const [creating, setCreating] = useState<string | boolean>(false);
  const [viewing, setViewing] = useState<Definition | null>(null);
  // Tạo nhanh từ khung cảnh báo → mở luôn phiên bản nháp theo mẫu duyệt 2 cấp để người quản trị kiểm rồi kích hoạt.
  const [startNew, setStartNew] = useState(false);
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
  // FR-SYS-002: loại hồ sơ trình duyệt được nhưng chưa có quy trình đang hiệu lực – trình sẽ lỗi WORKFLOW_NO_ACTIVE_VERSION.
  const coverage = useQuery({
    queryKey: ['workflowDefinition', 'coverage'],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Definition/Coverage')),
  });
  const missing = (coverage.data ?? []).filter((c) => !c.hasActiveVersion && !NOT_APPROVABLE.has(c.resourceType));
  return (
    <Space direction="vertical" size="middle" style={{ width: "100%" }}>
    <Card title={tx.sys.workflows}>
      {missing.length > 0 && (
        <Alert type="warning" showIcon style={{ marginBottom: 12 }} message={tx.sys.coverageMissing.replace('{n}', String(missing.length))}
          description={(
            <Space direction="vertical" size={4} style={{ width: '100%' }}>
              <span>{tx.sys.coverageHint}</span>
              <Space size={[6, 6]} wrap>
                {missing.map((c) => manage
                  ? <Button key={c.resourceType} size="small" onClick={() => setCreating(c.resourceType)}>{resourceTypeLabel(c.resourceType)}</Button>
                  : <Tag key={c.resourceType}>{resourceTypeLabel(c.resourceType)}</Tag>)}
              </Space>
            </Space>
          )} />
      )}
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable<Definition> toolbar="full" onReload={() => void q.refetch()} onCreate={manage ? () => setCreating(true) : undefined}
        exportType="Workflow_Definition" exportParams={{ Resource_Type: filter }}
        filters={(
          <AutoComplete allowClear placeholder={tx.sys.resourceType} style={{ width: 280 }} options={resourceTypeOptions}
            onChange={(v?: string) => setFilter(v?.trim() || undefined)} filterOption={(i, o) => String(o?.value ?? '').toLowerCase().includes(i.toLowerCase())} />
        )}
        rowKey="id" loading={q.isFetching} dataSource={q.data ?? []} columns={[
        { title: tx.common.code, dataIndex: 'code', width: 160 },
        { title: tx.common.name, dataIndex: 'name' },
        { title: tx.sys.resourceType, dataIndex: 'resourceType', render: (t: string) => <>{t} <span style={{ color: 'var(--ems-text-secondary)' }}>({resourceTypeLabel(t)})</span></> },
        { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
        {
          title: '', width: 210, render: (_, d) => (
            <Space>
              <Button size="small" onClick={() => setViewing(d)}>{tx.sys.versions}</Button>
              {manage && (
                <ConfirmButton title="?" onConfirm={() => toggle.mutate(d)}>{d.status === 'Active' ? tx.common.deactivate : tx.common.activate}</ConfirmButton>
              )}
            </Space>
          ),
        },
      ]} />
      <FormModal<Schemas['CreateWorkflowDefinitionRequest']> open={creating !== false} title={`${tx.common.create} ${tx.sys.workflows.toLowerCase()}`}
        onSubmit={async (v) => {
          const created = await unwrap(api.POST('/api/v1/Workflow_Definition', { body: { ...v, resourceType: v.resourceType.trim() } }));
          if (typeof creating === 'string') { setStartNew(true); setViewing(created); }
          return created;
        }}
        initialValues={typeof creating === 'string' ? { resourceType: creating, code: ('QT-' + creating.replace(/_/g, '-')).toUpperCase().slice(0, 50), name: resourceTypeLabel(creating) } : undefined}
        invalidate={[['workflowDefinition']]} onClose={() => setCreating(false)}>
        <Form.Item name="code" label={tx.common.code} rules={required}><Input /></Form.Item>
        <Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="resourceType" label={tx.sys.resourceType} rules={required}>
          <AutoComplete options={resourceTypeOptions} filterOption={(i, o) => String(o?.value ?? '').toLowerCase().includes(i.toLowerCase())} />
        </Form.Item>
      </FormModal>
      <VersionsDrawer definition={viewing} startNew={startNew} onClose={() => { setViewing(null); setStartNew(false); }} />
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
          <Tag>{s.order}</Tag><b>{s.code}</b>{s.name ? ` – ${s.name}` : ''}: {tx.sys.approverTypes[s.approverType] ?? s.approverType}
          {s.approverType === 'Role' && ` ${s.roleCode}`}
          {s.approverType === 'Users' && ` ${(s.userIds ?? []).map((id) => users.name(id)).join(', ')}`}
          {s.minAmount != null && <Tag color="gold" style={{ marginLeft: 6 }}>≥ {s.minAmount.toLocaleString(locale())}</Tag>}
        </span>
      ))}
      {plan.forbidSelfFinalApproval && <span style={{ color: 'var(--ems-text-secondary)' }}>{tx.sys.forbidSelf}</span>}
    </Space>
  );
}

function VersionsDrawer({ definition, startNew, onClose }: { definition: Definition | null; startNew?: boolean; onClose: () => void }) {
  const { can } = useAuth();
  const [editing, setEditing] = useState<Version | 'new' | null>(null);
  useEffect(() => { if (definition && startNew) setEditing('new'); }, [definition, startNew]);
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
            <Descriptions.Item label={tx.sys.resourceType}>{definition.resourceType} ({resourceTypeLabel(definition.resourceType)})</Descriptions.Item>
            <Descriptions.Item label={tx.common.status}><StatusTag status={definition.status} /></Descriptions.Item>
          </Descriptions>
          <Alert type="info" showIcon message={tx.sys.activateVersionHint} />
          {manage && <Button onClick={() => setEditing('new')}>{tx.sys.newVersion}</Button>}
          {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
          <ClientTable<Version> rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []} columns={[
            { title: 'v', dataIndex: 'versionNumber', width: 50 },
            { title: tx.sys.steps, dataIndex: 'definition', render: (d: string) => <PlanSummary definition={d} /> },
            { title: tx.sys.effectiveFrom, dataIndex: 'effectiveFrom', width: 150, render: formatDateTime },
            { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
            {
              title: '', width: 200, render: (_, v) => manage && (
                <Space wrap>
                  {v.status === 'Draft' && <Button size="small" onClick={() => setEditing(v)}>{tx.common.edit}</Button>}
                  {v.status === 'Draft' && <ConfirmButton title={tx.sys.activateVersionHint} onConfirm={() => act.mutate({ v, action: 'Activate' })}>{tx.common.activate}</ConfirmButton>}
                  {v.status === 'Active' && <ConfirmButton title={`${tx.sys.retire}?`} onConfirm={() => act.mutate({ v, action: 'Retire' })}>{tx.sys.retire}</ConfirmButton>}
                </Space>
              ),
            },
          ]} />
          <FormModal<PlanValues> open={editing !== null} width={900} title={current ? `${tx.common.edit} v${current.versionNumber}` : tx.sys.newVersion}
            initialValues={current ? jsonToPlan(current.definition, current.effectiveFrom) : startNew ? { ...emptyPlan(), steps: levelSteps(2) } : emptyPlan()}
            versioned={current ? {
              rowVersion: current.rowVersion,
              reload: async () => {
                const x = (await unwrap(api.GET('/api/v1/Workflow_Definition/{id}/Versions', { params: { path: { id: definition.id } } }))).find((y) => y.id === current.id);
                if (!x) throw new Error(tx.common.notFound);
                return { values: jsonToPlan(x.definition, x.effectiveFrom), rowVersion: x.rowVersion };
              },
              compare: [
                { name: 'effectiveFrom', label: tx.sys.effectiveFrom, format: (v) => (v ? (v as Dayjs).format('DD/MM/YYYY HH:mm') : '—') },
                { name: 'forbidSelfFinalApproval', label: tx.sys.forbidSelf },
                { name: 'steps', label: tx.sys.steps, format: (v) => (Array.isArray(v) ? (v as { code?: string }[]).map((s) => s.code).join(' → ') : '—') },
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
