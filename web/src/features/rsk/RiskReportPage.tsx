import { useQuery } from '@tanstack/react-query';
import { AlertOutlined, AuditOutlined, ClockCircleOutlined, DollarOutlined, FireOutlined, ToolOutlined, WarningOutlined } from '@ant-design/icons';
import { Col, Row } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api, unwrap, type Schemas } from '@/api/client';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { ReportFileButtons } from '@/shared/PageParts';
import { KpiGrid, PeriodFilter, ReportSection, ReportShell, toneIf } from '@/shared/reportKit';
import { StatusTag } from '@/shared/StatusTag';
import { BarList, ChartCard, countItems } from '@/shared/charts';
import { ClientTable } from '@/shared/ClientTable';
import { SegmentedBar } from '@/shared/chartForms';
import { tx } from '@/i18n';

type Count = Schemas['RiskCountDto'];
type Summary = Schemas['RiskSummary'];

/** Phân bố theo nhóm dạng thanh ngang (ui-gaps 2026-11-22); mức rủi ro giữ thứ tự mức, không xếp theo số. */
function CountTable({ title, rows, status }: { title: string; rows: Count[]; status?: boolean }) {
  return (
    <ChartCard title={title}>
      {status ? <SegmentedBar items={countItems(rows)} /> : <BarList sort={false} items={countItems([...rows].sort((a, b) => a.key.localeCompare(b.key)), (k) => k)} />}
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

/**
 * API-RSK report, FR-RSK-007 – báo cáo ĐIỀU HÀNH rủi ro. Thứ tự: chỉ số (hành động quá hạn tô đỏ, chờ xác minh tô vàng) →
 * "Cần xử lý trước": rủi ro vượt ngưỡng chưa có quyết định + đến hạn rà soát (người có quyền mở thẳng hồ sơ) →
 * dòng chảy hành động khắc phục (giữ thứ tự bước) + rủi ro theo mức (giữ thứ tự mức) + theo trạng thái.
 */
export function RiskReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs()]);
  const q = useQuery({
    queryKey: ['risk', 'report', range[0].valueOf(), range[1].valueOf()],
    queryFn: () => unwrap(api.GET('/api/v1/Risk/Report', { params: { query: { From: toDateOnly(range[0])!, To: toDateOnly(range[1])! } } })),
  });
  const r = q.data;
  const urgent = r ? r.aboveThresholdWithoutDecision.length + r.reviewsDue.length : 0;
  return (
    <ReportShell icon={<WarningOutlined />} title={tx.rsk.report} description={tx.reportKit.desc.risk} error={q.error}
      filters={<PeriodFilter value={range} onChange={setRange} />}
      actions={<ReportFileButtons path="/api/v1/Risk/Report" params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} name="bao-cao-rui-ro" />}
      footer={r && `${tx.labels.coSoTinh}: ${r.basis} · ${tx.shared.generatedAt(formatDateTime(r.generatedAt))}`}>
      {r && (
        <>
          <KpiGrid items={[
            { label: tx.misc.inPeriod(tx.rsk.incidents), value: r.incidentsInPeriod, icon: <AlertOutlined /> },
            { label: tx.labels.vuotNguongChuaCoQuyetDinh, value: r.aboveThresholdWithoutDecision.length, icon: <FireOutlined />, tone: toneIf(r.aboveThresholdWithoutDecision.length, 'danger') },
            { label: tx.labels.hanhDongDangMo, value: r.actionsOpen, icon: <ToolOutlined /> },
            { label: tx.labels.hanhDongQuaHan, value: r.actionsOverdue, icon: <ClockCircleOutlined />, tone: toneIf(r.actionsOverdue, 'danger') },
            { label: tx.labels.choXacMinh, value: r.actionsAwaitingVerification, icon: <AuditOutlined />, tone: toneIf(r.actionsAwaitingVerification, 'warning') },
            {
              label: tx.labels.chiPhiUocTinhThucTe, icon: <DollarOutlined />, tone: 'accent',
              value: r.costs.length === 0 ? '—' : r.costs.map((c) => formatAmount(c.actual, c.currencyCode)).join('; '),
              hint: r.costs.length === 0 ? undefined : r.costs.map((c) => formatAmount(c.estimated, c.currencyCode)).join('; '),
            },
          ]} />
          {urgent > 0 && (
            <ReportSection title={tx.reportKit.priority}>
              <Row gutter={[16, 16]}>
                {r.aboveThresholdWithoutDecision.length > 0 && <Col xs={24} xl={12}><RiskList title={tx.labels.vuotNguongChuaCoQuyetDinh} rows={r.aboveThresholdWithoutDecision} /></Col>}
                {r.reviewsDue.length > 0 && <Col xs={24} xl={12}><RiskList title={tx.labels.denHanRaSoat} rows={r.reviewsDue} /></Col>}
              </Row>
            </ReportSection>
          )}
          <ReportSection title={tx.reportKit.analysis}>
            <Row gutter={[16, 16]}>
              <Col xs={24} xl={12}>
                <ChartCard title={tx.charts.actionPipeline}>
                  <BarList sort={false} items={[
                    { key: 'open', label: tx.labels.hanhDongDangMo, value: r.actionsOpen },
                    { key: 'overdue', label: tx.labels.hanhDongQuaHan, value: r.actionsOverdue },
                    { key: 'verify', label: tx.labels.choXacMinh, value: r.actionsAwaitingVerification },
                    { key: 'closed', label: tx.labels.daDong, value: r.actionsClosed },
                  ]} />
                </ChartCard>
              </Col>
              <Col xs={24} xl={12}><CountTable title={tx.labels.ruiRoTheoMuc} rows={r.risksByLevel} /></Col>
              <Col xs={24} xl={12}><CountTable title={tx.labels.ruiRoTheoTrangThai} rows={r.risksByStatus} status /></Col>
              <Col xs={24} xl={12}><CountTable title={tx.labels.suCoTheoTrangThai} rows={r.incidentsByStatus} status /></Col>
            </Row>
          </ReportSection>
        </>
      )}
    </ReportShell>
  );
}
