import { useQuery } from '@tanstack/react-query';
import { Alert, Card, Col, DatePicker, Descriptions, Row, Space } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { ReportFileButtons } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { BarList, ChartCard, countItems } from '@/shared/charts';
import { ClientTable } from '@/shared/ClientTable';
import { tx } from '@/i18n';

type Count = Schemas['RiskCountDto'];
type Summary = Schemas['RiskSummary'];

/** Phân bố theo nhóm dạng thanh ngang (ui-gaps 2026-11-22); mức rủi ro giữ thứ tự mức, không xếp theo số. */
function CountTable({ title, rows, status }: { title: string; rows: Count[]; status?: boolean }) {
  return (
    <ChartCard title={title}>
      <BarList sort={status} items={status ? countItems(rows) : countItems([...rows].sort((a, b) => a.key.localeCompare(b.key)), (k) => k)} />
    </ChartCard>
  );
}

function RiskList({ title, rows }: { title: string; rows: Summary[] }) {
  return (
    <ClientTable<Summary> size="small" rowKey="id" title={() => title} dataSource={rows} columns={[
      { title: tx.common.code, dataIndex: 'code', width: 130, render: (c: string, r) => <Link to={`/rsk/risks?open=${r.id}`}>{c}</Link> },
      { title: tx.common.name, dataIndex: 'name' },
      { title: tx.labels.muc, dataIndex: 'level', width: 100 },
      { title: tx.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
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
    <Card title={tx.rsk.report}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false}
            onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
        </div>
        <div className="ems-toolbar-actions">
          <ReportFileButtons path="/api/v1/Risk/Report" params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} name="bao-cao-rui-ro" />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={tx.labels.coSoTinh} span={3}>{r.basis}</Descriptions.Item>
            <Descriptions.Item label={tx.misc.inPeriod(tx.rsk.incidents)}>{r.incidentsInPeriod}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.hanhDongDangMo}>{r.actionsOpen}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.hanhDongQuaHan}>{r.actionsOverdue}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.choXacMinh}>{r.actionsAwaitingVerification}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.daDong}>{r.actionsClosed}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.chiPhiUocTinhThucTe}>
              {r.costs.length === 0 ? '—' : r.costs.map((c) => `${formatAmount(c.estimated, c.currencyCode)} / ${formatAmount(c.actual, c.currencyCode)}`).join('; ')}
            </Descriptions.Item>
          </Descriptions>
          <Row gutter={[12, 12]}>
            <Col xs={24} lg={12}>
              <ChartCard title={tx.charts.actionPipeline}>
                <BarList sort={false} items={[
                  { key: 'open', label: tx.labels.hanhDongDangMo, value: r.actionsOpen },
                  { key: 'overdue', label: tx.labels.hanhDongQuaHan, value: r.actionsOverdue },
                  { key: 'verify', label: tx.labels.choXacMinh, value: r.actionsAwaitingVerification },
                  { key: 'closed', label: tx.labels.daDong, value: r.actionsClosed },
                ]} />
              </ChartCard>
            </Col>
            <Col xs={24} lg={12}><CountTable title={tx.labels.ruiRoTheoMuc} rows={r.risksByLevel} /></Col>
            <Col xs={24} lg={12}><CountTable title={tx.labels.ruiRoTheoTrangThai} rows={r.risksByStatus} status /></Col>
            <Col xs={24} lg={12}><CountTable title={tx.labels.suCoTheoTrangThai} rows={r.incidentsByStatus} status /></Col>
          </Row>
          <RiskList title={tx.labels.vuotNguongChuaCoQuyetDinh} rows={r.aboveThresholdWithoutDecision} />
          <RiskList title={tx.labels.denHanRaSoat} rows={r.reviewsDue} />
          <div style={{ color: 'var(--ems-text-secondary)' }}>{tx.shared.generatedAt(formatDateTime(r.generatedAt))}</div>
        </Space>
      )}
    </Card>
  );
}
