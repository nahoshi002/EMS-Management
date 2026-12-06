import { useQuery } from '@tanstack/react-query';
import { Alert, Descriptions, Space, Tag, Typography } from 'antd';
import { Link } from 'react-router-dom';
import { api, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { formatDate, formatDateTime } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { useUserOptions } from '@/shared/lookups';
import { StatusTag } from '@/shared/StatusTag';
import { ClientTable } from '@/shared/ClientTable';
import { tx } from '@/i18n';

/** WF10: rủi ro gắn dự án và hành động khắc phục giao thành công việc của dự án. */
export function ProjectRiskPanel({ projectId }: { projectId: string }) {
  const users = useUserOptions();
  const q = useQuery({ queryKey: ['project', 'risk', projectId], queryFn: () => unwrap(api.GET('/api/v1/Project/{id}/Risk', { params: { path: { id: projectId } } })) });
  if (q.error) return <Alert type="error" showIcon message={errorMessage(q.error)} />;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <ClientTable rowKey="id" size="small" loading={q.isFetching} title={() => tx.rsk.risks} dataSource={q.data?.risks ?? []}
        columns={[
          { title: tx.common.code, dataIndex: 'code', width: 130, render: (c: string, r) => <Link to={`/rsk/risks?open=${r.id}`}>{c}</Link> },
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.rsk.level, dataIndex: 'level', width: 120 },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
        ]} />
      <ClientTable rowKey="id" size="small" title={() => tx.rsk.actions} dataSource={q.data?.actions ?? []}
        columns={[
          { title: tx.rsk.title, dataIndex: 'title', render: (t: string, a) => <Link to={`/rsk/actions?open=${a.id}`}>{t}</Link> },
          { title: tx.rsk.owner, dataIndex: 'ownerUserId', render: (id: string) => users.name(id) },
          { title: tx.rsk.dueDate, dataIndex: 'dueDate', width: 110, render: (d: string, a) => <span style={{ color: a.overdue ? 'var(--ems-danger)' : undefined }}>{formatDate(d)}</span> },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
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
      <Space wrap>{c.totals.map((t) => <Tag key={t.currencyCode} color="blue">{tx.fin.total}: {formatAmount(t.amount, t.currencyCode)}</Tag>)}</Space>
      <ClientTable rowKey="budgetId" size="small" title={() => tx.fin.budgets} dataSource={c.budgets}
        columns={[
          { title: tx.common.code, render: (_, b) => `${b.code} v${b.versionNumber}` },
          { title: tx.fin.total, align: 'right', render: (_, b) => formatAmount(b.totalAmount, b.currencyCode) },
          { title: tx.fin.committed, align: 'right', render: (_, b) => formatAmount(b.committedAmount, b.currencyCode) },
          { title: tx.fin.actual, align: 'right', render: (_, b) => formatAmount(b.actualAmount, b.currencyCode) },
          { title: tx.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
        ]} />
      <ClientTable rowKey="itemId" size="small" title={() => tx.prj.materials} dataSource={c.materials}
        columns={[
          { title: tx.inv.item, dataIndex: 'itemCode' },
          { title: tx.labels.xuat, dataIndex: 'issuedQuantity', align: 'right' },
          { title: tx.labels.hoanTra, dataIndex: 'returnedQuantity', align: 'right' },
          { title: tx.labels.rong, dataIndex: 'netQuantity', align: 'right', render: (n: number, m) => `${formatAmount(n)} ${m.baseUnit}` },
        ]} />
      <Descriptions size="small" bordered column={2} title={tx.prj.labor}>
        <Descriptions.Item label={tx.labels.phutDaDuyet}>{c.labor.approvedMinutes}</Descriptions.Item>
        <Descriptions.Item label={tx.prj.minutesWithoutRate}>{c.labor.minutesWithoutRate}</Descriptions.Item>
        <Descriptions.Item label={tx.fin.amount} span={2}>{(c.labor.amounts ?? []).map((a) => formatAmount(a.amount, a.currencyCode)).join('; ')}</Descriptions.Item>
      </Descriptions>
      <Typography.Text type="secondary">{tx.cer.basis}: {c.basis} · {formatDateTime(c.generatedAt)}</Typography.Text>
    </Space>
  );
}
