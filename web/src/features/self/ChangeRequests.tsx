import { App, Button, DatePicker, Form, Input, Space, Tag, Upload } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { api, downloadFile, ifMatch, rawFetch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { formatDate, formatDateTime, fromDateOnly, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { ConfirmButton } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable, type ClientToolbarProps } from '@/shared/ClientTable';
import { tx } from '@/i18n';
import { IdentityCheckViewModal } from './IdentityCheck';
import { BankAccountViewModal } from './BankAccount';

export type ChangeRequestView = Schemas['EmployeeChangeRequestViewDto'];
type Employee = Schemas['EmployeeDto'];

const FIELDS = ['Name', 'BirthDate', 'Email', 'Phone', 'IdentityNumber'] as const;

function show(field: string, value: string | null | undefined) {
  if (value === null || value === undefined || value === '') return <i style={{ color: 'var(--ems-text-secondary)' }}>{tx.labels.trong}</i>;
  return field === 'BirthDate' ? formatDate(value) : value;
}

/** FR-HR-008: các trường đổi – giá trị cũ → mới (CCCD bị che nếu người xem không có quyền). */
export function ChangeItems({ items }: { items: Schemas['ChangeItemDto'][] }) {
  return (
    <Space direction="vertical" size={2}>
      {items.map((i) => (
        <span key={i.field}><b>{tx.self.fields[i.field] ?? i.field}:</b> {show(i.field, i.oldValue)} → {show(i.field, i.newValue)}</span>
      ))}
    </Space>
  );
}

interface FormValues { name: string; birthDate: Dayjs | null; email?: string; phone?: string; identityNumber?: string; reason: string }

/** Lập/sửa đề nghị: điền sẵn giá trị hiện tại; chỉ gửi các trường khác hồ sơ (máy chủ cũng bỏ trường không đổi). */
export function ChangeRequestModal({ open, employee, editing, onClose }: {
  open: boolean; employee: Employee; editing: ChangeRequestView | null; onClose: () => void;
}) {
  const toValues = (view: ChangeRequestView | null): FormValues => {
    const pending = Object.fromEntries((view?.items ?? []).map((i) => [i.field, i.newValue]));
    const value = (field: string, current: string | null) => (field in pending ? pending[field] : current) ?? undefined;
    return {
      name: value('Name', employee.name) ?? '', birthDate: fromDateOnly(value('BirthDate', employee.birthDate) ?? null),
      email: value('Email', employee.email), phone: value('Phone', employee.phone), identityNumber: value('IdentityNumber', employee.identityNumber),
      reason: view?.request.reason ?? '',
    };
  };
  return (
    <FormModal<FormValues> open={open} width={620} title={editing ? tx.common.edit : tx.self.newRequest}
      extra={<div style={{ marginBottom: 12, color: 'var(--ems-text-secondary)' }}>{tx.self.requestHint}</div>}
      initialValues={toValues(editing)}
      versioned={editing ? {
        rowVersion: editing.request.rowVersion,
        reload: async () => {
          const x = (await unwrap(api.GET('/api/v1/Employee_Change_Request'))).find((y) => y.request.id === editing.request.id);
          if (!x) throw new Error(tx.common.notFound);
          return { values: toValues(x), rowVersion: x.request.rowVersion };
        },
        compare: [
          { name: 'name', label: tx.self.fields.Name },
          { name: 'birthDate', label: tx.self.fields.BirthDate },
          { name: 'email', label: tx.self.fields.Email },
          { name: 'phone', label: tx.self.fields.Phone },
          { name: 'identityNumber', label: tx.self.fields.IdentityNumber },
          { name: 'reason', label: tx.shared.reason },
        ],
      } : undefined}
      onSubmit={(v, rv) => {
        const next: Record<string, string | null> = {
          Name: v.name?.trim() || null, BirthDate: toDateOnly(v.birthDate) ?? null, Email: v.email?.trim() || null,
          Phone: v.phone?.trim() || null, IdentityNumber: v.identityNumber?.trim() || null,
        };
        const current: Record<string, string | null> = {
          Name: employee.name, BirthDate: employee.birthDate, Email: employee.email, Phone: employee.phone, IdentityNumber: employee.identityNumber,
        };
        const changes = Object.fromEntries(FIELDS.filter((f) => (next[f] ?? '') !== (current[f] ?? '')).map((f) => [f, next[f] ?? '']));
        const body = { changes, reason: v.reason };
        return editing
          ? unwrap(api.PATCH('/api/v1/Employee_Change_Request/{id}', { params: { path: { id: editing.request.id } }, body, headers: ifMatch(rv ?? editing.request.rowVersion) }))
          : unwrap(api.POST('/api/v1/Employee_Change_Request', { body }));
      }}
      invalidate={[['myProfile'], ['changeRequest']]} onClose={onClose}>
      <Form.Item name="name" label={tx.self.fields.Name} rules={[{ required: true, message: tx.common.required }]}><Input /></Form.Item>
      <Form.Item name="birthDate" label={tx.self.fields.BirthDate}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      <Form.Item name="email" label={tx.self.fields.Email} rules={[{ type: 'email' }]}><Input /></Form.Item>
      <Form.Item name="phone" label={tx.self.fields.Phone}><Input /></Form.Item>
      <Form.Item name="identityNumber" label={tx.self.fields.IdentityNumber}><Input /></Form.Item>
      <Form.Item name="reason" label={tx.self.reason} rules={[{ required: true, message: tx.common.required }]}><Input.TextArea rows={2} /></Form.Item>
    </FormModal>
  );
}

/** Bảng đề nghị. <paramref name="own"/>: chủ đề nghị – được sửa/tải chứng từ/trình/hủy khi còn nháp. */
export function ChangeRequestTable({ rows, own, onEdit, loading, listProps }: {
  rows: ChangeRequestView[]; own: boolean; onEdit?: (r: ChangeRequestView) => void; loading?: boolean;
  /** Thanh công cụ khi bảng là danh sách chính của trang (toolbar="full"…). */
  listProps?: ClientToolbarProps;
}) {
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const [identity, setIdentity] = useState<string | null>(null);
  const [bank, setBank] = useState<string | null>(null);
  const refresh = () => Promise.all([queryClient.invalidateQueries({ queryKey: ['myProfile'] }), queryClient.invalidateQueries({ queryKey: ['changeRequest'] })]);
  const submit = useApiMutation(
    (r: ChangeRequestView) => unwrap(api.POST('/api/v1/Employee_Change_Request/{id}/Submit', { params: { path: { id: r.request.id } } })),
    { invalidate: [['myProfile'], ['changeRequest'], ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );
  const cancel = useApiMutation(
    (r: ChangeRequestView) => unwrap(api.POST('/api/v1/Employee_Change_Request/{id}/Cancel', { params: { path: { id: r.request.id } }, headers: ifMatch(r.request.rowVersion) })),
    { invalidate: [['myProfile'], ['changeRequest']] },
  );
  const upload = async (r: ChangeRequestView, file: File) => {
    const form = new FormData();
    form.append('file', file);
    try {
      await rawFetch(`/api/v1/Employee_Change_Request/${r.request.id}/Evidence`, { method: 'POST', body: form });
      await refresh();
      message.success(tx.common.done);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };
  return (
    <>
    <IdentityCheckViewModal requestId={identity} onClose={() => setIdentity(null)} />
    <BankAccountViewModal requestId={bank} onClose={() => setBank(null)} />
    <ClientTable<ChangeRequestView> {...listProps} rowKey={(r) => r.request.id} size="small" loading={loading} dataSource={rows} columns={[
      ...(own ? [] : [{ title: tx.self.employee, render: (_: unknown, r: ChangeRequestView) => `${r.employeeCode} – ${r.employeeName}` }]),
      {
        title: tx.self.requests, render: (_, r) => (
          <Space direction="vertical" size={2}>
            {/* Xác thực CCCD (bước 6): dữ liệu QR, chỗ khác hồ sơ, ảnh thẻ theo quyền. */}
            {r.identityCheck && <Button size="small" type="link" style={{ padding: 0 }} onClick={() => setIdentity(r.request.id)}>{tx.self.identity.open}</Button>}
            {/* Tài khoản nhận lương (bước 7): người duyệt xem tài khoản, cảnh báo tên chủ TK. */}
            {r.bankAccount && <Button size="small" type="link" style={{ padding: 0 }} onClick={() => setBank(r.request.id)}>{tx.self.bank.open}</Button>}
            <ChangeItems items={r.items} />
          </Space>
        ),
      },
      { title: tx.self.reason, render: (_, r) => r.request.reason },
      {
        title: tx.self.evidence, width: 170, render: (_, r) => r.evidenceFileName
          ? <Button size="small" type="link" onClick={() => void downloadFile(`/api/v1/Employee_Change_Request/${r.request.id}/Evidence`, r.evidenceFileName!)}>{r.evidenceFileName}</Button>
          : r.needsEvidence ? <Tag color="orange">{tx.self.needsEvidence}</Tag> : null,
      },
      { title: tx.common.status, width: 160, render: (_, r) => <><StatusTag status={r.request.status} /><WorkflowProgressButton resourceType="Employee_Change_Request" resourceId={r.request.id} /></> },
      { title: tx.self.createdAt, width: 140, render: (_, r) => formatDateTime(r.request.createdAt) },
      {
        title: '', width: 300, render: (_, r) => own && r.request.status === 'Draft' && (
          <Space wrap>
            {/* Đề nghị xác thực CCCD: trường và chứng từ (ảnh thẻ) do hệ thống lập – không sửa tay; muốn làm lại thì hủy và gửi ảnh mới. */}
            {!r.identityCheck && <>
              {!r.bankAccount && <Button size="small" onClick={() => onEdit?.(r)}>{tx.common.edit}</Button>}
              <Upload accept=".pdf,.png,.jpg,.jpeg" showUploadList={false} beforeUpload={(f) => { void upload(r, f); return false; }}>
                <Button size="small">{tx.self.uploadEvidence}</Button>
              </Upload>
            </>}
            <SubmitButton resourceType="Employee_Change_Request" onConfirm={() => submit.mutate(r)} />
            <ConfirmButton title={`${tx.shared.cancel}?`} onConfirm={() => cancel.mutate(r)}>{tx.shared.cancel}</ConfirmButton>
          </Space>
        ),
      },
    ]} />
    </>
  );
}
