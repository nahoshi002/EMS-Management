import { useQuery } from '@tanstack/react-query';
import { AlertOutlined, CheckCircleOutlined, ClockCircleOutlined, CustomerServiceOutlined, FieldTimeOutlined, InboxOutlined, SmileOutlined } from '@ant-design/icons';
import { Alert, Button, Card, Col, Descriptions, Form, Input, InputNumber, Row, Select, Space } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { ReportFileButtons } from '@/shared/PageParts';
import { KpiGrid, PeriodFilter, ReportSection, ReportShell, toneIf } from '@/shared/reportKit';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { DEFAULT_SLA_CALENDAR, summarizeSlaCalendar, parseSlaCalendar, PAUSABLE_STATUSES, pauseStatesProps, serializeSlaCalendar, SlaCalendarField, validateSlaCalendar } from './SlaCalendarField';
import { BarList, ChartCard, countItems } from '@/shared/charts';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { RatioStat, SegmentedBar } from '@/shared/chartForms';
import { tx } from '@/i18n';

type PolicyView = Schemas['SlaPolicyViewDto'];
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
    { invalidate: [['slaPolicy'], ['approval']], success: tx.common.submitted },
  );
  const manage = can(P.slaPolicy.manage);
  const current = editing !== 'new' ? editing?.policy : undefined;
  return (
    <Card title={tx.cs.slaPolicies}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable<PolicyView> toolbar="full" onReload={() => void q.refetch()} onCreate={manage ? () => setEditing('new') : undefined}
        rowKey={(r) => r.policy.id} loading={q.isFetching} dataSource={q.data ?? []} columns={[
        { title: tx.common.code, render: (_, r) => `${r.policy.code} v${r.policy.versionNumber}` },
        { title: tx.cs.responseMinutes, width: 150, render: (_, r) => r.policy.responseMinutes },
        { title: tx.cs.resolutionMinutes, width: 160, render: (_, r) => r.policy.resolutionMinutes },
        { title: tx.cs.pauseStates, render: (_, r) => <Space size={4} wrap>{pauseList(r.policy.pauseStates).map((s) => <StatusTag key={s} status={s} />)}</Space> },
        { title: tx.common.status, width: 120, render: (_, r) => <StatusTag status={r.status} /> },
        { title: tx.labels.duyetLuc, width: 150, render: (_, r) => formatDateTime(r.approvedAt) },
        {
          title: '', width: 170, render: (_, r) => r.status === 'Draft' && (
            <Space>
              {manage && <Button size="small" onClick={() => setEditing(r)}>{tx.common.edit}</Button>}
              {can(P.slaPolicy.submit) && <SubmitButton resourceType="SLA_Policy" onConfirm={() => submit.mutate(r)} />}
            </Space>
          ),
        },
      ]} />
      <FormModal<Schemas['SaveSlaPolicyRequest']> open={editing !== null} width={900} title={current ? tx.common.edit : tx.common.create}
        extra={<Alert type="info" showIcon style={{ marginBottom: 12 }} message={tx.labels.suaChinhSachDangHieuLuc} />}
        initialValues={current ?? { calendarDefinition: serializeSlaCalendar(DEFAULT_SLA_CALENDAR), pauseStates: '["Waiting_Info"]' }}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/SLA_Policy'))).find((y) => y.policy.id === current.id)?.policy;
            if (!x) throw new Error(tx.common.notFound);
            return { values: x, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'responseMinutes', label: tx.cs.responseMinutes },
            { name: 'resolutionMinutes', label: tx.cs.resolutionMinutes },
            { name: 'calendarDefinition', label: tx.cs.calendar, format: summarizeSlaCalendar },
            { name: 'pauseStates', label: tx.cs.pauseStates, format: (v) => pauseList(String(v ?? '[]')).map((s) => tx.status[s] ?? s).join(', ') || '—' },
          ],
        } : undefined}
        onSubmit={(v, rv) => current
          ? unwrap(api.PATCH('/api/v1/SLA_Policy/{id}', { params: { path: { id: current.id } }, body: v, headers: ifMatch(rv ?? current.rowVersion) }))
          : unwrap(api.POST('/api/v1/SLA_Policy', { body: v }))}
        invalidate={[['slaPolicy']]} onClose={() => setEditing(null)}>
        <Form.Item name="code" label={tx.common.code} rules={required}><Input disabled={current !== undefined} /></Form.Item>
        <Space>
          <Form.Item name="responseMinutes" label={tx.cs.responseMinutes} rules={required}><InputNumber min={1} /></Form.Item>
          <Form.Item name="resolutionMinutes" label={tx.cs.resolutionMinutes} rules={required}><InputNumber min={1} /></Form.Item>
        </Space>
        {/* validateStatus="": lỗi chỉ tô đỏ khung giờ sai (SlaCalendarField tự đặt status), không tô mọi ô – lỗi UI 2026-11-22 */}
        <Form.Item name="calendarDefinition" label={tx.cs.calendar} rules={[...required, calendarRule]} extra={tx.cs.calendarHint} validateStatus="">
          <SlaCalendarField />
        </Form.Item>
        <Form.Item name="pauseStates" label={tx.cs.pauseStates} rules={required} extra={tx.cs.pauseStatesHint} {...pauseStatesProps}>
          <Select mode="multiple" options={statusOptions([...PAUSABLE_STATUSES])} />
        </Form.Item>
      </FormModal>
    </Card>
  );
}

/**
 * API-CASE report, FR-CASE-008 – báo cáo TUÂN THỦ SLA khiếu nại. Thứ tự: chỉ số (quá hạn đang mở tô đỏ, vi phạm phản hồi tô vàng)
 * → tỉ lệ đúng hạn SLA + số vi phạm → nguyên nhân/loại (xếp hạng) → ưu tiên/trạng thái → phân bố mức hài lòng (giữ thứ tự 1–5)
 * → các chỉ số phụ (bảng mô tả gọn cuối trang).
 */
export function CaseReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs()]);
  const q = useQuery({
    queryKey: ['case', 'report', range[0].valueOf(), range[1].valueOf()],
    queryFn: () => unwrap(api.GET('/api/v1/Case/Report', { params: { query: { From: toDateOnly(range[0])!, To: toDateOnly(range[1])! } } })),
  });
  const r = q.data;
  const minutes = (v: number | null) => (v === null ? '—' : tx.misc.minutes(Math.round(v)));
  return (
    <ReportShell icon={<CustomerServiceOutlined />} title={tx.cs.report} description={tx.reportKit.desc.case} error={q.error}
      filters={<PeriodFilter value={range} onChange={setRange} />}
      actions={<ReportFileButtons path="/api/v1/Case/Report" params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} name="bao-cao-khieu-nai" />}
      footer={r && `${tx.labels.coSoTinh}: ${r.basis} · ${tx.shared.generatedAt(formatDateTime(r.generatedAt))}`}>
      {r && (
        <>
          <KpiGrid items={[
            { label: tx.labels.tiepNhan, value: r.received, icon: <InboxOutlined /> },
            { label: tx.labels.daDong, value: r.closed, icon: <CheckCircleOutlined />, tone: 'good' },
            { label: tx.labels.quaHanDangMo, value: r.openOverdueNow, icon: <AlertOutlined />, tone: toneIf(r.openOverdueNow, 'danger') },
            { label: tx.labels.viPhamHanPhanHoi, value: r.responseBreached, icon: <ClockCircleOutlined />, tone: toneIf(r.responseBreached, 'warning') },
            { label: tx.labels.tbPhanHoi, value: minutes(r.averageResponseMinutes), icon: <FieldTimeOutlined /> },
            { label: tx.labels.mucHaiLongTb, value: r.averageSatisfaction === null ? '—' : r.averageSatisfaction.toFixed(2), icon: <SmileOutlined />, tone: 'accent' },
          ]} />
          <ReportSection title={tx.reportKit.analysis}>
            <Row gutter={[16, 16]}>
              <Col xs={24} xl={12}>
                <ChartCard title={tx.charts.slaTitle}>
                  {/* Vi phạm phản hồi tính trên hồ sơ tiếp nhận trong kỳ có chính sách SLA (CaseReport: withSla). */}
                  <RatioStat label={tx.charts.responseOnTime} part={r.received - r.withoutSlaPolicy - r.responseBreached} total={r.received - r.withoutSlaPolicy} warnBelow={0.9} />
                  <div style={{ height: 12 }} />
                  {/* Vi phạm hạn giải quyết tính cả hồ sơ còn mở – không chia cho số đã đóng; hiện số đếm. */}
                  <BarList sort={false} items={[
                    { key: 'response', label: tx.labels.viPhamHanPhanHoi, value: r.responseBreached },
                    { key: 'resolution', label: tx.labels.viPhamHanGiaiQuyet, value: r.resolutionBreachedByUnit },
                    { key: 'overdue', label: tx.labels.quaHanDangMo, value: r.openOverdueNow },
                  ]} />
                </ChartCard>
              </Col>
              <Col xs={24} xl={12}><ChartCard title={tx.cs.causeCategory}><BarList items={countItems(r.byCause)} /></ChartCard></Col>
              <Col xs={24} xl={12}><ChartCard title={tx.cs.type}><BarList items={countItems(r.byType)} /></ChartCard></Col>
              <Col xs={24} xl={12}><ChartCard title={tx.cs.priority}><SegmentedBar items={countItems(r.byPriority)} /></ChartCard></Col>
              <Col xs={24} xl={12}><ChartCard title={tx.common.status}><SegmentedBar items={countItems(r.byStatus)} /></ChartCard></Col>
              <Col xs={24} xl={12}>
                <ChartCard title={tx.cs.satisfaction}>
                  <BarList sort={false} items={countItems([...r.satisfactionDistribution].sort((a, b) => a.key.localeCompare(b.key)), (key) => tx.charts.score(key))} />
                </ChartCard>
              </Col>
            </Row>
          </ReportSection>
          <ReportSection title={tx.reportKit.detail}>
            <Descriptions size="small" bordered column={{ xs: 1, md: 2, xl: 3 }} style={{ background: 'var(--ems-bg-container)', borderRadius: 12 }}>
              <Descriptions.Item label={tx.labels.moLai}>{r.reopened}</Descriptions.Item>
              <Descriptions.Item label={tx.labels.tbGiaiQuyet}>{minutes(r.averageResolutionMinutes)}</Descriptions.Item>
              <Descriptions.Item label={tx.labels.viPhamHanGiaiQuyet}>{r.resolutionBreachedByUnit}</Descriptions.Item>
              <Descriptions.Item label={tx.labels.choNguoiGui}>{tx.misc.casesWaiting(r.casesWithWaiting, r.waitingForRequesterMinutes)}</Descriptions.Item>
              <Descriptions.Item label={tx.labels.khongCoSla}>{r.withoutSlaPolicy}</Descriptions.Item>
            </Descriptions>
          </ReportSection>
        </>
      )}
    </ReportShell>
  );
}
