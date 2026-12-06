import {
  AccountBookOutlined, AlertOutlined, ApartmentOutlined, CalendarOutlined, DollarOutlined, DownloadOutlined, FileExclamationOutlined, SwapOutlined,
  TeamOutlined, ToolOutlined, UserAddOutlined, WalletOutlined,
} from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Button, Col, Empty, Row, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, downloadFile, unwrap } from '@/api/client';
import { BarList, ChartCard, GroupedColumns, SeriesLegend, StackedMeter } from '@/shared/charts';
import { DivergingBars, SegmentedBar, StackedBars } from '@/shared/chartForms';
import { dayjs, formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { DepartmentSelect } from '@/shared/pickers';
import { ResourceSelect } from '@/shared/ResourceSelect';
import { ReportFileButtons } from '@/shared/PageParts';
import { KpiGrid, PeriodFilter, ReportSection, ReportShell, toneIf } from '@/shared/reportKit';
import { StatusTag } from '@/shared/StatusTag';
import { ClientTable } from '@/shared/ClientTable';
import { tx } from '@/i18n';

/**
 * Báo cáo quản trị dạng biểu đồ (ui-gaps 2026-11-22; khung chung 2026-12-06 – shared/reportKit):
 * API-HR-06 nhân sự theo đơn vị, API-FIN-06 ngân sách so với thực hiện (FR-FIN-008), API-AST-06 thiết bị.
 */
const r = tx.reports;
const k = tx.reportKit;
const top = <T,>(rows: T[], value: (x: T) => number, n = 8) => [...rows].sort((a, b) => value(b) - value(a)).slice(0, n);

/**
 * API-HR-06 – báo cáo CƠ CẤU + BIẾN ĐỘNG. Thứ tự: chỉ số → hồ sơ thiếu thông tin (việc cần làm của Nhân sự) →
 * xếp hạng quân số theo đơn vị (thanh ngang) → vào/ra theo đơn vị (cột nhóm hai chuỗi).
 */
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
  const name = (x: { code: string | null; name: string | null }) => [x.code, x.name].filter(Boolean).join(' · ') || tx.shared.unknown;
  const short = (x: { code: string | null; name: string | null }) => x.code ?? x.name ?? tx.shared.unknown;
  const moving = d ? top(d.departments, (x) => x.newPrimary + x.transfersIn + x.primaryEnded + x.transfersOut) : [];
  return (
    <ReportShell icon={<TeamOutlined />} title={r.hr} description={k.desc.hr} error={q.error}
      filters={(
        <>
          <PeriodFilter value={range} onChange={setRange} />
          <div style={{ width: 260 }}><DepartmentSelect value={departmentId} onChange={setDepartmentId} /></div>
        </>
      )}
      actions={(
        <>
          <Button icon={<DownloadOutlined />} onClick={() => void downloadFile(`/api/v1/Employee/Report?From=${query.From}&To=${query.To}&Format=csv&Section=Departments`, 'bao-cao-nhan-su.csv')}>{tx.sys.downloadCsv}</Button>
          <ReportFileButtons path="/api/v1/Employee/Report" params={query} name="bao-cao-nhan-su" />
        </>
      )}>
      {d && (
        <>
          <KpiGrid items={[
            { label: r.people, value: d.totals.distinctPeople, icon: <TeamOutlined /> },
            { label: r.primary, value: d.totals.primaryAssignments, icon: <ApartmentOutlined /> },
            { label: r.concurrent, value: d.totals.concurrentAssignments, icon: <UserAddOutlined />, tone: 'accent' },
            { label: r.movements, value: d.totals.movements, icon: <SwapOutlined /> },
            { label: r.incomplete, value: d.totals.incompleteProfiles, icon: <FileExclamationOutlined />, tone: toneIf(d.totals.incompleteProfiles, 'warning') },
          ]} />
          {d.incompleteProfiles.length > 0 && (
            <ReportSection title={k.priority}>
              <ClientTable rowKey="employeeId" size="small" title={() => r.incompleteTitle} dataSource={d.incompleteProfiles} pageSize={5}
                columns={[
                  { title: tx.common.code, dataIndex: 'code', width: 120 },
                  { title: tx.common.name, dataIndex: 'name' },
                  { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
                  { title: r.missing, dataIndex: 'reasons', render: (x: string[]) => x.map((m) => <Tag key={m}>{m}</Tag>) },
                ]} />
            </ReportSection>
          )}
          <ReportSection title={k.analysis}>
            <Row gutter={[16, 16]}>
              <Col xs={24} xl={12}>
                <ChartCard title={r.headcountByUnit}>
                  <BarList items={d.departments.map((x) => ({ key: x.departmentId, label: name(x), value: x.primaryPeople }))} />
                </ChartCard>
              </Col>
              <Col xs={24} xl={12}>
                {/* Đối chiếu vào ↔ ra theo đơn vị: thanh hai chiều quanh tên đơn vị. */}
                <ChartCard title={r.movementByUnit}>
                  <DivergingBars leftName={r.left} rightName={r.joined}
                    rows={moving.map((x) => ({ key: x.departmentId, label: short(x), left: x.primaryEnded + x.transfersOut, right: x.newPrimary + x.transfersIn }))} />
                </ChartCard>
              </Col>
            </Row>
          </ReportSection>
        </>
      )}
    </ReportShell>
  );
}

/**
 * API-FIN-06, FR-FIN-008 – báo cáo KẾ HOẠCH so với THỰC HIỆN. Theo từng loại tiền: chỉ số (tổng, đã chi, cam kết, còn lại, số khoản vượt) →
 * thanh chồng đã chi + cam kết trên tổng (khoản dùng nhiều nhất trước) → bảng đầy đủ (khoản âm tô đỏ).
 */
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
    <ReportShell icon={<AccountBookOutlined />} title={r.budget} description={k.desc.budget} error={q.error}
      filters={<div style={{ width: 320 }}><ResourceSelect type="Budget" value={budgetId} onChange={setBudgetId} placeholder={r.allBudgets} /></div>}
      actions={(
        <>
          <Button icon={<DownloadOutlined />} onClick={() => void downloadFile(`/api/v1/Budget/Report?Format=csv${budgetId ? `&Budget_ID=${budgetId}` : ''}`, 'ngan-sach-thuc-hien.csv')}>{tx.sys.downloadCsv}</Button>
          <ReportFileButtons path="/api/v1/Budget/Report" params={{ Budget_ID: budgetId }} name="ngan-sach-thuc-hien" />
        </>
      )}
      footer={d && r.budgetBasis(formatDateTime(d.asOf), d.countedStatuses.join(', '))}>
      {d && rows.length === 0 && <ChartCard title={r.budget}><Empty description={tx.charts.noData} /></ChartCard>}
      {byCurrency.map((currency) => {
        const list = rows.filter((x) => x.currencyCode === currency);
        const sum = (f: (x: (typeof list)[number]) => number) => list.reduce((t, x) => t + f(x), 0);
        const total = sum((x) => x.totalAmount);
        const remaining = sum((x) => x.availableAmount);
        const over = list.filter((x) => x.availableAmount < 0).length;
        const money = (n: number) => formatAmount(n, currency);
        return (
          <ReportSection key={currency} title={r.budgetByCategory(currency)}>
            <KpiGrid items={[
              { label: r.total, value: money(total), icon: <WalletOutlined /> },
              { label: r.actual, value: money(sum((x) => x.actualAmount)), icon: <DollarOutlined /> },
              { label: r.committed, value: money(sum((x) => x.committedAmount)), icon: <CalendarOutlined />, tone: 'accent' },
              { label: k.remaining, value: money(remaining), icon: <AccountBookOutlined />, tone: remaining < 0 ? 'danger' : 'good' },
              { label: k.overspent, value: over, icon: <AlertOutlined />, tone: toneIf(over, 'danger') },
            ]} />
            <ChartCard title={r.budgetByCategory(currency)}>
              {/* Cơ cấu một tổng ngân sách: đã chi / đã cam kết / còn lại (thanh phân đoạn, giữ thứ tự). */}
              <SegmentedBar sort={false} format={(n) => formatAmount(n)} items={[
                { key: 'actual', label: r.actual, value: sum((x) => x.actualAmount) },
                { key: 'committed', label: r.committed, value: sum((x) => x.committedAmount) },
                { key: 'remaining', label: k.remaining, value: Math.max(remaining, 0) },
              ]} />
              <div style={{ borderTop: '1px solid var(--ems-border)', margin: '12px 0 8px' }} />
              <SeriesLegend names={[r.actual, r.committed]} />
              {top(list, (x) => x.actualAmount + x.committedAmount, 12).map((x) => (
                <StackedMeter key={`${x.budgetId}-${x.categoryCode}`} label={`${x.budgetCode} · ${x.categoryCode}${x.departmentName ? ` · ${x.departmentName}` : ''}`}
                  parts={[[r.actual, x.actualAmount], [r.committed, x.committedAmount]]} total={x.totalAmount} format={(n) => formatAmount(n)} />
              ))}
            </ChartCard>
          </ReportSection>
        );
      })}
      {rows.length > 0 && (
        <ReportSection title={k.detail}>
          <ClientTable rowKey={(x) => `${x.budgetId}-${x.categoryCode}`} size="small" dataSource={[...rows].sort((a, b) => a.availableAmount - b.availableAmount)} pageSize={20}
            columns={[
              { title: r.budgetCode, render: (_, x) => `${x.budgetCode} v${x.versionNumber}`, width: 140 },
              { title: tx.labels.donVi, dataIndex: 'departmentName' },
              { title: r.category, dataIndex: 'categoryCode', width: 140 },
              { title: r.period, render: (_, x) => `${formatDate(x.startDate)} – ${formatDate(x.endDate)}`, width: 200 },
              { title: r.total, dataIndex: 'totalAmount', align: 'right', render: (n: number, x) => formatAmount(n, x.currencyCode) },
              { title: r.committed, dataIndex: 'committedAmount', align: 'right', render: (n: number, x) => formatAmount(n, x.currencyCode) },
              { title: r.actual, dataIndex: 'actualAmount', align: 'right', render: (n: number, x) => formatAmount(n, x.currencyCode) },
              { title: r.available, dataIndex: 'availableAmount', align: 'right',
                render: (n: number, x) => <span style={{ color: n < 0 ? 'var(--ems-danger)' : undefined, fontWeight: n < 0 ? 600 : undefined }}>{formatAmount(n, x.currencyCode)}</span> },
            ]} />
        </ReportSection>
      )}
    </ReportShell>
  );
}

/**
 * API-AST-06 – báo cáo VẬN HÀNH thiết bị. Thứ tự: chỉ số (bảo trì quá hạn tô đỏ) → bảo trì đến hạn (quá hạn lên đầu – việc phải làm) →
 * thiết bị theo tình trạng kỹ thuật và theo đơn vị (thanh ngang) → chi phí phòng ngừa/sửa chữa thiết bị tốn nhất (cột nhóm).
 */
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
      .map(([key2, v]) => ({ key: key2, label: label(key2), value: v }));
  const unitNames = new Map((d?.statuses ?? []).map((x) => [x.departmentId ?? '', x.departmentName ?? x.departmentCode ?? tx.shared.unknown]));
  const costly = d ? top(d.costs, (x) => x.totalCost) : [];
  const techStatuses = [...new Set((d?.statuses ?? []).map((x) => x.technicalStatus))];
  const overdue = d?.maintenanceDue.filter((x) => x.overdue).length ?? 0;
  const due = d ? [...d.maintenanceDue].sort((a, b) => Number(b.overdue) - Number(a.overdue) || a.dueDate.localeCompare(b.dueDate)) : [];
  return (
    <ReportShell icon={<ToolOutlined />} title={r.equipment} description={k.desc.equipment} error={q.error}
      filters={(
        <>
          <PeriodFilter value={range} onChange={setRange} />
          <div style={{ width: 260 }}><DepartmentSelect value={departmentId} onChange={setDepartmentId} /></div>
        </>
      )}
      actions={<ReportFileButtons path="/api/v1/Equipment/Report" params={query} name="bao-cao-thiet-bi" />}>
      {d && (
        <>
          <KpiGrid items={[
            { label: r.totalEquipment, value: d.totalEquipment, icon: <ToolOutlined /> },
            { label: r.maintenanceDue, value: d.maintenanceDue.length, icon: <CalendarOutlined />, tone: toneIf(d.maintenanceDue.length, 'warning') },
            { label: tx.views.Overdue, value: overdue, icon: <AlertOutlined />, tone: toneIf(overdue, 'danger') },
            { label: r.maintenanceCost, value: formatAmount(d.costs.reduce((t, x) => t + x.totalCost, 0)), icon: <DollarOutlined />, tone: 'accent' },
          ]} />
          {due.length > 0 && (
            <ReportSection title={k.priority}>
              <ClientTable rowKey="requestId" size="small" title={() => r.maintenanceDueTitle(formatDate(d.dueBefore))} dataSource={due} pageSize={10}
                columns={[
                  { title: tx.common.code, dataIndex: 'equipmentCode', width: 140 },
                  { title: tx.common.name, dataIndex: 'equipmentName' },
                  { title: r.dueDate, dataIndex: 'dueDate', width: 130, render: formatDate },
                  { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
                  { title: '', dataIndex: 'overdue', width: 110, render: (o: boolean) => (o ? <Tag color="red">{tx.views.Overdue}</Tag> : null) },
                ]} />
            </ReportSection>
          )}
          <ReportSection title={k.analysis}>
            <Row gutter={[16, 16]}>
              {/* Cơ cấu tình trạng (một tổng) và so sánh các đơn vị theo tình trạng (nhiều tổng, thanh chồng). */}
              <Col xs={24} xl={10}><ChartCard title={r.byTechnical}><SegmentedBar items={sumBy((x) => x.technicalStatus, (s) => tx.status[s as keyof typeof tx.status] ?? s)} /></ChartCard></Col>
              <Col xs={24} xl={14}>
                <ChartCard title={r.byUnit}>
                  <StackedBars series={techStatuses.map((s) => tx.status[s as keyof typeof tx.status] ?? s)}
                    rows={[...unitNames.keys()].map((u) => ({ key: u || 'none', label: unitNames.get(u) ?? tx.shared.unknown,
                      values: techStatuses.map((s) => (d.statuses ?? []).filter((x) => (x.departmentId ?? '') === u && x.technicalStatus === s).reduce((t, x) => t + x.count, 0)) }))} />
                </ChartCard>
              </Col>
              <Col xs={24}>
                <ChartCard title={r.costTop}>
                  {costly.length === 0
                    ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={tx.charts.noData} />
                    : <GroupedColumns categories={costly.map((x) => x.equipmentCode)} format={(n) => formatAmount(n)}
                        series={[{ name: r.preventive, values: costly.map((x) => x.preventiveCost) }, { name: r.breakdown, values: costly.map((x) => x.breakdownCost) }]} />}
                </ChartCard>
              </Col>
            </Row>
          </ReportSection>
        </>
      )}
    </ReportShell>
  );
}
