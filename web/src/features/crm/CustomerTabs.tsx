import { useQuery } from '@tanstack/react-query';
import { Button, Checkbox, DatePicker, Form, Input, InputNumber, Select, Space } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, formatDateTime, fromDateOnly, toDateOnly, toIsoOffset } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { ClientTable } from '@/shared/ClientTable';

type Contact = Schemas['ContactDto'];
type CareTask = Schemas['CustomerCareTaskDto'];
type CareView = Schemas['CustomerCareTaskViewDto'];
const required = [{ required: true, message: vi.common.required }];
const dateTime = { showTime: { format: 'HH:mm' }, format: 'DD/MM/YYYY HH:mm' } as const;

export interface InteractionValues {
  contactId?: string;
  type: string;
  occurredAt: Dayjs;
  result?: string;
  withNext?: boolean;
  nextTitle?: string;
  nextOwnerEmployeeId?: string;
  nextDueAt?: Dayjs;
}

export function interactionBody(v: InteractionValues) {
  return {
    contactId: v.contactId ?? null,
    type: v.type,
    occurredAt: toIsoOffset(v.occurredAt) ?? '',
    result: v.result || null,
    nextAction: v.withNext ? { title: v.nextTitle ?? '', ownerEmployeeId: v.nextOwnerEmployeeId ?? '', dueAt: toIsoOffset(v.nextDueAt) ?? '' } : null,
  };
}

/** FR-CRM-003: tương tác (hình thức, thời điểm, kết quả) + tùy chọn tạo việc chăm sóc tiếp theo. */
export function InteractionFields({ contacts, resultRequired }: { contacts: Contact[]; resultRequired?: boolean }) {
  return (
    <>
      <Form.Item name="type" label={vi.crm.interactionType} rules={required}>
        <Select options={Object.entries(vi.crm.interactionTypes).map(([value, label]) => ({ value, label }))} />
      </Form.Item>
      <Form.Item name="contactId" label={vi.crm.contacts}>
        <Select allowClear options={contacts.filter((c) => c.status === 'Active').map((c) => ({ value: c.id, label: c.name }))} />
      </Form.Item>
      <Form.Item name="occurredAt" label={vi.labels.thoiDiem} rules={required}><DatePicker {...dateTime} /></Form.Item>
      <Form.Item name="result" label={vi.crm.result} rules={resultRequired ? required : undefined}><Input.TextArea rows={2} /></Form.Item>
      <Form.Item name="withNext" valuePropName="checked"><Checkbox>{vi.crm.nextAction}</Checkbox></Form.Item>
      <Form.Item noStyle shouldUpdate={(a: InteractionValues, b: InteractionValues) => a.withNext !== b.withNext}>
        {({ getFieldValue }) => getFieldValue('withNext') && (
          <>
            <Form.Item name="nextTitle" label={vi.common.name} rules={required}><Input /></Form.Item>
            <Form.Item name="nextOwnerEmployeeId" label={vi.crm.owner} rules={required} extra={vi.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
            <Form.Item name="nextDueAt" label={vi.crm.dueAt} rules={required}><DatePicker {...dateTime} /></Form.Item>
          </>
        )}
      </Form.Item>
    </>
  );
}

export function InteractionsTab({ customerId, contacts }: { customerId: string; contacts: Contact[] }) {
  const { can } = useAuth();
  const users = useUserOptions();
  const [recording, setRecording] = useState(false);
  const q = useQuery({
    queryKey: ['customer', 'interactions', customerId],
    queryFn: () => unwrap(api.GET('/api/v1/Customer/{id}/Interaction', { params: { path: { id: customerId } } })),
  });
  const contactName = (id: string | null) => contacts.find((c) => c.id === id)?.name ?? '';
  return (
    <>
      {can(P.interaction.record) && <Button size="small" style={{ marginBottom: 8 }} onClick={() => setRecording(true)}>{vi.crm.recordInteraction}</Button>}
      <ClientTable rowKey={(r) => r.interaction.id} size="small" loading={q.isFetching} dataSource={q.data ?? []} columns={[
        { title: vi.labels.thoiDiem, width: 150, render: (_, r) => formatDateTime(r.interaction.occurredAt) },
        { title: vi.crm.interactionType, width: 110, render: (_, r) => vi.crm.interactionTypes[r.interaction.type] ?? r.interaction.type },
        { title: vi.crm.contacts, render: (_, r) => contactName(r.interaction.contactId) },
        { title: vi.crm.result, render: (_, r) => r.interaction.result },
        { title: vi.labels.chuTri, render: (_, r) => r.hostName ?? users.name(r.hostUserId) },
      ]} />
      <FormModal<InteractionValues> open={recording} width={640} title={vi.crm.recordInteraction} initialValues={{ type: 'Call', occurredAt: dayjs() }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Customer/{id}/Interaction', { params: { path: { id: customerId } }, body: interactionBody(v) }))}
        invalidate={[['customer'], ['careTask']]} onClose={() => setRecording(false)}>
        <InteractionFields contacts={contacts} />
      </FormModal>
    </>
  );
}

interface OpportunityValues { name: string; stage: string; expectedAmount: number | null; probability: number | null; expectedCloseDate: Dayjs | null }
type OppView = Schemas['OpportunityViewDto'];

/** FR-CRM-004: cơ hội – giai đoạn theo cấu hình, giá trị dự kiến, xác suất; kết thúc Thắng/Thua/Hủy kèm lý do. */
export function OpportunitiesTab({ customerId }: { customerId: string }) {
  const { can } = useAuth();
  const [editing, setEditing] = useState<OppView | 'new' | null>(null);
  const [closing, setClosing] = useState<OppView | null>(null);
  const q = useQuery({
    queryKey: ['customer', 'opportunities', customerId],
    queryFn: () => unwrap(api.GET('/api/v1/Customer/{id}/Opportunity', { params: { path: { id: customerId } } })),
  });
  const manage = can(P.opportunity.manage);
  const current = editing !== 'new' ? editing?.opportunity : undefined;
  return (
    <>
      {manage && <Button size="small" style={{ marginBottom: 8 }} onClick={() => setEditing('new')}>{vi.crm.addOpportunity}</Button>}
      <ClientTable<OppView> rowKey={(r) => r.opportunity.id} size="small" loading={q.isFetching} dataSource={q.data ?? []} columns={[
        { title: vi.common.name, render: (_, r) => r.opportunity.name },
        { title: vi.crm.stage, width: 120, render: (_, r) => r.opportunity.stage },
        { title: vi.crm.expectedAmount, width: 140, render: (_, r) => formatAmount(r.opportunity.expectedAmount) },
        { title: vi.crm.probability, width: 90, render: (_, r) => (r.opportunity.probability == null ? '' : `${r.opportunity.probability} %`) },
        { title: vi.crm.expectedClose, width: 120, render: (_, r) => formatDate(r.opportunity.expectedCloseDate) },
        { title: vi.common.status, width: 110, render: (_, r) => <StatusTag status={r.opportunity.status} /> },
        { title: vi.shared.reason, render: (_, r) => r.closeReason },
        {
          title: '', width: 170, render: (_, r) => manage && r.opportunity.status === 'Open' && (
            <Space>
              <Button size="small" onClick={() => setEditing(r)}>{vi.common.edit}</Button>
              <Button size="small" onClick={() => setClosing(r)}>{vi.crm.closeOpportunity}</Button>
            </Space>
          ),
        },
      ]} />
      <FormModal<OpportunityValues> open={editing !== null} title={current ? vi.common.edit : vi.crm.addOpportunity}
        initialValues={current ? { ...current, expectedCloseDate: fromDateOnly(current.expectedCloseDate) } : {}}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Opportunity/{id}', { params: { path: { id: current.id } } }))).opportunity;
            return { values: { ...x, expectedCloseDate: fromDateOnly(x.expectedCloseDate) }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: vi.common.name },
            { name: 'stage', label: vi.crm.stage },
            { name: 'expectedAmount', label: vi.crm.expectedAmount, format: (v) => (v === null || v === undefined ? '—' : formatAmount(v as number)) },
            { name: 'probability', label: vi.crm.probability, format: (v) => (v === null || v === undefined ? '—' : `${v as number}%`) },
            { name: 'expectedCloseDate', label: vi.crm.expectedClose },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const body = { name: v.name, stage: v.stage, expectedAmount: v.expectedAmount ?? null, probability: v.probability ?? null, expectedCloseDate: toDateOnly(v.expectedCloseDate) };
          return current
            ? unwrap(api.PATCH('/api/v1/Opportunity/{id}', { params: { path: { id: current.id } }, body, headers: ifMatch(rv ?? current.rowVersion) }))
            : unwrap(api.POST('/api/v1/Customer/{id}/Opportunity', { params: { path: { id: customerId } }, body }));
        }}
        invalidate={[['customer']]} onClose={() => setEditing(null)}>
        <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="stage" label={vi.crm.stage} rules={required} extra={vi.labels.theoDanhMucGiaiDoanCau}><Input /></Form.Item>
        <Form.Item name="expectedAmount" label={vi.crm.expectedAmount}><InputNumber min={0} style={{ width: '100%' }} /></Form.Item>
        {/* Xác suất tính theo % (0–100) như máy chủ và báo cáo giá trị có trọng số (CustomerReport: giá trị × xác suất / 100). */}
        <Form.Item name="probability" label={vi.crm.probability}><InputNumber min={0} max={100} step={5} suffix="%" style={{ width: "100%" }} /></Form.Item>
        <Form.Item name="expectedCloseDate" label={vi.crm.expectedClose}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </FormModal>
      <FormModal<Schemas['CloseOpportunityRequest']> open={closing !== null} title={vi.crm.closeOpportunity} initialValues={{ outcome: 'Won' }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Opportunity/{id}/Close', { params: { path: { id: closing!.opportunity.id } }, body: v, headers: ifMatch(closing!.opportunity.rowVersion) }))}
        invalidate={[['customer']]} onClose={() => setClosing(null)}>
        <Form.Item name="outcome" label={vi.crm.result} rules={required}>
          <Select options={Object.entries(vi.crm.outcomes).map(([value, label]) => ({ value, label }))} />
        </Form.Item>
        <Form.Item name="reason" label={vi.shared.reason} rules={required}><Input.TextArea rows={2} /></Form.Item>
      </FormModal>
    </>
  );
}

export function CareTasksTab({ customerId }: { customerId: string }) {
  const q = useQuery({
    queryKey: ['careTask', 'list', { customerId }],
    queryFn: () => unwrap(api.GET('/api/v1/Customer_Care_Task', { params: { query: { Customer_ID: customerId } } })),
  });
  return <CareTasksTable rows={q.data ?? []} loading={q.isFetching} createFor={customerId} />;
}

/** FR-CRM-003: lịch chăm sóc – sửa/hủy khi Open, hoàn thành bằng một tương tác. */
export function CareTasksTable({ rows, loading, createFor, customerName }: { rows: CareView[]; loading: boolean; createFor?: string; customerName?: (id: string) => string }) {
  const { can } = useAuth();
  const users = useUserOptions();
  const [editing, setEditing] = useState<CareView | 'new' | null>(null);
  const [completing, setCompleting] = useState<CareTask | null>(null);
  const [cancelling, setCancelling] = useState<CareTask | null>(null);
  const manage = can(P.careTask.manage);
  const current = editing !== 'new' ? editing : null;
  const contactsQ = useQuery({
    queryKey: ['customer', 'detail', completing?.customerId],
    queryFn: () => unwrap(api.GET('/api/v1/Customer/{id}', { params: { path: { id: completing!.customerId } } })),
    enabled: completing !== null,
  });
  const now = dayjs();
  return (
    <>
      {manage && createFor && <Button size="small" style={{ marginBottom: 8 }} onClick={() => setEditing('new')}>{vi.crm.addCareTask}</Button>}
      <ClientTable<CareView> rowKey={(r) => r.task.id} size="small" loading={loading} dataSource={rows} columns={[
        ...(customerName ? [{ title: vi.crm.customers, render: (_: unknown, r: CareView) => customerName(r.task.customerId) }] : []),
        { title: vi.common.name, render: (_, r) => r.task.title },
        { title: vi.crm.owner, render: (_, r) => r.ownerName ?? users.name(r.task.ownerUserId) },
        {
          title: vi.crm.dueAt, width: 150,
          render: (_, r) => <span style={{ color: r.task.status === 'Open' && dayjs(r.task.dueAt).isBefore(now) ? '#cf1322' : undefined }}>{formatDateTime(r.task.dueAt)}</span>,
        },
        { title: vi.common.status, width: 110, render: (_, r) => <StatusTag status={r.task.status} /> },
        {
          title: '', width: 250, render: (_, r) => manage && r.task.status === 'Open' && (
            <Space>
              <Button size="small" type="primary" onClick={() => setCompleting(r.task)}>{vi.crm.completeCare}</Button>
              <Button size="small" onClick={() => setEditing(r)}>{vi.common.edit}</Button>
              <Button size="small" danger onClick={() => setCancelling(r.task)}>{vi.shared.cancel}</Button>
            </Space>
          ),
        },
      ]} />
      <FormModal<Schemas['CreateCareTaskRequest'] & { due: Dayjs }> open={editing !== null} title={current ? vi.common.edit : vi.crm.addCareTask}
        initialValues={current ? { title: current.task.title, ownerEmployeeId: current.ownerEmployeeId ?? undefined, due: dayjs(current.task.dueAt) } : {}}
        versioned={current ? {
          rowVersion: current.task.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Customer_Care_Task', { params: { query: { Customer_ID: current.task.customerId } } }))).find((y) => y.task.id === current.task.id);
            if (!x) throw new Error(vi.common.notFound);
            return { values: { title: x.task.title, ownerEmployeeId: x.ownerEmployeeId ?? undefined, due: dayjs(x.task.dueAt) }, rowVersion: x.task.rowVersion };
          },
          compare: [
            { name: 'title', label: vi.common.name },
            { name: 'ownerEmployeeId', label: vi.crm.owner, format: (v) => (v === current.ownerEmployeeId ? (current.ownerName ?? String(v)) : v ? String(v).slice(0, 8) : '—') },
            { name: 'due', label: vi.crm.dueAt, format: (v) => (v ? (v as Dayjs).format('DD/MM/YYYY HH:mm') : '—') },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const body = { title: v.title, ownerEmployeeId: v.ownerEmployeeId, dueAt: toIsoOffset(v.due) ?? '' };
          return current
            ? unwrap(api.PATCH('/api/v1/Customer_Care_Task/{id}', { params: { path: { id: current.task.id } }, body, headers: ifMatch(rv ?? current.task.rowVersion) }))
            : unwrap(api.POST('/api/v1/Customer/{id}/Care_Task', { params: { path: { id: createFor! } }, body }));
        }}
        invalidate={[['careTask'], ['customer']]} onClose={() => setEditing(null)}>
        <Form.Item name="title" label={vi.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="ownerEmployeeId" label={vi.crm.owner} rules={required} extra={vi.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
        <Form.Item name="due" label={vi.crm.dueAt} rules={required}><DatePicker {...dateTime} /></Form.Item>
      </FormModal>
      <FormModal<InteractionValues> open={completing !== null} width={640} title={vi.crm.completeCare} initialValues={{ type: 'Call', occurredAt: dayjs() }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Customer_Care_Task/{id}/Complete', { params: { path: { id: completing!.id } }, body: { ...interactionBody(v), result: v.result ?? '' }, headers: ifMatch(completing!.rowVersion) }))}
        invalidate={[['careTask'], ['customer']]} onClose={() => setCompleting(null)}>
        <InteractionFields contacts={contactsQ.data?.contacts ?? []} resultRequired />
      </FormModal>
      <ReasonModal open={cancelling !== null} title={vi.shared.cancel}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Customer_Care_Task/{id}/Cancel', { params: { path: { id: cancelling!.id } }, body: { reason }, headers: ifMatch(cancelling!.rowVersion) }))}
        invalidate={[['careTask'], ['customer']]} onClose={() => setCancelling(null)} />
    </>
  );
}
