import { useQuery } from '@tanstack/react-query';
import { AlertOutlined, ContactsOutlined, HeartOutlined, RiseOutlined, TeamOutlined, TrophyOutlined, UserAddOutlined } from '@ant-design/icons';
import { Alert, Card, Checkbox, Col, DatePicker, Descriptions, Row, Select } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { dayjs, formatDateTime, toDateOnly, toIsoOffset } from '@/shared/dates';
import { useUrlFilters } from '@/shared/urlFilters';
import { formatAmount } from '@/shared/format';
import { filterOption, useCustomerOptions } from '@/shared/lookups';
import { statusOptions } from '@/shared/StatusTag';
import { ExportButton, ReportFileButtons } from '@/shared/PageParts';
import { KpiGrid, PeriodFilter, ReportSection, ReportShell, toneIf } from '@/shared/reportKit';
import { CareTasksTable } from './CustomerTabs';
import { BarList, ChartCard } from '@/shared/charts';
import { RatioStat, SegmentedBar } from '@/shared/chartForms';
import { tx } from '@/i18n';

type CareStatus = 'Open' | 'Done' | 'Cancelled';

/** UI-CRM-02, FR-CRM-003: lịch chăm sóc – lọc theo khách hàng, trạng thái, của tôi, đến hạn. */
export function CareTasksPage() {
  const { me } = useAuth();
  const customers = useCustomerOptions();
  const [customerId, setCustomerId] = useState<string>();
  const [status, setStatus] = useState<CareStatus | undefined>('Open');
  const url = useUrlFilters();
  const [mine, setMine] = useState(() => url.get('Mine') !== 'false');
  const [dueBefore, setDueBefore] = useState<Dayjs | null>(() => (url.get('Due_Before') ? dayjs(url.get('Due_Before')) : null));
  const q = useQuery({
    queryKey: ['careTask', 'list', customerId, status, mine, dueBefore?.valueOf()],
    queryFn: () => unwrap(api.GET('/api/v1/Customer_Care_Task', {
      params: {
        query: {
          ...(customerId ? { Customer_ID: customerId } : {}),
          ...(status ? { Status: status } : {}),
          ...(mine && me ? { Owner_User_ID: me.userId } : {}),
          ...(dueBefore ? { Due_Before: toIsoOffset(dueBefore.endOf('day')) } : {}),
        },
      },
    })),
  });
  return (
    <Card title={tx.crm.careTasks}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
        <Select allowClear showSearch filterOption={filterOption} placeholder={tx.crm.customers} style={{ width: 240 }} options={customers.options} value={customerId} onChange={setCustomerId} />
        <Select allowClear placeholder={tx.common.status} style={{ width: 150 }} options={statusOptions(['Open', 'Done', 'Cancelled'])} value={status} onChange={setStatus} />
        <DatePicker placeholder={`${tx.crm.dueAt} ≤`} format="DD/MM/YYYY" value={dueBefore} onChange={setDueBefore} />
        <Checkbox checked={mine} onChange={(e) => setMine(e.target.checked)}>{tx.labels.cuaToi}</Checkbox>
        </div>
        <div className="ems-toolbar-actions">
          <ExportButton type="Customer_Care_Task" params={{
            Customer_ID: customerId, Status: status, Owner_User_ID: mine && me ? me.userId : undefined,
            Due_Before: dueBefore ? toIsoOffset(dueBefore.endOf('day')) : undefined,
          }} />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <CareTasksTable rows={q.data ?? []} loading={q.isFetching} customerName={customers.name} />
    </Card>
  );
}

/**
 * API-CRM-11, FR-CRM-005 – báo cáo KINH DOANH & CHĂM SÓC khách hàng. Thứ tự: chỉ số (chăm sóc quá hạn tô vàng) → các tỉ lệ chính
 * (chăm sóc đúng hạn, tỉ lệ thắng, phản hồi khảo sát) → cơ hội theo giai đoạn / tương tác theo loại (xếp hạng) → điểm khảo sát (giữ thứ tự 1–5)
 * → chỉ số phụ cuối trang.
 */
export function CrmReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs()]);
  const q = useQuery({
    queryKey: ['customer', 'report', range[0].valueOf(), range[1].valueOf()],
    queryFn: () => unwrap(api.GET('/api/v1/Customer/Report', { params: { query: { From: toDateOnly(range[0])!, To: toDateOnly(range[1])! } } })),
  });
  const r = q.data;
  const dict = (o: Record<string, number> | undefined, label?: Record<string, string>) =>
    Object.entries(o ?? {}).map(([key, v]) => ({ key, name: label?.[key] ?? key, value: v }));
  return (
    <ReportShell icon={<ContactsOutlined />} title={tx.crm.report} description={tx.reportKit.desc.crm} error={q.error}
      filters={<PeriodFilter value={range} onChange={setRange} />}
      actions={<ReportFileButtons path="/api/v1/Customer/Report" params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} name="bao-cao-khach-hang" />}
      footer={r && `${tx.labels.coSoTinh}: ${r.customerBasis} (${r.customersInBasis}) · ${tx.shared.generatedAt(formatDateTime(r.generatedAt))}`}>
      {r && (
        <>
          <KpiGrid items={[
            { label: tx.labels.khachHangMoi, value: r.newCustomers, icon: <UserAddOutlined />, tone: 'accent' },
            { label: tx.labels.dangHoatDong, value: r.activeCustomers, icon: <TeamOutlined /> },
            { label: tx.labels.giuChan, value: r.retainedCustomers, icon: <HeartOutlined />, tone: 'good' },
            { label: tx.labels.coHoiMo, value: r.openOpportunities, icon: <RiseOutlined />, hint: formatAmount(r.openExpectedAmount) },
            { label: tx.labels.thang, value: r.wonOpportunities, icon: <TrophyOutlined />, hint: formatAmount(r.wonExpectedAmount) },
            { label: tx.labels.quaHan, value: r.careTasksOverdue, icon: <AlertOutlined />, tone: toneIf(r.careTasksOverdue, 'warning') },
          ]} />
          {r.amountNote && <Alert type="info" showIcon message={r.amountNote} />}
          <ReportSection title={tx.reportKit.analysis}>
            <Row gutter={[16, 16]}>
              <Col xs={24} xl={12}>
                <ChartCard title={tx.charts.rates}>
                  <div className="ems-ratio-grid">
                    <RatioStat label={tx.charts.careOnTime} part={r.careTasksDoneOnTime} total={r.careTasksDue} warnBelow={0.8} />
                    <RatioStat label={tx.charts.winRate} part={r.wonOpportunities} total={r.wonOpportunities + r.lostOpportunities} />
                    <RatioStat label={tx.charts.surveyResponse} part={r.surveys.answered} total={r.surveys.invited} />
                  </div>
                </ChartCard>
              </Col>
              <Col xs={24} xl={12}><ChartCard title={tx.crm.stage}><BarList items={dict(r.opportunitiesByStage).map((x) => ({ key: x.key, label: x.name, value: x.value }))} /></ChartCard></Col>
              <Col xs={24} xl={12}><ChartCard title={tx.crm.interactionType}><SegmentedBar items={dict(r.interactionsByType, tx.crm.interactionTypes).map((x) => ({ key: x.key, label: x.name, value: x.value }))} /></ChartCard></Col>
              <Col xs={24} xl={12}>
                <ChartCard title={`${tx.crm.programs.survey.score} · ${tx.crm.programs.survey.average}: ${r.surveys.averageScore ?? '—'}`}>
                  <BarList sort={false} items={dict(r.surveys.byScore).sort((a, b) => a.key.localeCompare(b.key)).map((x) => ({ key: x.key, label: tx.charts.score(x.key), value: x.value }))} />
                </ChartCard>
              </Col>
            </Row>
          </ReportSection>
          <ReportSection title={tx.reportKit.detail}>
            <Descriptions size="small" bordered column={{ xs: 1, md: 2, xl: 3 }} style={{ background: 'var(--ems-bg-container)', borderRadius: 12 }}>
              <Descriptions.Item label={tx.labels.giaTriCoTrongSo}>{formatAmount(r.weightedExpectedAmount)}</Descriptions.Item>
              <Descriptions.Item label={tx.crm.lost}>{r.lostOpportunities}</Descriptions.Item>
              <Descriptions.Item label={tx.crm.interactions}>{r.interactions}</Descriptions.Item>
              <Descriptions.Item label={tx.labels.lichChamSocDenHan}>{r.careTasksDue}</Descriptions.Item>
              <Descriptions.Item label={tx.labels.hoanThanhDungHan}>{r.careTasksDoneOnTime}</Descriptions.Item>
              <Descriptions.Item label={tx.labels.daThuFin}>
                {r.collectedFromFinance === null ? '—' : r.collectedFromFinance.map((a) => formatAmount(a.amount, a.currencyCode)).join('; ')}
              </Descriptions.Item>
            </Descriptions>
          </ReportSection>
        </>
      )}
    </ReportShell>
  );
}
