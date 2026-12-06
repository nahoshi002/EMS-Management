import { useQuery } from '@tanstack/react-query';
import { Alert, Card, Checkbox, Col, DatePicker, Descriptions, Row, Select, Space } from 'antd';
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
import { CareTasksTable } from './CustomerTabs';
import { BarList, ChartCard, RateMeter } from '@/shared/charts';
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

/** API-CRM-11, FR-CRM-005: báo cáo khách hàng theo kỳ. */
export function CrmReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs()]);
  const q = useQuery({
    queryKey: ['customer', 'report', range[0].valueOf(), range[1].valueOf()],
    queryFn: () => unwrap(api.GET('/api/v1/Customer/Report', { params: { query: { From: toDateOnly(range[0])!, To: toDateOnly(range[1])! } } })),
  });
  const r = q.data;
  const dict = (o: Record<string, number> | undefined, label?: Record<string, string>) =>
    Object.entries(o ?? {}).map(([k, v]) => ({ key: k, name: label?.[k] ?? k, value: v }));
  return (
    <Card title={tx.crm.report}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false}
            onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
        </div>
        <div className="ems-toolbar-actions">
          <ReportFileButtons path="/api/v1/Customer/Report" params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} name="bao-cao-khach-hang" />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={tx.labels.coSoTinh}>{r.customerBasis} ({r.customersInBasis})</Descriptions.Item>
            <Descriptions.Item label={tx.labels.khachHangMoi}>{r.newCustomers}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.dangHoatDong}>{r.activeCustomers}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.giuChan}>{r.retainedCustomers}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.coHoiMo}>{r.openOpportunities} · {formatAmount(r.openExpectedAmount)}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.giaTriCoTrongSo}>{formatAmount(r.weightedExpectedAmount)}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.thang}>{r.wonOpportunities} · {formatAmount(r.wonExpectedAmount)}</Descriptions.Item>
            <Descriptions.Item label="Thua">{r.lostOpportunities}</Descriptions.Item>
            <Descriptions.Item label={tx.crm.interactions}>{r.interactions}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.lichChamSocDenHan}>{r.careTasksDue}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.hoanThanhDungHan}>{r.careTasksDoneOnTime}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.quaHan}>{r.careTasksOverdue}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.daThuFin} span={3}>
              {r.collectedFromFinance === null ? '—' : r.collectedFromFinance.map((a) => formatAmount(a.amount, a.currencyCode)).join('; ')}
            </Descriptions.Item>
          </Descriptions>
          {r.amountNote && <Alert type="info" showIcon message={r.amountNote} />}
          <Row gutter={[12, 12]}>
            <Col xs={24} lg={12}>
              <ChartCard title={tx.charts.rates}>
                <RateMeter label={tx.charts.careOnTime} part={r.careTasksDoneOnTime} total={r.careTasksDue} warnBelow={0.8} />
                <RateMeter label={tx.charts.winRate} part={r.wonOpportunities} total={r.wonOpportunities + r.lostOpportunities} />
                <RateMeter label={tx.charts.surveyResponse} part={r.surveys.answered} total={r.surveys.invited} />
              </ChartCard>
            </Col>
            <Col xs={24} lg={12}><ChartCard title={tx.crm.stage}><BarList items={dict(r.opportunitiesByStage).map((x) => ({ key: x.key, label: x.name, value: x.value }))} /></ChartCard></Col>
            <Col xs={24} lg={12}><ChartCard title={tx.crm.interactionType}><BarList items={dict(r.interactionsByType, tx.crm.interactionTypes).map((x) => ({ key: x.key, label: x.name, value: x.value }))} /></ChartCard></Col>
            <Col xs={24} lg={12}>
              <ChartCard title={`${tx.crm.programs.survey.score} · ${tx.crm.programs.survey.average}: ${r.surveys.averageScore ?? '—'}`}>
                <BarList sort={false} items={dict(r.surveys.byScore).sort((a, b) => a.key.localeCompare(b.key)).map((x) => ({ key: x.key, label: tx.charts.score(x.key), value: x.value }))} />
              </ChartCard>
            </Col>
          </Row>
          <div style={{ color: 'var(--ems-text-secondary)' }}>{tx.shared.generatedAt(formatDateTime(r.generatedAt))}</div>
        </Space>
      )}
    </Card>
  );
}
