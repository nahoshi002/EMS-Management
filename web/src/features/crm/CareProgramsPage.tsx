import { PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Drawer, Form, Input, InputNumber, Select, Space, Table, Tabs, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { ExportButton } from '@/shared/PageParts';
import { ZaloTemplateSelect } from './CareChannels';
import { useSubmitLabel } from '@/shared/SubmitButton';

const t = vi.crm.programs;
const required = [{ required: true, message: vi.common.required }];
const TRIGGERS = ['Birthday', 'Segment_Periodic', 'Case_Closed'];
const CHANNELS = ['Email', 'Sms', 'Zalo', 'Zalo_Template', 'Care_Task'];
const OUTCOME_COLORS: Record<string, string> = { Sent: 'green', Task_Created: 'blue', Scheduled: 'default', Failed: 'red' };

type Program = Schemas['CareProgramDto'];
type Segment = Schemas['SegmentRuleViewDto'];
type ProgramForm = Omit<Schemas['SaveCareProgramRequest'], 'segmentRuleId' | 'intervalDays' | 'subject' | 'zaloTemplateId'> & {
  zaloTemplateId?: string;
  segmentRuleId?: string;
  intervalDays?: number;
  subject?: string;
};
const programValues = (p: Program): Partial<ProgramForm> => ({
  code: p.code, name: p.name, trigger: p.trigger, segmentRuleId: p.customerSegmentRuleId ?? undefined, channel: p.channel,
  subject: p.subject ?? undefined, messageTemplate: p.messageTemplate, offsetDays: p.offsetDays, intervalDays: p.intervalDays ?? undefined,
  zaloTemplateId: p.zaloTemplateId ?? undefined,
});
type SegmentForm = { code: string; name: string; segment?: string; noInteractionDays?: number; birthdayThisMonth?: boolean; hasOpenCareTask?: boolean };

const yesNo = [{ value: true, label: vi.common.yes }, { value: false, label: vi.common.no }];

/** CRM: chương trình chăm sóc tự động + nhóm khách hàng động (chốt 2026-11-14). */
export function CareProgramsPage() {
  const { can } = useAuth();
  return (
    <Card title={t.title}>
      <Tabs items={[
        { key: 'programs', label: t.programsTab, children: <ProgramsTab /> },
        { key: 'segments', label: t.segmentsTab, children: <SegmentsTab /> },
        ...(can(P.crmReport.read) ? [{ key: 'surveys', label: t.surveysTab, children: <SurveysTab /> }] : []),
      ]} />
    </Card>
  );
}

function useSegments() {
  return useQuery({ queryKey: ['careProgram', 'segments'], queryFn: () => unwrap(api.GET('/api/v1/Customer_Segment_Rule')) });
}

function ProgramsTab() {
  const { can } = useAuth();
  const submitLabel = useSubmitLabel('Care_Program'); // ADR-0010: tắt duyệt → "Xác nhận"
  const manage = can(P.careProgram.manage);
  const [editing, setEditing] = useState<Program | 'new' | null>(null);
  const [runsOf, setRunsOf] = useState<Program | null>(null);
  const [filter, setFilter] = useState('');
  const matches = <T,>(rows: T[], text: (x: T) => string) => rows.filter((x) => !filter.trim() || text(x).toLowerCase().includes(filter.trim().toLowerCase()));
  const q = useQuery({ queryKey: ['careProgram', 'list'], queryFn: () => unwrap(api.GET('/api/v1/Care_Program')) });
  const segments = useSegments();
  const segmentName = (id: string | null) => segments.data?.find((s) => s.rule.id === id)?.rule.name ?? '';
  const submit = useApiMutation((p: Program) => unwrap(api.POST('/api/v1/Care_Program/{id}/Submit', { params: { path: { id: p.id } } })),
    { invalidate: [['careProgram']], success: vi.common.submitted });
  const running = useApiMutation(({ p, on }: { p: Program; on: boolean }) => on
    ? unwrap(api.POST('/api/v1/Care_Program/{id}/Resume', { params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion) }))
    : unwrap(api.POST('/api/v1/Care_Program/{id}/Pause', { params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion) })),
  { invalidate: [['careProgram']] });
  const current = editing === 'new' ? null : editing;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Alert type="info" showIcon message={t.hint} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Space wrap>
        {manage && <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')}>{t.add}</Button>}
        <Input.Search allowClear placeholder={vi.common.search} style={{ width: 260 }} onChange={(e) => setFilter(e.target.value)} aria-label={vi.common.search} />
        <ExportButton type="Care_Program" />
      </Space>
      <Table<Program> rowKey="id" size="small" loading={q.isFetching} dataSource={matches(q.data ?? [], (p) => `${p.code} ${p.name}`)} pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: t.code, dataIndex: 'code' },
          { title: t.name, dataIndex: 'name' },
          { title: t.trigger, render: (_, p) => <>{t.triggers[p.trigger] ?? p.trigger}{p.customerSegmentRuleId && <div style={{ fontSize: 12 }}>{segmentName(p.customerSegmentRuleId)}</div>}</> },
          { title: t.channel, dataIndex: 'channel', render: (v: string) => t.channels[v] ?? v },
          { title: t.offset, render: (_, p) => `${p.offsetDays}${p.intervalDays ? ` / ${p.intervalDays}` : ''}` },
          { title: vi.common.status, dataIndex: 'status', render: (v: string) => <StatusTag status={v} /> },
          {
            title: '',
            render: (_, p) => (
              <Space wrap>
                <Button size="small" onClick={() => setRunsOf(p)}>{t.runs}</Button>
                {manage && p.status !== 'Pending_Approval' && <Button size="small" onClick={() => setEditing(p)}>{vi.common.edit}</Button>}
                {p.status === 'Draft' && can(P.careProgram.submit) && <Button size="small" onClick={() => submit.mutate(p)}>{submitLabel.label}</Button>}
                {p.status === 'Active' && manage && <Button size="small" onClick={() => running.mutate({ p, on: false })}>{t.pause}</Button>}
                {p.status === 'Paused' && manage && <Button size="small" onClick={() => running.mutate({ p, on: true })}>{t.resume}</Button>}
              </Space>
            ),
          },
        ]} />
      <FormModal<ProgramForm> open={editing !== null} title={current ? t.edit : t.add} width={720}
        initialValues={current ? programValues(current) : { trigger: 'Birthday', channel: 'Sms', offsetDays: 0 }}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Care_Program'))).find((y) => y.id === current.id);
            if (!x) throw new Error(vi.common.notFound);
            return { values: programValues(x), rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: t.name },
            { name: 'trigger', label: t.trigger },
            { name: 'channel', label: t.channel },
            { name: 'offsetDays', label: t.offset },
            { name: 'intervalDays', label: t.interval },
            { name: 'subject', label: t.subject },
            { name: 'messageTemplate', label: t.template, format: (v) => (v ? `${String(v).slice(0, 120)}${String(v).length > 120 ? '…' : ''}` : '—') },
          ],
        } : undefined}
        onSubmit={async (v, rv) => {
          const body = { ...v, segmentRuleId: v.segmentRuleId ?? null, intervalDays: v.intervalDays ?? null, subject: v.subject || null,
            zaloTemplateId: v.channel === 'Zalo_Template' ? v.zaloTemplateId ?? null : null };
          if (current) await unwrap(api.PATCH('/api/v1/Care_Program/{id}', { params: { path: { id: current.id } }, body, headers: ifMatch(rv ?? current.rowVersion) }));
          else await unwrap(api.POST('/api/v1/Care_Program', { body }));
          return vi.common.saved;
        }}
        invalidate={[['careProgram']]} onClose={() => setEditing(null)}>
        <Space wrap>
          <Form.Item name="code" label={t.code} rules={required}><Input maxLength={30} style={{ width: 160 }} /></Form.Item>
          <Form.Item name="name" label={t.name} rules={required}><Input maxLength={200} style={{ width: 420 }} /></Form.Item>
        </Space>
        <Space wrap>
          <Form.Item name="trigger" label={t.trigger} rules={required}><Select style={{ width: 200 }} options={TRIGGERS.map((x) => ({ value: x, label: t.triggers[x] }))} /></Form.Item>
          <Form.Item name="segmentRuleId" label={t.segment} tooltip={t.segmentHint}>
            <Select allowClear showSearch optionFilterProp="label" style={{ width: 260 }} options={(segments.data ?? []).filter((s) => s.rule.status === 'Active').map((s) => ({ value: s.rule.id, label: `${s.rule.code} – ${s.rule.name}` }))} />
          </Form.Item>
          <Form.Item name="channel" label={t.channel} rules={required}><Select style={{ width: 180 }} options={CHANNELS.map((x) => ({ value: x, label: t.channels[x] }))} /></Form.Item>
        </Space>
        <Form.Item noStyle dependencies={['channel']}>
          {({ getFieldValue }) => getFieldValue('channel') === 'Zalo_Template' && (
            <Form.Item name="zaloTemplateId" label={vi.crm.care.zaloOa.template} rules={required} extra={vi.crm.care.zaloOa.templateCost}>
              <ZaloTemplateSelect />
            </Form.Item>
          )}
        </Form.Item>
        <Space wrap>
          <Form.Item name="offsetDays" label={t.offset} rules={required} extra={t.offsetHint}><InputNumber min={0} max={60} /></Form.Item>
          <Form.Item name="intervalDays" label={t.interval} extra={t.intervalHint}><InputNumber min={1} max={366} /></Form.Item>
        </Space>
        <Form.Item name="subject" label={t.subject} extra={t.subjectHint}><Input maxLength={300} /></Form.Item>
        <Form.Item name="messageTemplate" label={t.template} rules={required} extra={t.templateVariables}><Input.TextArea rows={4} maxLength={2000} showCount /></Form.Item>
      </FormModal>
      <RunsDrawer program={runsOf} onClose={() => setRunsOf(null)} />
    </Space>
  );
}

function RunsDrawer({ program, onClose }: { program: Program | null; onClose: () => void }) {
  const q = useQuery({
    queryKey: ['careProgram', 'runs', program?.id],
    queryFn: () => unwrap(api.GET('/api/v1/Care_Program/{id}/Run', { params: { path: { id: program!.id } } })),
    enabled: program !== null,
  });
  return (
    <Drawer open={program !== null} onClose={onClose} width={860} destroyOnHidden title={program ? `${t.runs} · ${program.name}` : ''}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table<Schemas['CareProgramRunViewDto']> rowKey={(x) => x.run.id} size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: t.dueOn, render: (_, r) => formatDate(r.run.dueOn) },
          { title: t.customer, dataIndex: 'customerName' },
          { title: t.contact, dataIndex: 'contactName' },
          { title: t.outcome, render: (_, r) => <Tag color={OUTCOME_COLORS[r.run.outcome] ?? 'orange'}>{t.outcomes[r.run.outcome] ?? r.run.outcome}</Tag> },
          { title: '', render: (_, r) => r.run.detail },
        ]} />
    </Drawer>
  );
}

function SegmentsTab() {
  const { can } = useAuth();
  const manage = can(P.careProgram.manage);
  const [editing, setEditing] = useState<Segment | 'new' | null>(null);
  const [membersOf, setMembersOf] = useState<Segment | null>(null);
  const [filter, setFilter] = useState('');
  const matches = <T,>(rows: T[], text: (x: T) => string) => rows.filter((x) => !filter.trim() || text(x).toLowerCase().includes(filter.trim().toLowerCase()));
  const q = useSegments();
  const toggle = useApiMutation((s: Segment) => unwrap(api.PATCH('/api/v1/Customer_Segment_Rule/{id}', {
    params: { path: { id: s.rule.id }, query: { Active: s.rule.status !== 'Active' } },
    body: { code: s.rule.code, name: s.rule.name, segment: s.segment, noInteractionDays: s.noInteractionDays, birthdayThisMonth: s.birthdayThisMonth, hasOpenCareTask: s.hasOpenCareTask },
    headers: ifMatch(s.rule.rowVersion),
  })), { invalidate: [['careProgram', 'segments']] });
  const current = editing === 'new' ? null : editing;
  const describe = (s: Segment) => [
    s.segment && `${t.segValue}: ${s.segment}`,
    s.noInteractionDays != null && `${t.noInteraction}: ${s.noInteractionDays}`,
    s.birthdayThisMonth != null && `${t.birthdayThisMonth}: ${s.birthdayThisMonth ? vi.common.yes : vi.common.no}`,
    s.hasOpenCareTask != null && `${t.hasOpenCareTask}: ${s.hasOpenCareTask ? vi.common.yes : vi.common.no}`,
  ].filter(Boolean).join(' · ');
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Space wrap>
        {manage && <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing('new')}>{t.segAdd}</Button>}
        <Input.Search allowClear placeholder={vi.common.search} style={{ width: 260 }} onChange={(e) => setFilter(e.target.value)} aria-label={vi.common.search} />
      </Space>
      <Table<Segment> rowKey={(s) => s.rule.id} size="small" loading={q.isFetching} dataSource={matches(q.data ?? [], (s) => `${s.rule.code} ${s.rule.name}`)} pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: t.code, render: (_, s) => s.rule.code },
          { title: t.name, render: (_, s) => s.rule.name },
          { title: t.conditions, render: (_, s) => describe(s) },
          { title: vi.common.status, render: (_, s) => <StatusTag status={s.rule.status} /> },
          {
            title: '',
            render: (_, s) => (
              <Space wrap>
                <Button size="small" onClick={() => setMembersOf(s)}>{t.members}</Button>
                {manage && <Button size="small" onClick={() => setEditing(s)}>{vi.common.edit}</Button>}
                {manage && <Button size="small" onClick={() => toggle.mutate(s)}>{s.rule.status === 'Active' ? t.deactivate : t.activate}</Button>}
              </Space>
            ),
          },
        ]} />
      <FormModal<SegmentForm> open={editing !== null} title={current ? t.segEdit : t.segAdd} width={640}
        initialValues={current
          ? { code: current.rule.code, name: current.rule.name, segment: current.segment ?? undefined, noInteractionDays: current.noInteractionDays ?? undefined,
              birthdayThisMonth: current.birthdayThisMonth ?? undefined, hasOpenCareTask: current.hasOpenCareTask ?? undefined }
          : {}}
        extra={<Alert type="info" showIcon message={t.conditionHint} style={{ marginBottom: 16 }} />}
        onSubmit={async (v) => {
          const body = { code: v.code, name: v.name, segment: v.segment || null, noInteractionDays: v.noInteractionDays ?? null,
            birthdayThisMonth: v.birthdayThisMonth ?? null, hasOpenCareTask: v.hasOpenCareTask ?? null };
          if (current) {
            await unwrap(api.PATCH('/api/v1/Customer_Segment_Rule/{id}', {
              params: { path: { id: current.rule.id }, query: { Active: current.rule.status === 'Active' } }, body, headers: ifMatch(current.rule.rowVersion),
            }));
          } else await unwrap(api.POST('/api/v1/Customer_Segment_Rule', { body }));
          return vi.common.saved;
        }}
        invalidate={[['careProgram', 'segments']]} onClose={() => setEditing(null)}>
        <Space wrap>
          <Form.Item name="code" label={t.code} rules={required}><Input maxLength={30} style={{ width: 160 }} /></Form.Item>
          <Form.Item name="name" label={t.name} rules={required}><Input maxLength={200} style={{ width: 360 }} /></Form.Item>
        </Space>
        <Form.Item name="segment" label={t.segValue} extra={t.segValueHint}><Input maxLength={100} /></Form.Item>
        <Form.Item name="noInteractionDays" label={t.noInteraction} extra={t.noInteractionHint}><InputNumber min={1} max={3650} /></Form.Item>
        <Space wrap>
          <Form.Item name="birthdayThisMonth" label={t.birthdayThisMonth}><Select allowClear placeholder={t.anyValue} style={{ width: 160 }} options={yesNo} /></Form.Item>
          <Form.Item name="hasOpenCareTask" label={t.hasOpenCareTask}><Select allowClear placeholder={t.anyValue} style={{ width: 160 }} options={yesNo} /></Form.Item>
        </Space>
      </FormModal>
      <MembersDrawer segment={membersOf} onClose={() => setMembersOf(null)} />
    </Space>
  );
}

function MembersDrawer({ segment, onClose }: { segment: Segment | null; onClose: () => void }) {
  const q = useQuery({
    queryKey: ['careProgram', 'members', segment?.rule.id],
    queryFn: () => unwrap(api.GET('/api/v1/Customer_Segment_Rule/{id}/Members', { params: { path: { id: segment!.rule.id } } })),
    enabled: segment !== null,
  });
  return (
    <Drawer open={segment !== null} onClose={onClose} width={760} destroyOnHidden title={segment ? `${t.members} · ${segment.rule.name}` : ''}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table<Schemas['SegmentMemberDto']> rowKey="contactId" size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: t.customer, dataIndex: 'customerName' },
          { title: t.contact, dataIndex: 'contactName' },
          { title: 'Email', dataIndex: 'email' },
          { title: vi.employee.phone, dataIndex: 'phone' },
        ]} />
    </Drawer>
  );
}

/** Kết quả khảo sát hài lòng qua đường dẫn (quyền báo cáo CRM). */
function SurveysTab() {
  const s = t.survey;
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().subtract(30, 'day'), dayjs()]);
  const q = useQuery({
    queryKey: ['careProgram', 'surveys', toDateOnly(range[0]), toDateOnly(range[1])],
    queryFn: () => unwrap(api.GET('/api/v1/Survey_Invitation', { params: { query: { From: toDateOnly(range[0])!, To: toDateOnly(range[1])! } } })),
  });
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Alert type="info" showIcon message={t.surveyHint} />
      <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table<Schemas['SurveyResponseViewDto']> rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: s.sentAt, dataIndex: 'sentAt', render: (v: string) => formatDateTime(v) },
          { title: t.customer, dataIndex: 'customerName' },
          { title: t.contact, dataIndex: 'contactName' },
          { title: s.program, dataIndex: 'programName' },
          { title: vi.common.status, dataIndex: 'status', render: (v: string) => <Tag color={v === 'Answered' ? 'green' : v === 'Expired' ? 'default' : 'blue'}>{s.states[v] ?? v}</Tag> },
          { title: s.score, dataIndex: 'score', render: (v: number | null) => (v ? `${v}/5` : '') },
          { title: s.comment, dataIndex: 'comment', ellipsis: true },
          { title: s.answeredAt, dataIndex: 'answeredAt', render: (v: string | null) => formatDateTime(v) },
        ]} />
    </Space>
  );
}
