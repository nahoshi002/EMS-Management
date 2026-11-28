import { PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Col, DatePicker, Descriptions, Form, Input, InputNumber, Row, Select, Space, Table } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { ReportFileButtons } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { DEFAULT_SLA_CALENDAR, summarizeSlaCalendar, parseSlaCalendar, PAUSABLE_STATUSES, pauseStatesProps, serializeSlaCalendar, SlaCalendarField, validateSlaCalendar } from './SlaCalendarField';
import { BarList, ChartCard, countItems, RateMeter } from '@/shared/charts';
import { SubmitButton } from '@/shared/SubmitButton';

type PolicyView = Schemas['SlaPolicyViewDto'];
const required = [{ required: true, message: vi.common.required }];
const calendarRule = {
  validator: (_: unknown, v?: string) => {
    const error = validateSlaCalendar(parseSlaCalendar(v));
    return error ? Promise.reject(new Error(error)) : Promise.resolve();
  },
};
const pauseList = (raw: string) => {
  try {
    return JSON.parse(raw) as string[];
  } catch {
    return [raw];
  }
};

/** UI-CASE-02, FR-CASE-004: chính sách SLA – mỗi mã một phiên bản hiệu lực; sửa bản nháp, trình duyệt. */
export function SlaPoliciesPage() {
  const { can } = useAuth();
  const [editing, setEditing] = useState<PolicyView | 'new' | null>(null);
  const q = useQuery({ queryKey: ['slaPolicy', 'list'], queryFn: () => unwrap(api.GET('/api/v1/SLA_Policy')) });
  const submit = useApiMutation(
    (p: PolicyView) => unwrap(api.POST('/api/v1/SLA_Policy/{id}/Submit', { params: { path: { id: p.policy.id } }, headers: ifMatch(p.policy.rowVersion) })),
    { invalidate: [['slaPolicy'], ['approval']], success: vi.common.submitted },
  );
  const manage = can(P.slaPolicy.manage);
  const current = editing !== 'new' ? editing?.policy : undefined;
  return (
    <Card title={vi.cs.slaPolicies} extra={manage && <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')}>{vi.common.create}</Button>}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table<PolicyView> rowKey={(r) => r.policy.id} loading={q.isFetching} dataSource={q.data ?? []} pagination={false} columns={[
        { title: vi.common.code, render: (_, r) => `${r.policy.code} v${r.policy.versionNumber}` },
        { title: vi.cs.responseMinutes, width: 150, render: (_, r) => r.policy.responseMinutes },
        { title: vi.cs.resolutionMinutes, width: 160, render: (_, r) => r.policy.resolutionMinutes },
        { title: vi.cs.pauseStates, render: (_, r) => <Space size={4} wrap>{pauseList(r.policy.pauseStates).map((s) => <StatusTag key={s} status={s} />)}</Space> },
        { title: vi.common.status, width: 120, render: (_, r) => <StatusTag status={r.status} /> },
        { title: vi.labels.duyetLuc, width: 150, render: (_, r) => formatDateTime(r.approvedAt) },
        {
          title: '', width: 170, render: (_, r) => r.status === 'Draft' && (
            <Space>
              {manage && <Button size="small" onClick={() => setEditing(r)}>{vi.common.edit}</Button>}
              {can(P.slaPolicy.submit) && <SubmitButton resourceType="SLA_Policy" onConfirm={() => submit.mutate(r)} />}
            </Space>
          ),
        },
      ]} />
      <FormModal<Schemas['SaveSlaPolicyRequest']> open={editing !== null} width={900} title={current ? vi.common.edit : vi.common.create}
        extra={<Alert type="info" showIcon style={{ marginBottom: 12 }} message={vi.labels.suaChinhSachDangHieuLuc} />}
        initialValues={current ?? { calendarDefinition: serializeSlaCalendar(DEFAULT_SLA_CALENDAR), pauseStates: '["Waiting_Info"]' }}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/SLA_Policy'))).find((y) => y.policy.id === current.id)?.policy;
            if (!x) throw new Error(vi.common.notFound);
            return { values: x, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'responseMinutes', label: vi.cs.responseMinutes },
            { name: 'resolutionMinutes', label: vi.cs.resolutionMinutes },
            { name: 'calendarDefinition', label: vi.cs.calendar, format: summarizeSlaCalendar },
            { name: 'pauseStates', label: vi.cs.pauseStates, format: (v) => pauseList(String(v ?? '[]')).map((s) => vi.status[s] ?? s).join(', ') || '—' },
          ],
        } : undefined}
        onSubmit={(v, rv) => current
          ? unwrap(api.PATCH('/api/v1/SLA_Policy/{id}', { params: { path: { id: current.id } }, body: v, headers: ifMatch(rv ?? current.rowVersion) }))
          : unwrap(api.POST('/api/v1/SLA_Policy', { body: v }))}
        invalidate={[['slaPolicy']]} onClose={() => setEditing(null)}>
        <Form.Item name="code" label={vi.common.code} rules={required}><Input disabled={current !== undefined} /></Form.Item>
        <Space>
          <Form.Item name="responseMinutes" label={vi.cs.responseMinutes} rules={required}><InputNumber min={1} /></Form.Item>
          <Form.Item name="resolutionMinutes" label={vi.cs.resolutionMinutes} rules={required}><InputNumber min={1} /></Form.Item>
        </Space>
        {/* validateStatus="": lỗi chỉ tô đỏ khung giờ sai (SlaCalendarField tự đặt status), không tô mọi ô – lỗi UI 2026-11-22 */}
        <Form.Item name="calendarDefinition" label={vi.cs.calendar} rules={[...required, calendarRule]} extra={vi.cs.calendarHint} validateStatus="">
          <SlaCalendarField />
        </Form.Item>
        <Form.Item name="pauseStates" label={vi.cs.pauseStates} rules={required} extra={vi.cs.pauseStatesHint} {...pauseStatesProps}>
          <Select mode="multiple" options={statusOptions([...PAUSABLE_STATUSES])} />
        </Form.Item>
      </FormModal>
    </Card>
  );
}

/** API-CASE report, FR-CASE-008: tổng hợp hồ sơ, SLA, nguyên nhân, mức hài lòng theo kỳ. */
export function CaseReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs()]);
  const q = useQuery({
    queryKey: ['case', 'report', range[0].valueOf(), range[1].valueOf()],
    queryFn: () => unwrap(api.GET('/api/v1/Case/Report', { params: { query: { From: toDateOnly(range[0])!, To: toDateOnly(range[1])! } } })),
  });
  const r = q.data;
  const minutes = (v: number | null) => (v === null ? '—' : `${Math.round(v)} phút`);
  return (
    <Card title={vi.cs.report}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false}
            onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
        </div>
        <div className="ems-toolbar-actions">
          <ReportFileButtons path="/api/v1/Case/Report" params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} name="bao-cao-khieu-nai" />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={vi.labels.coSoTinh} span={3}>{r.basis}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.tiepNhan}>{r.received}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.daDong}>{r.closed}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.moLai}>{r.reopened}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.tbPhanHoi}>{minutes(r.averageResponseMinutes)}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.tbGiaiQuyet}>{minutes(r.averageResolutionMinutes)}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.quaHanDangMo}>{r.openOverdueNow}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.viPhamHanPhanHoi}>{r.responseBreached}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.viPhamHanGiaiQuyet}>{r.resolutionBreachedByUnit}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.choNguoiGui}>{r.casesWithWaiting} hồ sơ · {r.waitingForRequesterMinutes} phút</Descriptions.Item>
            <Descriptions.Item label={vi.labels.mucHaiLongTb}>{r.averageSatisfaction === null ? '—' : r.averageSatisfaction.toFixed(2)}</Descriptions.Item>
            <Descriptions.Item label={vi.labels.khongCoSla}>{r.withoutSlaPolicy}</Descriptions.Item>
          </Descriptions>
          <Row gutter={[12, 12]}>
            <Col xs={24} lg={12}>
              <ChartCard title={vi.charts.slaTitle}>
                {/* Vi phạm phản hồi tính trên hồ sơ tiếp nhận trong kỳ có chính sách SLA (CaseReport: withSla). */}
                <RateMeter label={vi.charts.responseOnTime} part={r.received - r.withoutSlaPolicy - r.responseBreached} total={r.received - r.withoutSlaPolicy} warnBelow={0.9} />
                {/* Vi phạm hạn giải quyết tính cả hồ sơ còn mở – không chia cho số đã đóng; hiện số đếm. */}
                <BarList sort={false} items={[
                  { key: 'response', label: vi.labels.viPhamHanPhanHoi, value: r.responseBreached },
                  { key: 'resolution', label: vi.labels.viPhamHanGiaiQuyet, value: r.resolutionBreachedByUnit },
                  { key: 'overdue', label: vi.labels.quaHanDangMo, value: r.openOverdueNow },
                ]} />
              </ChartCard>
            </Col>
            <Col xs={24} lg={12}><ChartCard title={vi.cs.causeCategory}><BarList items={countItems(r.byCause)} /></ChartCard></Col>
            <Col xs={24} lg={12}><ChartCard title={vi.cs.type}><BarList items={countItems(r.byType)} /></ChartCard></Col>
            <Col xs={24} lg={12}><ChartCard title={vi.cs.priority}><BarList items={countItems(r.byPriority)} /></ChartCard></Col>
            <Col xs={24} lg={12}><ChartCard title={vi.common.status}><BarList items={countItems(r.byStatus)} /></ChartCard></Col>
            <Col xs={24} lg={12}>
              <ChartCard title={vi.cs.satisfaction}>
                <BarList sort={false} items={countItems([...r.satisfactionDistribution].sort((a, b) => a.key.localeCompare(b.key)), (k) => vi.charts.score(k))} />
              </ChartCard>
            </Col>
          </Row>
          <div style={{ color: '#888' }}>{vi.shared.generatedAt(formatDateTime(r.generatedAt))}</div>
        </Space>
      )}
    </Card>
  );
}
