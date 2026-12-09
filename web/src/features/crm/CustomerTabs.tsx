import { useQuery } from '@tanstack/react-query';
import { Button, Checkbox, DatePicker, Form, Input, InputNumber, Select, Space } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, formatDateTime, fromDateOnly, toDateOnly, toIsoOffset } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useEmployeeOptions, useUserOptions } from '@/shared/lookups';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Contact = Schemas['ContactDto'];
type CareTask = Schemas['CustomerCareTaskDto'];
type CareView = Schemas['CustomerCareTaskViewDto'];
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
      <Form.Item name="type" label={tx.crm.interactionType} rules={required}>
        <Select options={Object.entries(tx.crm.interactionTypes).map(([value, label]) => ({ value, label }))} />
      </Form.Item>
      <Form.Item name="contactId" label={tx.crm.contacts}>
        <Select allowClear options={contacts.filter((c) => c.status === 'Active').map((c) => ({ value: c.id, label: c.name }))} />
      </Form.Item>
      <Form.Item name="occurredAt" label={tx.labels.thoiDiem} rules={required}><DatePicker {...dateTime} /></Form.Item>
      <Form.Item name="result" label={tx.crm.result} rules={resultRequired ? required : undefined}><Input.TextArea rows={2} /></Form.Item>
      <Form.Item name="withNext" valuePropName="checked"><Checkbox>{tx.crm.nextAction}</Checkbox></Form.Item>
      <Form.Item noStyle shouldUpdate={(a: InteractionValues, b: InteractionValues) => a.withNext !== b.withNext}>
        {({ getFieldValue }) => getFieldValue('withNext') && (
          <>
            <Form.Item name="nextTitle" label={tx.common.name} rules={required}><Input /></Form.Item>
            <Form.Item name="nextOwnerEmployeeId" label={tx.crm.owner} rules={required} extra={tx.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
            <Form.Item name="nextDueAt" label={tx.crm.dueAt} rules={required}><DatePicker {...dateTime} /></Form.Item>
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
      {can(P.interaction.record) && <Button size="small" style={{ marginBottom: 8 }} onClick={() => setRecording(true)}>{tx.crm.recordInteraction}</Button>}
      <ClientTable rowKey={(r) => r.interaction.id} size="small" loading={q.isFetching} dataSource={q.data ?? []} columns={[
        { title: tx.labels.thoiDiem, width: 150, render: (_, r) => formatDateTime(r.interaction.occurredAt) },
        { title: tx.crm.interactionType, width: 110, render: (_, r) => tx.crm.interactionTypes[r.interaction.type] ?? r.interaction.type },
        { title: tx.crm.contacts, render: (_, r) => contactName(r.interaction.contactId) },
        { title: tx.crm.result, render: (_, r) => r.interaction.result },
        { title: tx.labels.chuTri, render: (_, r) => r.hostName ?? users.name(r.hostUserId) },
      ]} />
      <FormModal<InteractionValues> open={recording} width={640} title={tx.crm.recordInteraction} initialValues={{ type: 'Call', occurredAt: dayjs() }}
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
      {manage && <Button size="small" style={{ marginBottom: 8 }} onClick={() => setEditing('new')}>{tx.crm.addOpportunity}</Button>}
      <ClientTable<OppView> rowKey={(r) => r.opportunity.id} size="small" loading={q.isFetching} dataSource={q.data ?? []} columns={[
        { title: tx.common.name, render: (_, r) => r.opportunity.name },
        { title: tx.crm.stage, width: 120, render: (_, r) => r.opportunity.stage },
        { title: tx.crm.expectedAmount, width: 140, render: (_, r) => formatAmount(r.opportunity.expectedAmount) },
        { title: tx.crm.probability, width: 90, render: (_, r) => (r.opportunity.probability == null ? '' : `${r.opportunity.probability} %`) },
        { title: tx.crm.expectedClose, width: 120, render: (_, r) => formatDate(r.opportunity.expectedCloseDate) },
        { title: tx.common.status, width: 110, render: (_, r) => <StatusTag status={r.opportunity.status} /> },
        { title: tx.shared.reason, render: (_, r) => r.closeReason },
        {
          title: '', width: 170, render: (_, r) => manage && r.opportunity.status === 'Open' && (
            <Space>
              <Button size="small" onClick={() => setEditing(r)}>{tx.common.edit}</Button>
              <Button size="small" onClick={() => setClosing(r)}>{tx.crm.closeOpportunity}</Button>
            </Space>
          ),
        },
      ]} />
      <FormModal<OpportunityValues> open={editing !== null} title={current ? tx.common.edit : tx.crm.addOpportunity}
        initialValues={current ? { ...current, expectedCloseDate: fromDateOnly(current.expectedCloseDate) } : {}}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Opportunity/{id}', { params: { path: { id: current.id } } }))).opportunity;
            return { values: { ...x, expectedCloseDate: fromDateOnly(x.expectedCloseDate) }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: tx.common.name },
            { name: 'stage', label: tx.crm.stage },
            { name: 'expectedAmount', label: tx.crm.expectedAmount, format: (v) => (v === null || v === undefined ? '—' : formatAmount(v as number)) },
            { name: 'probability', label: tx.crm.probability, format: (v) => (v === null || v === undefined ? '—' : `${v as number}%`) },
            { name: 'expectedCloseDate', label: tx.crm.expectedClose },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const body = { name: v.name, stage: v.stage, expectedAmount: v.expectedAmount ?? null, probability: v.probability ?? null, expectedCloseDate: toDateOnly(v.expectedCloseDate) };
          return current
            ? unwrap(api.PATCH('/api/v1/Opportunity/{id}', { params: { path: { id: current.id } }, body, headers: ifMatch(rv ?? current.rowVersion) }))
            : unwrap(api.POST('/api/v1/Customer/{id}/Opportunity', { params: { path: { id: customerId } }, body }));
        }}
        invalidate={[['customer']]} onClose={() => setEditing(null)}>
        <Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="stage" label={tx.crm.stage} rules={required} extra={tx.labels.theoDanhMucGiaiDoanCau}><Input /></Form.Item>
        <Form.Item name="expectedAmount" label={tx.crm.expectedAmount}><InputNumber min={0} style={{ width: '100%' }} /></Form.Item>
        {/* Xác suất tính theo % (0–100) như máy chủ và báo cáo giá trị có trọng số (CustomerReport: giá trị × xác suất / 100). */}
        <Form.Item name="probability" label={tx.crm.probability}><InputNumber min={0} max={100} step={5} suffix="%" style={{ width: "100%" }} /></Form.Item>
        <Form.Item name="expectedCloseDate" label={tx.crm.expectedClose}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </FormModal>
      <FormModal<Schemas['CloseOpportunityRequest']> open={closing !== null} title={tx.crm.closeOpportunity} initialValues={{ outcome: 'Won' }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Opportunity/{id}/Close', { params: { path: { id: closing!.opportunity.id } }, body: v, headers: ifMatch(closing!.opportunity.rowVersion) }))}
        invalidate={[['customer']]} onClose={() => setClosing(null)}>
        <Form.Item name="outcome" label={tx.crm.result} rules={required}>
          <Select options={Object.entries(tx.crm.outcomes).map(([value, label]) => ({ value, label }))} />
        </Form.Item>
        <Form.Item name="reason" label={tx.shared.reason} rules={required}><Input.TextArea rows={2} /></Form.Item>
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
  const employees = useEmployeeOptions(); // tên nhân viên ở màn so sánh (2026-12-10)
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
      {manage && createFor && <Button size="small" style={{ marginBottom: 8 }} onClick={() => setEditing('new')}>{tx.crm.addCareTask}</Button>}
      <ClientTable<CareView> rowKey={(r) => r.task.id} size="small" loading={loading} dataSource={rows} columns={[
        ...(customerName ? [{ title: tx.crm.customers, render: (_: unknown, r: CareView) => customerName(r.task.customerId) }] : []),
        { title: tx.common.name, render: (_, r) => r.task.title },
        { title: tx.crm.owner, render: (_, r) => r.ownerName ?? users.name(r.task.ownerUserId) },
        {
          title: tx.crm.dueAt, width: 150,
          render: (_, r) => <span style={{ color: r.task.status === 'Open' && dayjs(r.task.dueAt).isBefore(now) ? 'var(--ems-danger)' : undefined }}>{formatDateTime(r.task.dueAt)}</span>,
        },
        { title: tx.common.status, width: 110, render: (_, r) => <StatusTag status={r.task.status} /> },
        {
          title: '', width: 250, render: (_, r) => manage && r.task.status === 'Open' && (
            <Space>
              <Button size="small" type="primary" onClick={() => setCompleting(r.task)}>{tx.crm.completeCare}</Button>
              <Button size="small" onClick={() => setEditing(r)}>{tx.common.edit}</Button>
              <Button size="small" danger onClick={() => setCancelling(r.task)}>{tx.shared.cancel}</Button>
            </Space>
          ),
        },
      ]} />
      <FormModal<Schemas['CreateCareTaskRequest'] & { due: Dayjs }> open={editing !== null} title={current ? tx.common.edit : tx.crm.addCareTask}
        initialValues={current ? { title: current.task.title, ownerEmployeeId: current.ownerEmployeeId ?? undefined, due: dayjs(current.task.dueAt) } : {}}
        versioned={current ? {
          rowVersion: current.task.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Customer_Care_Task', { params: { query: { Customer_ID: current.task.customerId } } }))).find((y) => y.task.id === current.task.id);
            if (!x) throw new Error(tx.common.notFound);
            return { values: { title: x.task.title, ownerEmployeeId: x.ownerEmployeeId ?? undefined, due: dayjs(x.task.dueAt) }, rowVersion: x.task.rowVersion };
          },
          compare: [
            { name: 'title', label: tx.common.name },
            { name: 'ownerEmployeeId', label: tx.crm.owner, format: (v) => (v === current.ownerEmployeeId ? (current.ownerName ?? employees.name(v as string)) : v ? employees.name(v as string) || '—' : '—') },
            { name: 'due', label: tx.crm.dueAt, format: (v) => (v ? (v as Dayjs).format('DD/MM/YYYY HH:mm') : '—') },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const body = { title: v.title, ownerEmployeeId: v.ownerEmployeeId, dueAt: toIsoOffset(v.due) ?? '' };
          return current
            ? unwrap(api.PATCH('/api/v1/Customer_Care_Task/{id}', { params: { path: { id: current.task.id } }, body, headers: ifMatch(rv ?? current.task.rowVersion) }))
            : unwrap(api.POST('/api/v1/Customer/{id}/Care_Task', { params: { path: { id: createFor! } }, body }));
        }}
        invalidate={[['careTask'], ['customer']]} onClose={() => setEditing(null)}>
        <Form.Item name="title" label={tx.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="ownerEmployeeId" label={tx.crm.owner} rules={required} extra={tx.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
        <Form.Item name="due" label={tx.crm.dueAt} rules={required}><DatePicker {...dateTime} /></Form.Item>
      </FormModal>
      <FormModal<InteractionValues> open={completing !== null} width={640} title={tx.crm.completeCare} initialValues={{ type: 'Call', occurredAt: dayjs() }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Customer_Care_Task/{id}/Complete', { params: { path: { id: completing!.id } }, body: { ...interactionBody(v), result: v.result ?? '' }, headers: ifMatch(completing!.rowVersion) }))}
        invalidate={[['careTask'], ['customer']]} onClose={() => setCompleting(null)}>
        <InteractionFields contacts={contactsQ.data?.contacts ?? []} resultRequired />
      </FormModal>
      <ReasonModal open={cancelling !== null} title={tx.shared.cancel}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Customer_Care_Task/{id}/Cancel', { params: { path: { id: cancelling!.id } }, body: { reason }, headers: ifMatch(cancelling!.rowVersion) }))}
        invalidate={[['careTask'], ['customer']]} onClose={() => setCancelling(null)} />
    </>
  );
}
