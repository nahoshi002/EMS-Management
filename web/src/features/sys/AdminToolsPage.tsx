import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Card, DatePicker, Drawer, Form, Input, InputNumber, Modal, Select, Space, Table, Tabs, Tag, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useMemo, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime, toIsoOffset } from '@/shared/dates';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { UserSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';

const t = vi.adminTools;
type TableInfo = Schemas['OverrideTableDto'];
type RecordInfo = Schemas['OverrideRecordDto'];
type FieldInfo = Schemas['OverrideFieldDto'];
type Stuck = Schemas['StuckWorkflowDto'];
type Row = Schemas['OverrideRowDto'];

/** Mức công cụ của người dùng hiện tại (mức trên bao gồm mức dưới). */
function useLevel(): 0 | 1 | 2 | 3 {
  const { can } = useAuth();
  return can(P.adminOverride.edit) ? 3 : can(P.adminOverride.workflow) ? 2 : can(P.adminOverride.read) ? 1 : 0;
}

/**
 * Công cụ quản trị vượt quyền 3 mức (chốt 2026-11-28, ADR-0009): tra cứu mọi bảng (mức 1), gỡ kẹt quy trình (mức 2), sửa dữ liệu và tài khoản
 * (mức 3); mọi thao tác có lý do và vào Nhật ký vượt quyền.
 */
export function AdminToolsPage() {
  const level = useLevel();
  const [reason, setReason] = useState('');
  const items = [
    { key: 'data', label: t.tabs.data, children: <DataTab level={level} reason={reason} setReason={setReason} /> },
    ...(level >= 2 ? [{ key: 'stuck', label: t.tabs.stuck, children: <StuckTab /> }] : []),
    ...(level >= 3 ? [{ key: 'accounts', label: t.tabs.accounts, children: <AccountsTab /> }] : []),
    { key: 'log', label: t.tabs.log, children: <LogTab /> },
  ];
  return (
    <Card title={t.title} extra={<Tag color="red">{t.yourLevel}: {t.levels[level]}</Tag>}>
      <Alert type="warning" showIcon message={t.intro} style={{ marginBottom: 16 }} />
      <Tabs items={items} destroyOnHidden />
    </Card>
  );
}

// ---------- Tra cứu / sửa dữ liệu ----------

function DataTab({ level, reason, setReason }: { level: number; reason: string; setReason: (r: string) => void }) {
  const [table, setTable] = useState<string>();
  const [search, setSearch] = useState('');
  const [opening, setOpening] = useState<string | null>(null);
  const [asking, setAsking] = useState<string | null>(null);
  const tables = useQuery({ queryKey: ['override', 'tables'], queryFn: () => unwrap(api.GET('/api/v1/Admin_Override/Tables')), staleTime: 300_000 });
  const rows = useQuery({
    queryKey: ['override', 'rows', table, search],
    queryFn: () => unwrap(api.GET('/api/v1/Admin_Override/Records', { params: { query: { Table: table!, Search: search || undefined } } })),
    enabled: !!table,
  });
  const options = useMemo(() => {
    const groups = new Map<string, TableInfo[]>();
    for (const x of tables.data ?? []) groups.set(x.module, [...(groups.get(x.module) ?? []), x]);
    return [...groups.entries()].map(([module, list]) => ({
      label: module,
      options: list.map((x) => ({
        value: x.key,
        disabled: !x.accessible,
        label: `${x.table} – ${x.purpose}${!x.accessible ? ` (${t.needsPermission(x.requiredPermission ?? '')})` : x.readOnlyReason ? ` (${t.readOnly})` : ''}`,
      })),
    }));
  }, [tables.data]);

  const open = (id: string) => (reason ? setOpening(id) : setAsking(id));

  return (
    <>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Select showSearch allowClear placeholder={t.tablePlaceholder} style={{ width: 460 }} options={options} value={table}
            optionFilterProp="label" onChange={(v) => setTable(v)} aria-label={t.table} />
          <Input.Search allowClear placeholder={t.searchPlaceholder} style={{ width: 300 }} onSearch={setSearch} disabled={!table} />
        </div>
        <div className="ems-toolbar-actions">
          {reason && <Typography.Text type="secondary">{t.reasonTitle}: {reason} <Button type="link" size="small" onClick={() => setReason('')}>{t.reasonChange}</Button></Typography.Text>}
        </div>
      </div>
      {tables.error && <Alert type="error" showIcon message={errorMessage(tables.error)} />}
      {rows.error && <Alert type="error" showIcon message={errorMessage(rows.error)} style={{ marginBottom: 12 }} />}
      <Table<Row>
        rowKey="id"
        size="small"
        loading={rows.isFetching}
        dataSource={rows.data ?? []}
        locale={{ emptyText: table ? t.noRows : t.noTable }}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: t.summary, dataIndex: 'summary', render: (s: string) => s || '—' },
          { title: vi.common.status, dataIndex: 'status', width: 180, render: (s?: string | null) => (s ? <StatusTag status={s} /> : null) },
          { title: 'ID', dataIndex: 'id', width: 320, render: (id: string) => <Typography.Text code copyable>{id}</Typography.Text> },
          { title: '', width: 90, render: (_, r) => <Button size="small" onClick={() => open(r.id)}>{t.open}</Button> },
        ]}
      />
      <FormModal<{ reason: string }>
        open={asking !== null}
        title={t.reasonTitle}
        okText={t.open}
        extra={<Typography.Paragraph type="secondary">{t.reasonHint}</Typography.Paragraph>}
        onSubmit={async (v) => { setReason(v.reason.trim()); setOpening(asking); }}
        onClose={() => setAsking(null)}
      >
        <Form.Item name="reason" label={t.reasonTitle} rules={[{ required: true, whitespace: true, message: vi.common.required }, { max: 1000 }]}>
          <Input.TextArea rows={2} autoFocus />
        </Form.Item>
      </FormModal>
      {opening && table && reason && <RecordDrawer table={table} id={opening} reason={reason} level={level} onClose={() => setOpening(null)} />}
    </>
  );
}

function RecordDrawer({ table, id, reason, level, onClose }: { table: string; id: string; reason: string; level: number; onClose: () => void }) {
  const { message } = App.useApp();
  const [form] = Form.useForm<{ values: Record<string, string | null>; reason: string }>();
  const [editing, setEditing] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const q = useQuery({
    queryKey: ['override', 'record', table, id, reason],
    queryFn: () => unwrap(api.GET('/api/v1/Admin_Override/Records/{id}', { params: { path: { id }, query: { Table: table, Reason: reason } } })),
    staleTime: Infinity,
  });
  const r = q.data;
  const canEdit = level >= 3 && !!r && !r.protectedReason && r.fields.some((f) => f.editable);

  const save = async (record: RecordInfo) => {
    const v = await form.validateFields();
    const changes: Record<string, string | null> = {};
    for (const f of record.fields.filter((x) => x.editable)) {
      const next = v.values?.[f.column] ?? null;
      const before = record.values[f.column] ?? null;
      if ((next === '' ? null : next) !== before) changes[f.column] = next === '' ? null : next;
    }
    if (Object.keys(changes).length === 0) { setError(t.noChange); return; }
    const statusChange = record.fields.find((f) => f.kind === 'Enum' && f.column.endsWith('_Status') && f.column in changes);
    const go = async () => {
      setSaving(true);
      setError(null);
      try {
        await unwrap(api.PATCH('/api/v1/Admin_Override/Records/{id}', {
          params: { path: { id }, query: { Table: table } }, headers: ifMatch(record.rowVersion),
          // null = xóa giá trị (cột cho phép trống); schema sinh ra mất dấu nullable của từ điển.
          body: { changes: changes as Record<string, string>, reason: v.reason.trim() },
        }));
        message.success(t.saved);
        setEditing(false);
        await q.refetch();
      } catch (e) {
        setError(errorMessage(e));
      } finally {
        setSaving(false);
      }
    };
    if (statusChange)
      Modal.confirm({
        title: t.statusConfirm(statusChange.label, record.values[statusChange.column] ?? t.empty, changes[statusChange.column] ?? t.empty),
        okButtonProps: { danger: true },
        onOk: go,
      });
    else await go();
  };

  return (
    <Drawer open width={900} onClose={onClose} destroyOnHidden
      title={r ? `${r.table.table} · ${r.id}` : t.record}
      extra={canEdit && !editing && <Button danger onClick={() => { form.setFieldsValue({ values: { ...r!.values }, reason: '' }); setEditing(true); }}>{t.edit}</Button>}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && (
        <Space direction="vertical" style={{ width: '100%' }}>
          <Typography.Text type="secondary">{r.table.purpose}</Typography.Text>
          {r.protectedReason && <Alert type="info" showIcon message={`${t.protected}: ${r.protectedReason}`} />}
          {editing && <Alert type="error" showIcon message={t.editWarning} />}
          {error && <Alert type="error" showIcon message={error} />}
          <Form form={form} layout="vertical" component={editing ? 'form' : false}>
            <Table<FieldInfo>
              rowKey="column"
              size="small"
              pagination={false}
              dataSource={r.fields}
              columns={[
                { title: t.field, dataIndex: 'label', width: 260, render: (l: string, f) => <><div>{l}</div><Typography.Text type="secondary" style={{ fontSize: 12 }}>{f.column}</Typography.Text></> },
                {
                  title: t.value,
                  render: (_, f) => editing && f.editable
                    ? <Form.Item name={['values', f.column]} noStyle><ValueInput field={f} /></Form.Item>
                    : f.masked
                      ? <Tag>{t.masked}</Tag>
                      : <Typography.Text>{r.values[f.column] ?? <Typography.Text type="secondary">{t.empty}</Typography.Text>}</Typography.Text>,
                },
              ]}
            />
            {editing && (
              <Form.Item name="reason" label={t.editReason} rules={[{ required: true, whitespace: true, message: vi.common.required }, { max: 1000 }]} style={{ marginTop: 16 }}>
                <Input.TextArea rows={2} />
              </Form.Item>
            )}
          </Form>
          {editing && (
            <Space>
              <Button type="primary" danger loading={saving} onClick={() => void save(r)}>{vi.common.save}</Button>
              <Button onClick={() => { setEditing(false); setError(null); }}>{vi.common.cancel}</Button>
            </Space>
          )}
        </Space>
      )}
    </Drawer>
  );
}

/** Ô nhập theo kiểu cột; giá trị luôn là chuỗi theo quy ước của công cụ (ngày yyyy-MM-dd, thời điểm ISO, số dấu chấm). */
function ValueInput({ field, value, onChange }: { field: FieldInfo; value?: string | null; onChange?: (v: string | null) => void }) {
  if (field.kind === 'Enum' || field.kind === 'Bool') {
    const options = field.kind === 'Bool' ? ['true', 'false'] : (field.options ?? []);
    return <Select allowClear={field.nullable} style={{ width: 280 }} value={value ?? undefined} onChange={(v) => onChange?.(v ?? null)}
      options={options.map((o) => ({ value: o, label: o }))} />;
  }
  const placeholder = field.kind === 'Date' ? 'yyyy-MM-dd' : field.kind === 'DateTime' ? '2026-11-28T08:00:00+07:00' : undefined;
  if (field.kind === 'Text' && (field.maxLength === null || field.maxLength > 200))
    return <Input.TextArea autoSize={{ minRows: 1, maxRows: 6 }} maxLength={field.maxLength ?? undefined} value={value ?? ''} onChange={(e) => onChange?.(e.target.value)} />;
  return <Input value={value ?? ''} placeholder={placeholder} maxLength={field.maxLength ?? undefined} onChange={(e) => onChange?.(e.target.value)} />;
}

// ---------- Hồ sơ kẹt (mức 2) ----------

function StuckTab() {
  const [days, setDays] = useState<number>(3);
  const [reassigning, setReassigning] = useState<{ taskId: string; step: string } | null>(null);
  const [cancelling, setCancelling] = useState<Stuck | null>(null);
  const [resolving, setResolving] = useState<Stuck | null>(null);
  const q = useQuery({
    queryKey: ['override', 'stuck', days],
    queryFn: () => unwrap(api.GET('/api/v1/Admin_Override/Stuck_Workflows', { params: { query: { Overdue_Days: days } } })),
  });
  const invalidate = [['override', 'stuck'], ['workflowProgress'], ['workflowTask']];
  return (
    <>
      <Typography.Paragraph type="secondary">{t.stuckHint}</Typography.Paragraph>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Space><span>{t.overdueDays}</span><InputNumber min={0} max={365} value={days} onChange={(v) => setDays(v ?? 3)} /></Space>
        </div>
        <div className="ems-toolbar-actions"><Button onClick={() => void q.refetch()}>{vi.common.reload}</Button></div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table<Stuck>
        rowKey="instanceId"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        scroll={{ x: 1100 }}
        columns={[
          { title: t.resource, width: 220, render: (_, s) => <><div>{s.resourceType}</div><Typography.Text type="secondary" copyable style={{ fontSize: 12 }}>{s.resourceId}</Typography.Text></> },
          { title: vi.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          { title: vi.workflowProgress.submittedBy, dataIndex: 'submittedBy', width: 200 },
          { title: t.waitingSince, dataIndex: 'waitingSince', width: 150, render: formatDateTime },
          { title: '', dataIndex: 'problems', width: 220, render: (p: string[]) => p.map((x) => <Tag color="orange" key={x}>{t.problems[x] ?? x}</Tag>) },
          {
            title: t.pendingTasks,
            render: (_, s) => (
              <Space direction="vertical" size={2}>
                {s.pendingTasks.map((task) => (
                  <Space key={task.taskId}>
                    <span>{task.stepCode}: {task.assignedTo}</span>
                    {!task.assigneeActive && <Tag color="red">{vi.status.Locked}</Tag>}
                    <Button size="small" onClick={() => setReassigning({ taskId: task.taskId, step: task.stepCode })}>{t.reassign}</Button>
                  </Space>
                ))}
              </Space>
            ),
          },
          {
            title: '',
            width: 230,
            render: (_, s) => (
              <Space wrap>
                {s.problems.includes('MissingApprovers') && <Button size="small" onClick={() => setResolving(s)}>{t.resolve}</Button>}
                <Button size="small" danger onClick={() => setCancelling(s)}>{t.cancel}</Button>
              </Space>
            ),
          },
        ]}
      />
      <FormModal<{ newUserId: string; reason: string }>
        open={reassigning !== null}
        title={`${t.reassignTitle} ${reassigning?.step ?? ''}`}
        success={t.done}
        invalidate={invalidate}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Admin_Override/Workflow_Task/{id}/Reassign', {
          params: { path: { id: reassigning!.taskId } }, body: { newUserId: v.newUserId, reason: v.reason.trim() },
        }))}
        onClose={() => setReassigning(null)}
      >
        <Form.Item name="newUserId" label={t.newApprover} rules={[{ required: true, message: vi.common.required }]}><UserSelect /></Form.Item>
        <Form.Item name="reason" label={vi.shared.reason} rules={[{ required: true, whitespace: true, message: vi.common.required }, { max: 1000 }]}>
          <Input.TextArea rows={2} />
        </Form.Item>
      </FormModal>
      <ReasonModal open={cancelling !== null} title={t.cancel} invalidate={invalidate}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Admin_Override/Workflow_Instance/{id}/Cancel', {
          params: { path: { id: cancelling!.instanceId } }, headers: ifMatch(cancelling!.rowVersion), body: { reason },
        }))}
        onClose={() => setCancelling(null)} />
      <ReasonModal open={resolving !== null} title={t.resolveTitle} danger={false} invalidate={invalidate}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Admin_Override/Workflow_Instance/{id}/Resolve_Approvers', {
          params: { path: { id: resolving!.instanceId } }, body: { reason },
        }))}
        onClose={() => setResolving(null)} />
    </>
  );
}

// ---------- Tài khoản (mức 3) ----------

function AccountsTab() {
  const [search, setSearch] = useState('');
  const [unlocking, setUnlocking] = useState<Row | null>(null);
  const [granting, setGranting] = useState<Row | null>(null);
  const users = useQuery({
    queryKey: ['override', 'rows', 'Security.User', search],
    queryFn: () => unwrap(api.GET('/api/v1/Admin_Override/Records', { params: { query: { Table: 'Security.User', Search: search || undefined } } })),
  });
  const roles = useQuery({
    queryKey: ['override', 'rows', 'Security.Role', ''],
    queryFn: () => unwrap(api.GET('/api/v1/Admin_Override/Records', { params: { query: { Table: 'Security.Role' } } })),
    enabled: granting !== null,
  });
  return (
    <>
      <Typography.Paragraph type="secondary">{t.accountsHint}</Typography.Paragraph>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters"><Input.Search allowClear placeholder={t.searchPlaceholder} style={{ width: 300 }} onSearch={setSearch} /></div>
      </div>
      {users.error && <Alert type="error" showIcon message={errorMessage(users.error)} />}
      <Table<Row>
        rowKey="id"
        size="small"
        loading={users.isFetching}
        dataSource={users.data ?? []}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: t.account, dataIndex: 'summary' },
          { title: vi.common.status, dataIndex: 'status', width: 160, render: (s?: string | null) => (s ? <StatusTag status={s} /> : null) },
          {
            title: '',
            width: 260,
            render: (_, u) => (
              <Space>
                {u.status === 'Locked' && <Button size="small" onClick={() => setUnlocking(u)}>{t.unlock}</Button>}
                {u.status === 'Active' && <Button size="small" danger onClick={() => setGranting(u)}>{t.emergencyRole}</Button>}
              </Space>
            ),
          },
        ]}
      />
      <ReasonModal open={unlocking !== null} title={t.unlockTitle(unlocking?.summary ?? '')} danger={false} invalidate={[['override', 'rows']]}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Admin_Override/User/{id}/Unlock', { params: { path: { id: unlocking!.id } }, body: { reason } }))}
        onClose={() => setUnlocking(null)} />
      <FormModal<{ roleId: string; until: Dayjs; reason: string }>
        open={granting !== null}
        title={t.emergencyRoleTitle(granting?.summary ?? '')}
        danger
        success={t.done}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Admin_Override/User/{id}/Emergency_Role', {
          params: { path: { id: granting!.id } }, body: { roleId: v.roleId, effectiveTo: toIsoOffset(v.until) ?? '', reason: v.reason.trim() },
        }))}
        onClose={() => setGranting(null)}
      >
        <Form.Item name="roleId" label={t.role} rules={[{ required: true, message: vi.common.required }]}>
          <Select showSearch optionFilterProp="label" loading={roles.isFetching}
            options={(roles.data ?? []).map((r) => ({ value: r.id, label: r.summary || r.id }))} />
        </Form.Item>
        <Form.Item name="until" label={t.until} extra={t.untilHint} rules={[{ required: true, message: vi.common.required }]}>
          <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" />
        </Form.Item>
        <Form.Item name="reason" label={vi.shared.reason} rules={[{ required: true, whitespace: true, message: vi.common.required }, { max: 1000 }]}>
          <Input.TextArea rows={2} />
        </Form.Item>
      </FormModal>
    </>
  );
}

// ---------- Nhật ký vượt quyền ----------

function LogTab() {
  const [page, setPage] = useState(1);
  const [action, setAction] = useState<string>();
  const q = useQuery({
    queryKey: ['override', 'log', page, action],
    queryFn: () => unwrap(api.GET('/api/v1/Admin_Override/Log', { params: { query: { Page_Number: page, Page_Size: 20, Action: action } } })),
  });
  return (
    <>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Select allowClear placeholder={t.logAction} style={{ width: 220 }} value={action} onChange={(v) => { setAction(v); setPage(1); }}
            options={Object.entries(t.logActions).map(([value, label]) => ({ value, label }))} />
        </div>
        <div className="ems-toolbar-actions"><Button onClick={() => void q.refetch()}>{vi.common.reload}</Button></div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        scroll={{ x: 1100 }}
        pagination={{ current: page, pageSize: 20, total: q.data?.totalCount ?? 0, onChange: setPage, showSizeChanger: false }}
        columns={[
          { title: t.when, dataIndex: 'occurredAt', width: 150, render: formatDateTime },
          { title: t.actor, dataIndex: 'actor', width: 200 },
          { title: t.logAction, dataIndex: 'action', width: 150, render: (a: string) => t.logActions[a] ?? a },
          { title: t.resource, width: 260, render: (_, e) => <><div>{e.resourceType}</div><Typography.Text type="secondary" style={{ fontSize: 12 }}>{e.resourceId}</Typography.Text></> },
          { title: t.details, dataIndex: 'details', ellipsis: true, render: (d?: string | null) => d && <Typography.Text style={{ fontSize: 12 }}>{d}</Typography.Text> },
        ]}
      />
    </>
  );
}
