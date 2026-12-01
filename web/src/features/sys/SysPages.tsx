import { PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, AutoComplete, Button, Card, Checkbox, DatePicker, Form, Input, Select, Table } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDateTime, toIsoOffset } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useUserOptions } from '@/shared/lookups';
import { ConfirmButton, ExportButton, ListToolbar } from '@/shared/PageParts';
import { UserSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { resourceTypeLabel, resourceTypeOptions } from './WorkflowsPage';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Delegation = Schemas['DelegationDto'];
type Message = Schemas['IntegrationMessageDto'];
const dateTime = { showTime: { format: 'HH:mm' }, format: 'DD/MM/YYYY HH:mm' } as const;

interface DelegationValues { fromUserId: string; toUserId: string; scopeType: string; range: [Dayjs, Dayjs] }

/** FR-IAM-006: ủy quyền xử lý có thời hạn – phạm vi All hoặc một loại hồ sơ có quy trình; thu hồi trước hạn, không xóa. */
export function DelegationsPage() {
  const { can } = useAuth();
  const users = useUserOptions();
  const [userId, setUserId] = useState<string>();
  const [effectiveOnly, setEffectiveOnly] = useState(true);
  const [creating, setCreating] = useState(false);
  const q = useQuery({
    queryKey: ['delegation', 'list', userId, effectiveOnly],
    queryFn: () => unwrap(api.GET('/api/v1/Delegation', { params: { query: { ...(userId ? { User_ID: userId } : {}), Effective_Only: effectiveOnly } } })),
  });
  const revoke = useApiMutation(
    (d: Delegation) => unwrap(api.POST('/api/v1/Delegation/{id}/Revoke', { params: { path: { id: d.id } }, headers: ifMatch(d.rowVersion) })),
    { invalidate: [['delegation']] },
  );
  const manage = can(P.delegation.manage);
  return (
    <Card title={tx.sys.delegations} extra={manage && <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>{tx.common.create}</Button>}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Select allowClear showSearch filterOption={filterOption} placeholder={tx.labels.nguoiDung} style={{ width: 260 }} options={users.options} value={userId} onChange={setUserId} />
          <Checkbox checked={effectiveOnly} onChange={(e) => setEffectiveOnly(e.target.checked)}>{tx.sys.effectiveOnly}</Checkbox>
        </div>
        <div className="ems-toolbar-actions">
          <ExportButton type="Delegation" params={{ User_ID: userId, Effective_Only: effectiveOnly }} />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable<Delegation> rowKey="id" loading={q.isFetching} dataSource={q.data ?? []} columns={[
        { title: tx.sys.from, dataIndex: 'fromUserId', render: (id: string) => users.name(id) },
        { title: tx.sys.to, dataIndex: 'toUserId', render: (id: string) => users.name(id) },
        { title: tx.sys.scope, dataIndex: 'scopeType', render: (s: string) => (s === 'All' ? tx.sys.scopeAll : resourceTypeLabel(s)) },
        { title: tx.sys.effectiveFrom, dataIndex: 'effectiveFrom', width: 150, render: formatDateTime },
        { title: tx.labels.den, dataIndex: 'effectiveTo', width: 150, render: formatDateTime },
        { title: tx.common.status, width: 150, render: (_, d) => <StatusTag status={d.isEffective ? 'Active' : d.status} /> },
        {
          title: '', width: 100, render: (_, d) => manage && d.status === 'Active' && (
            <ConfirmButton title={`${tx.sys.revoke}?`} onConfirm={() => revoke.mutate(d)}>{tx.sys.revoke}</ConfirmButton>
          ),
        },
      ]} />
      <FormModal<DelegationValues> open={creating} title={`${tx.common.create} ${tx.sys.delegations.toLowerCase()}`}
        initialValues={{ scopeType: 'All', range: [dayjs(), dayjs().add(7, 'day')] }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Delegation', {
          body: { fromUserId: v.fromUserId, toUserId: v.toUserId, scopeType: v.scopeType.trim(), effectiveFrom: toIsoOffset(v.range[0]) ?? '', effectiveTo: toIsoOffset(v.range[1]) ?? '' },
        }))}
        invalidate={[['delegation']]} onClose={() => setCreating(false)}>
        <Form.Item name="fromUserId" label={tx.sys.from} rules={required}><UserSelect /></Form.Item>
        <Form.Item name="toUserId" label={tx.sys.to} rules={required}><UserSelect /></Form.Item>
        <Form.Item name="scopeType" label={tx.sys.scope} rules={required} extra={tx.sys.scopeHint}>
          <AutoComplete options={[{ value: 'All', label: `All – ${tx.sys.scopeAll}` }, ...resourceTypeOptions]}
            filterOption={(i, o) => String(o?.value ?? '').toLowerCase().includes(i.toLowerCase())} />
        </Form.Item>
        <Form.Item name="range" label={tx.misc.rangeTo(tx.sys.effectiveFrom)} rules={required}><DatePicker.RangePicker {...dateTime} /></Form.Item>
      </FormModal>
    </Card>
  );
}

type MsgStatus = 'Processing' | 'Processed' | 'Needs_Reconciliation' | 'Retry_Allowed' | 'Resolved';

/** NFR-INT-001, BR-INT-01: sổ tích hợp; lỗi phải qua đối soát (có lý do) trước khi nạp lại hoặc đóng. */
export function IntegrationPage() {
  const { can } = useAuth();
  const list = useListState();
  const url = useUrlFilters();
  const [needsAttention, setNeedsAttention] = useState(() => url.flag('Needs_Attention'));
  // Từ thẻ trang chủ (cần đối soát + được thử lại) thì bỏ lọc trạng thái mặc định.
  const [status, setStatus] = useState<MsgStatus | undefined>(() => (url.flag('Needs_Attention') ? undefined : 'Needs_Reconciliation'));
  const [direction, setDirection] = useState<'Inbound' | 'Outbound'>();
  const [reconciling, setReconciling] = useState<Message | null>(null);
  const q = useQuery({
    queryKey: ['integrationMessage', 'list', list.query, status, direction, needsAttention],
    queryFn: () => unwrap(api.GET('/api/v1/Integration_Message', {
      params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(needsAttention ? { Needs_Attention: true } : {}), ...(direction ? { Direction: direction } : {}) } },
    })),
  });
  return (
    <Card title={tx.sys.integration}>
      <ViewFilterTag view={needsAttention ? 'Attention' : undefined} onClear={() => { setNeedsAttention(false); url.clear('Needs_Attention'); list.resetPage(); }} />
<ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Integration_Message"
        exportParams={{ ...list.query, Status: status, Needs_Attention: needsAttention || undefined, Direction: direction }}
        filters={(
          <>
            <Select allowClear placeholder={tx.common.status} style={{ width: 180 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
              options={statusOptions(['Processing', 'Processed', 'Needs_Reconciliation', 'Retry_Allowed', 'Resolved'])} />
            <Select allowClear placeholder={tx.sys.direction} style={{ width: 130 }} value={direction} onChange={(v) => { setDirection(v); list.resetPage(); }}
              options={Object.entries(tx.sys.directions).map(([value, label]) => ({ value, label }))} />
          </>
        )}
      />
      <Table<Message> rowKey="id" loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)} columns={list.columns([
        { title: tx.sys.systemCode, dataIndex: 'systemCode', width: 130 },
        { title: tx.sys.externalEventId, dataIndex: 'externalEventId' },
        { title: tx.sys.direction, dataIndex: 'direction', width: 100, render: (d: string) => tx.sys.directions[d] ?? d },
        { title: tx.sys.retryCount, dataIndex: 'retryCount', width: 90 },
        { title: tx.common.status, dataIndex: 'status', width: 160, render: (s: string) => <StatusTag status={s} /> },
        { title: tx.labels.luc, dataIndex: 'createdAt', width: 150, render: formatDateTime },
        {
          title: '', width: 100, render: (_, m) => can(P.integrationMessage.reconcile) && m.status === 'Needs_Reconciliation' && (
            <Button size="small" onClick={() => setReconciling(m)}>{tx.sys.reconcile}</Button>
          ),
        },
      ], q.data)} />
      <FormModal<Schemas['ReconcileIntegrationMessageRequest']> open={reconciling !== null} title={tx.sys.reconcile} initialValues={{ allowRetry: true }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Integration_Message/{id}/Reconcile', {
          params: { path: { id: reconciling!.id } }, body: { allowRetry: v.allowRetry ?? false, reason: v.reason }, headers: ifMatch(reconciling!.rowVersion),
        }))}
        invalidate={[['integrationMessage']]} onClose={() => setReconciling(null)}>
        <Form.Item name="allowRetry" valuePropName="checked"><Checkbox>{tx.sys.allowRetry}</Checkbox></Form.Item>
        <Form.Item name="reason" label={tx.shared.reason} rules={required}><Input.TextArea rows={3} /></Form.Item>
      </FormModal>
    </Card>
  );
}
