import { useQuery } from '@tanstack/react-query';
import { Alert, Card, Col, DatePicker, Empty, Row, Space, Statistic, Table, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, downloadFile, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { BarList, ChartCard, GroupedColumns, SeriesLegend, StackedMeter } from '@/shared/charts';
import { dayjs, formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { DepartmentSelect } from '@/shared/pickers';
import { ResourceSelect } from '@/shared/ResourceSelect';
import { ReportFileButtons } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';

/**
 * Báo cáo quản trị dạng biểu đồ (ui-gaps 2026-11-22) – dùng các API báo cáo đã có nhưng chưa có màn hình:
 * API-HR-06 nhân sự theo đơn vị, API-FIN-06 ngân sách so với thực hiện (FR-FIN-008), API-AST-06 thiết bị.
 */
const r = vi.reports;
const top = <T,>(rows: T[], value: (x: T) => number, n = 8) => [...rows].sort((a, b) => value(b) - value(a)).slice(0, n);

function Kpis({ items }: { items: [string, number | string][] }) {
  return (
    <Row gutter={[12, 12]}>
      {items.map(([title, value]) => (
        <Col key={title} xs={12} md={6} xl={4}>
          <Card size="small"><Statistic title={title} value={value} /></Card>
        </Col>
      ))}
    </Row>
  );
}

/** API-HR-06: cơ cấu nhân sự theo đơn vị và biến động trong kỳ. */
export function HrReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs()]);
  const [departmentId, setDepartmentId] = useState<string | null>(null);
  const query = { From: toDateOnly(range[0])!, To: toDateOnly(range[1])!, ...(departmentId ? { Department_ID: departmentId } : {}) };
  const q = useQuery({
    queryKey: ['hr', 'report', query],
    queryFn: () => unwrap(api.GET('/api/v1/Employee/Report', { params: { query } })),
  });
  const d = q.data;
  // Nhiều đơn vị có thể trùng tên → nhãn kèm mã; cột dùng mã cho gọn.
  const name = (x: { code: string | null; name: string | null }) => [x.code, x.name].filter(Boolean).join(' · ') || vi.shared.unknown;
  const short = (x: { code: string | null; name: string | null }) => x.code ?? x.name ?? vi.shared.unknown;
  const moving = d ? top(d.departments, (x) => x.newPrimary + x.transfersIn + x.primaryEnded + x.transfersOut) : [];
  return (
    <Card title={r.hr} extra={<a onClick={() => void downloadFile(`/api/v1/Employee/Report?From=${query.From}&To=${query.To}&Format=csv&Section=Departments`, 'bao-cao-nhan-su.csv')}>{vi.sys.downloadCsv}</a>}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          {vi.shared.period}
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
          <div style={{ width: 260 }}><DepartmentSelect value={departmentId} onChange={setDepartmentId} /></div>
        </div>
        <div className="ems-toolbar-actions">
          <ReportFileButtons path="/api/v1/Employee/Report" params={query} name="bao-cao-nhan-su" />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Kpis items={[
            [r.people, d.totals.distinctPeople], [r.primary, d.totals.primaryAssignments], [r.concurrent, d.totals.concurrentAssignments],
            [r.movements, d.totals.movements], [r.incomplete, d.totals.incompleteProfiles],
          ]} />
          <Row gutter={[12, 12]}>
            <Col xs={24} lg={12}>
              <ChartCard title={r.headcountByUnit}>
                <BarList items={d.departments.map((x) => ({ key: x.departmentId, label: name(x), value: x.primaryPeople }))} />
              </ChartCard>
            </Col>
            <Col xs={24} lg={12}>
              <ChartCard title={r.movementByUnit}>
                {moving.every((x) => x.newPrimary + x.transfersIn + x.primaryEnded + x.transfersOut === 0)
                  ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={vi.charts.noData} />
                  : <GroupedColumns categories={moving.map(short)}
                      series={[{ name: r.joined, values: moving.map((x) => x.newPrimary + x.transfersIn) }, { name: r.left, values: moving.map((x) => x.primaryEnded + x.transfersOut) }]} />}
              </ChartCard>
            </Col>
          </Row>
          {d.incompleteProfiles.length > 0 && (
            <Table rowKey="employeeId" size="small" title={() => r.incompleteTitle} dataSource={d.incompleteProfiles} pagination={{ pageSize: 10, hideOnSinglePage: true }}
              columns={[
                { title: vi.common.code, dataIndex: 'code', width: 120 },
                { title: vi.common.name, dataIndex: 'name' },
                { title: vi.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
                { title: r.missing, dataIndex: 'reasons', render: (x: string[]) => x.map((m) => <Tag key={m}>{m}</Tag>) },
              ]} />
          )}
        </Space>
      )}
    </Card>
  );
}

/** API-FIN-06, FR-FIN-008: ngân sách so với thực hiện theo khoản mục – đã chi + đã cam kết trên tổng. */
export function BudgetReportPage() {
  const [budgetId, setBudgetId] = useState<string | null>(null);
  const q = useQuery({
    queryKey: ['budget', 'report', budgetId],
    queryFn: () => unwrap(api.GET('/api/v1/Budget/Report', { params: { query: budgetId ? { Budget_ID: budgetId } : {} } })),
  });
  const d = q.data;
  const rows = d?.rows ?? [];
  const byCurrency = [...new Set(rows.map((x) => x.currencyCode))];
  return (
    <Card title={r.budget} extra={<a onClick={() => void downloadFile(`/api/v1/Budget/Report?Format=csv${budgetId ? `&Budget_ID=${budgetId}` : ''}`, 'ngan-sach-thuc-hien.csv')}>{vi.sys.downloadCsv}</a>}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <div style={{ width: 320 }}><ResourceSelect type="Budget" value={budgetId} onChange={setBudgetId} placeholder={r.allBudgets} /></div>
        </div>
        <div className="ems-toolbar-actions">
          <ReportFileButtons path="/api/v1/Budget/Report" params={{ Budget_ID: budgetId }} name="ngan-sach-thuc-hien" />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Alert type="info" showIcon message={r.budgetBasis(formatDateTime(d.asOf), d.countedStatuses.join(', '))} />
          {rows.length === 0 && <Empty description={vi.charts.noData} />}
          {byCurrency.map((currency) => {
            const list = rows.filter((x) => x.currencyCode === currency);
            const sum = (f: (x: (typeof list)[number]) => number) => list.reduce((t, x) => t + f(x), 0);
            return (
              <ChartCard key={currency} title={r.budgetByCategory(currency)}>
                <StackedMeter label={r.allCategories} parts={[[r.actual, sum((x) => x.actualAmount)], [r.committed, sum((x) => x.committedAmount)]]}
                  total={sum((x) => x.totalAmount)} format={(n) => formatAmount(n)} />
                <div style={{ borderTop: '1px solid rgba(5,5,5,0.06)', margin: '8px 0' }} />
                <SeriesLegend names={[r.actual, r.committed]} />
                {top(list, (x) => x.actualAmount + x.committedAmount, 12).map((x) => (
                  <StackedMeter key={`${x.budgetId}-${x.categoryCode}`} label={`${x.budgetCode} · ${x.categoryCode}${x.departmentName ? ` · ${x.departmentName}` : ''}`}
                    parts={[[r.actual, x.actualAmount], [r.committed, x.committedAmount]]} total={x.totalAmount} format={(n) => formatAmount(n)} />
                ))}
              </ChartCard>
            );
          })}
          <Table rowKey={(x) => `${x.budgetId}-${x.categoryCode}`} size="small" dataSource={rows} pagination={{ pageSize: 20, hideOnSinglePage: true }}
            columns={[
              { title: r.budgetCode, render: (_, x) => `${x.budgetCode} v${x.versionNumber}`, width: 140 },
              { title: vi.labels.donVi, dataIndex: 'departmentName' },
              { title: r.category, dataIndex: 'categoryCode', width: 140 },
              { title: r.period, render: (_, x) => `${formatDate(x.startDate)} – ${formatDate(x.endDate)}`, width: 200 },
              { title: r.total, dataIndex: 'totalAmount', align: 'right', render: (n: number, x) => formatAmount(n, x.currencyCode) },
              { title: r.committed, dataIndex: 'committedAmount', align: 'right', render: (n: number, x) => formatAmount(n, x.currencyCode) },
              { title: r.actual, dataIndex: 'actualAmount', align: 'right', render: (n: number, x) => formatAmount(n, x.currencyCode) },
              { title: r.available, dataIndex: 'availableAmount', align: 'right',
                render: (n: number, x) => <span style={{ color: n < 0 ? '#cf1322' : undefined, fontWeight: n < 0 ? 600 : undefined }}>{formatAmount(n, x.currencyCode)}</span> },
            ]} />
        </Space>
      )}
    </Card>
  );
}

/** API-AST-06: thiết bị theo đơn vị và tình trạng, bảo trì đến hạn, chi phí bảo trì. */
export function EquipmentReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('year'), dayjs()]);
  const [departmentId, setDepartmentId] = useState<string | null>(null);
  const query = { From: toDateOnly(range[0])!, To: toDateOnly(range[1])!, ...(departmentId ? { Department_ID: departmentId } : {}) };
  const q = useQuery({
    queryKey: ['equipment', 'report', query],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment/Report', { params: { query } })),
  });
  const d = q.data;
  const sumBy = (key: (x: NonNullable<typeof d>['statuses'][number]) => string, label: (k: string) => string) =>
    Object.entries((d?.statuses ?? []).reduce<Record<string, number>>((acc, x) => ({ ...acc, [key(x)]: (acc[key(x)] ?? 0) + x.count }), {}))
      .map(([k, v]) => ({ key: k, label: label(k), value: v }));
  const unitNames = new Map((d?.statuses ?? []).map((x) => [x.departmentId ?? '', x.departmentName ?? x.departmentCode ?? vi.shared.unknown]));
  const costly = d ? top(d.costs, (x) => x.totalCost) : [];
  return (
    <Card title={r.equipment}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          {vi.shared.period}
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
          <div style={{ width: 260 }}><DepartmentSelect value={departmentId} onChange={setDepartmentId} /></div>
        </div>
        <div className="ems-toolbar-actions">
          <ReportFileButtons path="/api/v1/Equipment/Report" params={query} name="bao-cao-thiet-bi" />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Kpis items={[
            [r.totalEquipment, d.totalEquipment], [r.maintenanceDue, d.maintenanceDue.length],
            [r.maintenanceCost, formatAmount(d.costs.reduce((t, x) => t + x.totalCost, 0))],
          ]} />
          <Row gutter={[12, 12]}>
            <Col xs={24} lg={12}><ChartCard title={r.byUnit}><BarList items={sumBy((x) => x.departmentId ?? '', (k) => unitNames.get(k) ?? vi.shared.unknown)} /></ChartCard></Col>
            <Col xs={24} lg={12}><ChartCard title={r.byTechnical}><BarList items={sumBy((x) => x.technicalStatus, (k) => vi.status[k as keyof typeof vi.status] ?? k)} /></ChartCard></Col>
            <Col xs={24}>
              <ChartCard title={r.costTop}>
                {costly.length === 0
                  ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={vi.charts.noData} />
                  : <GroupedColumns categories={costly.map((x) => x.equipmentCode)} format={(n) => formatAmount(n)}
                      series={[{ name: r.preventive, values: costly.map((x) => x.preventiveCost) }, { name: r.breakdown, values: costly.map((x) => x.breakdownCost) }]} />}
              </ChartCard>
            </Col>
          </Row>
          {d.maintenanceDue.length > 0 && (
            <Table rowKey="requestId" size="small" title={() => r.maintenanceDueTitle(formatDate(d.dueBefore))} dataSource={d.maintenanceDue}
              pagination={{ pageSize: 10, hideOnSinglePage: true }}
              columns={[
                { title: vi.common.code, dataIndex: 'equipmentCode', width: 140 },
                { title: vi.common.name, dataIndex: 'equipmentName' },
                { title: r.dueDate, dataIndex: 'dueDate', width: 130, render: formatDate },
                { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
                { title: '', dataIndex: 'overdue', width: 110, render: (o: boolean) => (o ? <Tag color="red">{vi.views.Overdue}</Tag> : null) },
              ]} />
          )}
        </Space>
      )}
    </Card>
  );
}
