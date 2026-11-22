import { useQuery } from '@tanstack/react-query';
import { Alert, Card, DatePicker, Descriptions, Space, Table } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { StatusTag } from '@/shared/StatusTag';

type Count = Schemas['RiskCountDto'];
type Summary = Schemas['RiskSummary'];

function CountTable({ title, rows, status }: { title: string; rows: Count[]; status?: boolean }) {
  return (
    <Table<Count> size="small" rowKey="key" pagination={false} title={() => title} dataSource={rows} columns={[
      { title, dataIndex: 'key', render: (k: string) => (status ? <StatusTag status={k} /> : k) },
      { title: vi.labels.soLuong, dataIndex: 'count', width: 100 },
    ]} />
  );
}

function RiskList({ title, rows }: { title: string; rows: Summary[] }) {
  return (
    <Table<Summary> size="small" rowKey="id" pagination={false} title={() => title} dataSource={rows} columns={[
      { title: vi.common.code, dataIndex: 'code', width: 130, render: (c: string, r) => <Link to={`/rsk/risks?open=${r.id}`}>{c}</Link> },
      { title: vi.common.name, dataIndex: 'name' },
      { title: vi.labels.muc, dataIndex: 'level', width: 100 },
      { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
    ]} />
  );
}

/** API-RSK report, FR-RSK-007: tổng hợp rủi ro, sự cố, hành động khắc phục, chi phí theo kỳ. */
export function RiskReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs()]);
  const q = useQuery({
    queryKey: ['risk', 'report', range[0].valueOf(), range[1].valueOf()],
    queryFn: () => unwrap(api.GET('/api/v1/Risk/Report', { params: { query: { From: toDateOnly(range[0])!, To: toDateOnly(range[1])! } } })),
  });
  const r = q.data;
  return (
    <Card title={vi.rsk.report}>
      <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} style={{ marginBottom: 12 }}
        onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={vi.labels.coSoTinh} span={3}>{r.basis}</Descriptions.Item>
            <Descriptions.Item label={`${vi.rsk.incidents} trong kỳ`}>{r.incidentsInPeriod}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.hanhDongDangMo}>{r.actionsOpen}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.hanhDongQuaHan}>{r.actionsOverdue}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.choXacMinh}>{r.actionsAwaitingVerification}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.daDong}>{r.actionsClosed}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.chiPhiUocTinhThucTe}>
              {r.costs.length === 0 ? '—' : r.costs.map((c) => `${formatAmount(c.estimated, c.currencyCode)} / ${formatAmount(c.actual, c.currencyCode)}`).join('; ')}
            </Descriptions.Item>
          </Descriptions>
          <Space align="start" wrap>
            <CountTable title={vi.labels.ruiRoTheoTrangThai} rows={r.risksByStatus} status />
            <CountTable title={vi.labels.ruiRoTheoMuc} rows={r.risksByLevel} />
            <CountTable title={vi.labels.suCoTheoTrangThai} rows={r.incidentsByStatus} status />
          </Space>
          <RiskList title={vi.labels.vuotNguongChuaCoQuyetDinh} rows={r.aboveThresholdWithoutDecision} />
          <RiskList title={vi.labels.denHanRaSoat} rows={r.reviewsDue} />
          <div style={{ color: '#888' }}>{vi.shared.generatedAt(formatDateTime(r.generatedAt))}</div>
        </Space>
      )}
    </Card>
  );
}
