import { ReloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Form, Input, Select, Table, Tag, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime, toIsoOffset } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { Attempts } from './CampaignDrawer';
import { AdvancedSearch } from '@/shared/columnFilters';

type Item = Schemas['EmailQueueItemDto'];
const t = vi.eml.queue;
const STATUSES = ['Queued', 'Sending', 'Retry_Scheduled', 'Accepted_By_Provider', 'Delivered', 'Bounced', 'Failed', 'Unknown', 'Cancelled'];
const required = [{ required: true, message: vi.common.required }];

/** Hàng chờ email (2026-11-28): mọi thư trong phạm vi được xem, trạng thái gửi, số lần thử, lỗi gần nhất; đối soát thư "Chưa rõ" (SQ08). */
export function EmailQueuePage() {
  const { can } = useAuth();
  const list = useListState(20);
  const [status, setStatus] = useState<string>();
  const [range, setRange] = useState<[Dayjs, Dayjs] | null>(null);
  const [reconciling, setReconciling] = useState<Item | null>(null);
  const key = ['emailQueue'];

  const summary = useQuery({ queryKey: [...key, 'summary'], queryFn: () => unwrap(api.GET('/api/v1/Email_Message/Summary')), refetchInterval: 15_000 });
  const q = useQuery({
    queryKey: [...key, 'list', list.query, status, range?.[0]?.valueOf(), range?.[1]?.valueOf()],
    queryFn: () => unwrap(api.GET('/api/v1/Email_Message', {
      params: {
        query: {
          ...list.query,
          ...(status ? { Status: status as Schemas['EmailMessageStatus'] } : {}),
          ...(range ? { From: toIsoOffset(range[0].startOf('day')), To: toIsoOffset(range[1].add(1, 'day').startOf('day')) } : {}),
        },
      },
    })),
    refetchInterval: 15_000,
  });
  const counts = Object.fromEntries((summary.data ?? []).map((c) => [c.status, c.count]));
  const total = (summary.data ?? []).reduce((n, c) => n + c.count, 0);
  const pick = (s?: string) => { setStatus(s); list.resetPage(); };

  return (
    <Card title={t.title}>
      <Typography.Paragraph type="secondary">{t.hint}</Typography.Paragraph>
      <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8, marginBottom: 16 }} aria-label={vi.common.status}>
        <Tag.CheckableTag checked={!status} onChange={() => pick(undefined)}>{t.all} ({total})</Tag.CheckableTag>
        {STATUSES.filter((s) => counts[s]).map((s) => (
          <Tag.CheckableTag key={s} checked={status === s} onChange={() => pick(status === s ? undefined : s)}>{vi.status[s] ?? s} ({counts[s]})</Tag.CheckableTag>
        ))}
      </div>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Input.Search allowClear placeholder={t.search} onSearch={list.setSearch} style={{ width: 280 }} />
          <AdvancedSearch fields={q.data?.fields} filters={list.filters} setFilters={list.setFilters} labels={list.labels} scope={window.location.pathname} />
          <Select allowClear placeholder={vi.common.status} style={{ width: 220 }} value={status} onChange={pick}
            options={statusOptions(STATUSES)} />
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} onChange={(v) => { setRange(v && v[0] && v[1] ? [v[0], v[1]] : null); list.resetPage(); }} />
        </div>
        <div className="ems-toolbar-actions">
          <Button icon={<ReloadOutlined />} onClick={() => { void q.refetch(); void summary.refetch(); }}>{vi.common.reload}</Button>
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table<Item>
        rowKey="id"
        loading={q.isFetching && !q.data}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        scroll={{ x: 1400 }}
        expandable={{ expandedRowRender: (m) => <Attempts messageId={m.id} /> }}
        columns={list.columns([
          { title: t.createdAt, dataIndex: 'createdAt', width: 140, render: formatDateTime },
          { title: t.recipient, dataIndex: 'address', width: 220, ellipsis: true },
          { title: vi.eml.subject, dataIndex: 'subject', width: 260, ellipsis: true },
          { title: vi.common.status, dataIndex: 'status', width: 180, render: (s: string) => <StatusTag status={s} /> },
          { title: t.attempts, dataIndex: 'attempts', width: 80, align: 'right' },
          { title: t.lastError, dataIndex: 'lastError', width: 260, ellipsis: { showTitle: true }, render: (e?: string | null) => e && <Typography.Text type="danger">{e}</Typography.Text> },
          { title: vi.common.updatedAt, width: 140, render: (_, m) => formatDateTime(m.updatedAt ?? m.createdAt) },
          {
            title: '',
            width: 110,
            render: (_, m) => m.status === 'Unknown' && can(P.emailMessage.reconcile) && (
              <Button size="small" danger onClick={() => setReconciling(m)}>{vi.eml.reconcile}</Button>
            ),
          },
        ], q.data)}
      />
      <FormModal<{ outcome: string; reason: string }>
        open={reconciling !== null}
        title={vi.eml.reconcile}
        extra={<Alert type="warning" showIcon message={vi.eml.reconcileHint} style={{ marginBottom: 12 }} />}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Email_Message/{id}/Reconcile', {
          params: { path: { id: reconciling!.id } }, body: v, headers: ifMatch(reconciling!.rowVersion),
        }))}
        invalidate={[key]}
        onClose={() => setReconciling(null)}
      >
        <Form.Item name="outcome" label={vi.eml.outcome} rules={required}>
          <Select options={Object.entries(vi.eml.outcomes).map(([value, label]) => ({ value, label }))} />
        </Form.Item>
        <Form.Item name="reason" label={vi.shared.reason} rules={[{ required: true, whitespace: true, message: vi.common.required }]}>
          <Input.TextArea rows={3} />
        </Form.Item>
      </FormModal>
    </Card>
  );
}
