import { useQuery } from '@tanstack/react-query';
import { Alert, Descriptions, Space, Table, Tag, Typography } from 'antd';
import { Link } from 'react-router-dom';
import { api, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { formatDate, formatDateTime } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { useUserOptions } from '@/shared/lookups';
import { StatusTag } from '@/shared/StatusTag';

/** WF10: rủi ro gắn dự án và hành động khắc phục giao thành công việc của dự án. */
export function ProjectRiskPanel({ projectId }: { projectId: string }) {
  const users = useUserOptions();
  const q = useQuery({ queryKey: ['project', 'risk', projectId], queryFn: () => unwrap(api.GET('/api/v1/Project/{id}/Risk', { params: { path: { id: projectId } } })) });
  if (q.error) return <Alert type="error" showIcon message={errorMessage(q.error)} />;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Table rowKey="id" size="small" loading={q.isFetching} title={() => vi.rsk.risks} dataSource={q.data?.risks ?? []} pagination={false}
        columns={[
          { title: vi.common.code, dataIndex: 'code', width: 130, render: (c: string, r) => <Link to={`/rsk/risks?open=${r.id}`}>{c}</Link> },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.rsk.level, dataIndex: 'level', width: 120 },
          { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
        ]} />
      <Table rowKey="id" size="small" title={() => vi.rsk.actions} dataSource={q.data?.actions ?? []} pagination={false}
        columns={[
          { title: vi.rsk.title, dataIndex: 'title', render: (t: string, a) => <Link to={`/rsk/actions?open=${a.id}`}>{t}</Link> },
          { title: vi.rsk.owner, dataIndex: 'ownerUserId', render: (id: string) => users.name(id) },
          { title: vi.rsk.dueDate, dataIndex: 'dueDate', width: 110, render: (d: string, a) => <span style={{ color: a.overdue ? '#cf1322' : undefined }}>{formatDate(d)}</span> },
          { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
        ]} />
    </Space>
  );
}

/** FR-PRJ-006: chi phí truy về nguồn – ngân sách FIN, nhu cầu mua PUR, vật tư INV, nhân công (quyền riêng). */
export function ProjectCostPanel({ projectId }: { projectId: string }) {
  const q = useQuery({ queryKey: ['project', 'cost', projectId], queryFn: () => unwrap(api.GET('/api/v1/Project/{id}/Cost', { params: { path: { id: projectId } } })) });
  const c = q.data;
  if (q.error) return <Alert type="error" showIcon message={errorMessage(q.error)} />;
  if (!c) return null;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Space wrap>{c.totals.map((t) => <Tag key={t.currencyCode} color="blue">{vi.fin.total}: {formatAmount(t.amount, t.currencyCode)}</Tag>)}</Space>
      <Table rowKey="budgetId" size="small" title={() => vi.fin.budgets} dataSource={c.budgets} pagination={false}
        columns={[
          { title: vi.common.code, render: (_, b) => `${b.code} v${b.versionNumber}` },
          { title: vi.fin.total, align: 'right', render: (_, b) => formatAmount(b.totalAmount, b.currencyCode) },
          { title: vi.fin.committed, align: 'right', render: (_, b) => formatAmount(b.committedAmount, b.currencyCode) },
          { title: vi.fin.actual, align: 'right', render: (_, b) => formatAmount(b.actualAmount, b.currencyCode) },
          { title: vi.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
        ]} />
      <Table rowKey="itemId" size="small" title={() => vi.prj.materials} dataSource={c.materials} pagination={false}
        columns={[
          { title: vi.inv.item, dataIndex: 'itemCode' },
          { title: vi.labels.xuat, dataIndex: 'issuedQuantity', align: 'right' },
          { title: vi.labels.hoanTra, dataIndex: 'returnedQuantity', align: 'right' },
          { title: vi.labels.rong, dataIndex: 'netQuantity', align: 'right', render: (n: number, m) => `${formatAmount(n)} ${m.baseUnit}` },
        ]} />
      <Descriptions size="small" bordered column={2} title={vi.prj.labor}>
        <Descriptions.Item label={vi.labels.phutDaDuyet}>{c.labor.approvedMinutes}</Descriptions.Item>
        <Descriptions.Item label={vi.prj.minutesWithoutRate}>{c.labor.minutesWithoutRate}</Descriptions.Item>
        <Descriptions.Item label={vi.fin.amount} span={2}>{(c.labor.amounts ?? []).map((a) => formatAmount(a.amount, a.currencyCode)).join('; ')}</Descriptions.Item>
      </Descriptions>
      <Typography.Text type="secondary">{vi.cer.basis}: {c.basis} · {formatDateTime(c.generatedAt)}</Typography.Text>
    </Space>
  );
}
