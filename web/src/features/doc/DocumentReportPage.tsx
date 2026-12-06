import { AlertOutlined, CheckCircleOutlined, EyeOutlined, FileTextOutlined, InboxOutlined, ScheduleOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Col, Row } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { DepartmentSelect } from '@/shared/pickers';
import { BarList, ChartCard } from '@/shared/charts';
import { RatioStat, SegmentedBar } from '@/shared/chartForms';
import { ReportFileButtons } from '@/shared/PageParts';
import { KpiGrid, PeriodFilter, ReportSection, ReportShell, toneIf } from '@/shared/reportKit';
import { tx } from '@/i18n';

const t = tx.document;
const k = tx.reportKit;
type Count = Schemas['DocumentReportCountDto'];

/** Phân bố theo nhóm: thanh ngang xếp hạng, số ghi trực tiếp (ui-gaps 2026-11-22: báo cáo dạng biểu đồ). */
function CountTable({ title, rows, label, sort = true, share = false }: { title: string; rows: Count[]; label?: (name: string) => string; sort?: boolean; share?: boolean }) {
  const items = rows.map((r) => ({ key: r.name, label: label?.(r.name) ?? r.name, value: r.count }));
  // share: danh mục ít mục, đọc như cơ cấu một tổng → thanh phân đoạn; còn lại xếp hạng → thanh ngang.
  return (
    <ChartCard title={title}>
      {share ? <SegmentedBar sort={sort} items={items} /> : <BarList sort={sort} items={items} />}
    </ChartCard>
  );
}

/**
 * API-DOC-06 – báo cáo TIẾN ĐỘ XỬ LÝ văn bản theo kỳ (ngày văn bản) trong phạm vi quyền báo cáo.
 * Thứ tự: chỉ số (việc quá hạn, đến hạn lưu trữ mang màu) → mức hoàn thành (thước tỉ lệ) → phân bố theo đơn vị/loại (xếp hạng)
 * → chiều/trạng thái/độ khẩn (danh mục ít mục).
 */
export function DocumentReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('year'), dayjs()]);
  const [department, setDepartment] = useState<string | null>(null);
  const q = useQuery({
    queryKey: ['document', 'report', toDateOnly(range[0]), toDateOnly(range[1]), department],
    queryFn: () => unwrap(api.GET('/api/v1/Document/Report', {
      params: { query: { From: toDateOnly(range[0])!, To: toDateOnly(range[1])!, ...(department ? { Department_ID: department } : {}) } },
    })),
  });
  const r = q.data;
  const readRate = r && r.readersRequired > 0 ? `${Math.round((r.readersConfirmed / r.readersRequired) * 100)}%` : '—';
  return (
    <ReportShell icon={<FileTextOutlined />} title={t.report} description={k.desc.document} error={q.error}
      filters={(
        <>
          <PeriodFilter value={range} onChange={setRange} />
          <div style={{ width: 280 }}><DepartmentSelect value={department} onChange={setDepartment} /></div>
        </>
      )}
      actions={(
        <ReportFileButtons path="/api/v1/Document/Report" name="bao-cao-van-ban"
          params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]), Department_ID: department }} />
      )}
      footer={r && `${r.basis} · ${formatDateTime(r.generatedAt)}`}>
      {r && (
        <>
          <KpiGrid items={[
            { label: t.reportTotal, value: r.total, icon: <FileTextOutlined />, hint: r.unclassified > 0 ? `${t.unclassified}: ${r.unclassified}` : undefined },
            { label: t.reportAssignments, value: r.assignments, icon: <ScheduleOutlined />, hint: t.reportDone(r.assignmentsDone, r.assignmentsDoneOnTime) },
            { label: t.overdue, value: r.assignmentsOverdue, icon: <AlertOutlined />, tone: toneIf(r.assignmentsOverdue, 'danger') },
            { label: t.reportReads, value: readRate, icon: <EyeOutlined />, hint: t.reportReadsValue(r.readersConfirmed, r.readersRequired, r.readRequirements) },
            { label: t.retentionDue, value: r.retentionDue, icon: <InboxOutlined />, tone: toneIf(r.retentionDue, 'warning') },
          ]} />
          <ReportSection title={k.analysis}>
            <Row gutter={[16, 16]}>
              <Col xs={24} xl={10}>
                <ChartCard title={tx.charts.completion}>
                  <div className="ems-ratio-grid">
                    <RatioStat label={tx.charts.assignmentsDone} part={r.assignmentsDone} total={r.assignments} />
                    <RatioStat label={tx.charts.assignmentsOnTime} part={r.assignmentsDoneOnTime} total={r.assignmentsDone} warnBelow={0.9} />
                    <RatioStat label={tx.charts.readsConfirmed} part={r.readersConfirmed} total={r.readersRequired} />
                  </div>
                  <div style={{ marginTop: 12, display: 'flex', gap: 8, alignItems: 'center', color: 'var(--ems-text-secondary)', fontSize: 12 }}>
                    <CheckCircleOutlined aria-hidden /> {t.autoArchiveHint}
                  </div>
                </ChartCard>
              </Col>
              <Col xs={24} xl={14}><CountTable title={t.department} rows={r.byDepartment} /></Col>
              <Col xs={24} xl={12}><CountTable title={t.type} rows={r.byType} /></Col>
              <Col xs={24} xl={12}><CountTable share sort={false} title={t.urgency} rows={r.byUrgency} label={(v) => t.urgencies[v] ?? v} /></Col>
              <Col xs={24} xl={12}><CountTable share title={t.direction} rows={r.byDirection} label={(v) => t.directions[v] ?? v} /></Col>
              <Col xs={24} xl={12}><CountTable share title={t.statusLabel} rows={r.byStatus} label={(v) => (tx.status as Record<string, string>)[v] ?? v} /></Col>
            </Row>
          </ReportSection>
        </>
      )}
    </ReportShell>
  );
}
