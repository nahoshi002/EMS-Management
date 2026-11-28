import { useQuery } from '@tanstack/react-query';
import { Alert, Card, Col, DatePicker, Descriptions, Row, Space, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { DepartmentSelect } from '@/shared/pickers';
import { BarList, ChartCard, RateMeter } from '@/shared/charts';
import { ReportFileButtons } from '@/shared/PageParts';

const t = vi.document;
type Count = Schemas['DocumentReportCountDto'];

/** Phân bố theo nhóm: thanh ngang xếp hạng, số ghi trực tiếp (ui-gaps 2026-11-22: báo cáo dạng biểu đồ). */
function CountTable({ title, rows, label }: { title: string; rows: Count[]; label?: (name: string) => string }) {
  return (
    <ChartCard title={title}>
      <BarList items={rows.map((r) => ({ key: r.name, label: label?.(r.name) ?? r.name, value: r.count }))} />
    </ChartCard>
  );
}

/** API-DOC-06: báo cáo văn bản theo kỳ (ngày văn bản) trong phạm vi quyền báo cáo. */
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
  return (
    <Card title={t.report}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <DatePicker.RangePicker format="DD/MM/YYYY" allowClear={false} value={range} onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
          <div style={{ width: 280 }}><DepartmentSelect value={department} onChange={setDepartment} /></div>
        </div>
        <div className="ems-toolbar-actions">
          <ReportFileButtons path="/api/v1/Document/Report" name="bao-cao-van-ban"
            params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]), Department_ID: department }} />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && (
        <Space direction="vertical" style={{ width: '100%' }} size="middle">
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={t.reportTotal}>{r.total}{r.unclassified > 0 && ` (${t.unclassified}: ${r.unclassified})`}</Descriptions.Item>
            <Descriptions.Item label={t.retentionDue}>{r.retentionDue}</Descriptions.Item>
            <Descriptions.Item label={t.reportAssignments}>{`${r.assignments} · ${t.reportDone(r.assignmentsDone, r.assignmentsDoneOnTime)} · ${t.overdue}: ${r.assignmentsOverdue}`}</Descriptions.Item>
            <Descriptions.Item label={t.reportReads}>{t.reportReadsValue(r.readersConfirmed, r.readersRequired, r.readRequirements)}</Descriptions.Item>
          </Descriptions>
          <Alert type="info" showIcon message={r.basis} description={t.autoArchiveHint} />
          <Row gutter={[16, 16]}>
            <Col xs={24}>
              <ChartCard title={vi.charts.completion}>
                <RateMeter label={vi.charts.assignmentsDone} part={r.assignmentsDone} total={r.assignments} />
                <RateMeter label={vi.charts.assignmentsOnTime} part={r.assignmentsDoneOnTime} total={r.assignmentsDone} warnBelow={0.9} />
                <RateMeter label={vi.charts.readsConfirmed} part={r.readersConfirmed} total={r.readersRequired} />
              </ChartCard>
            </Col>
            <Col xs={24} lg={12}><CountTable title={t.department} rows={r.byDepartment} /></Col>
            <Col xs={24} lg={12}><CountTable title={t.type} rows={r.byType} /></Col>
            <Col xs={24} md={8}><CountTable title={t.direction} rows={r.byDirection} label={(v) => t.directions[v] ?? v} /></Col>
            <Col xs={24} md={8}><CountTable title={t.statusLabel} rows={r.byStatus} label={(v) => (vi.status as Record<string, string>)[v] ?? v} /></Col>
            <Col xs={24} md={8}><CountTable title={t.urgency} rows={r.byUrgency} label={(v) => t.urgencies[v] ?? v} /></Col>
          </Row>
          <Typography.Text type="secondary">{formatDateTime(r.generatedAt)}</Typography.Text>
        </Space>
      )}
    </Card>
  );
}
