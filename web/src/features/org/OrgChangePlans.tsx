import { useQuery } from '@tanstack/react-query';
import { Alert, Checkbox, DatePicker, Form, Input, Modal, Select, Space, Table, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { ifMatch, rawFetch } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { tx } from '@/i18n';
import { formatDate, toDateOnly } from '@/shared/dates';
import { filterOption, useDepartmentOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { SubmitButton } from '@/shared/SubmitButton';
import { useApiMutation } from '@/shared/useApiMutation';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';

// C4 (chốt 2026-12-12): đổi cấp trên / đổi tên / ngừng đơn vị đã thành lập qua phương án có duyệt và ngày hiệu lực.
// API mới chưa có trong schema.d.ts (sinh từ API đang chạy – chạy lại `npm run gen:api`), nên gọi bằng rawFetch với kiểu khai báo tại đây.

export type ChangeType = 'Reparent' | 'Rename' | 'Deactivate';

export interface ChangePlan {
  id: string;
  departmentId: string;
  type: ChangeType;
  newParentDepartmentId: string | null;
  newName: string | null;
  effectiveDate: string;
  reason: string;
  status: string;
  oldParentDepartmentId: string | null;
  oldName: string | null;
  appliedAt: string | null;
  note: string | null;
  rowVersion: string;
}

interface ChangePlanView {
  plan: ChangePlan;
  pendingApproval: boolean;
}

const RESOURCE = 'Organization_Change_Plan';
const OPEN = ['Draft', 'Approved'];

async function json<T>(path: string, init: RequestInit = {}): Promise<T> {
  const response = await rawFetch(path, { ...init, headers: { 'Content-Type': 'application/json', ...(init.headers ?? {}) } });
  return (await response.json()) as T;
}

/** Hộp lập phương án cho một đơn vị đang hoạt động. */
export function ChangePlanModal({ department, onClose }: { department: { id: string; code: string; name: string } | null; onClose: () => void }) {
  const [form] = Form.useForm<{ type: ChangeType; newParentDepartmentId?: string; newName?: string; effectiveDate: Dayjs; reason: string }>();
  const departments = useDepartmentOptions();
  const type = Form.useWatch('type', form);
  const create = useApiMutation(
    (v: { type: ChangeType; newParentDepartmentId?: string; newName?: string; effectiveDate: Dayjs; reason: string }) =>
      json<ChangePlanView>(`/api/v1/${RESOURCE}`, {
        method: 'POST',
        body: JSON.stringify({
          departmentId: department!.id,
          type: v.type,
          newParentDepartmentId: v.type === 'Reparent' ? (v.newParentDepartmentId ?? null) : null,
          newName: v.type === 'Rename' ? v.newName?.trim() : null,
          effectiveDate: toDateOnly(v.effectiveDate),
          reason: v.reason.trim(),
        }),
      }),
    {
      invalidate: [['orgChangePlan']],
      success: tx.department.planCreated,
      onSuccess: () => {
        form.resetFields();
        onClose();
      },
    },
  );

  return (
    <Modal
      open={department !== null}
      title={department ? `${tx.department.changePlan} – ${department.code} ${department.name}` : ''}
      okText={tx.common.save}
      confirmLoading={create.isPending}
      onOk={() => void form.validateFields().then((v) => create.mutate(v))}
      onCancel={onClose}
      destroyOnHidden
    >
      <Alert type="info" showIcon message={tx.department.changePlanHint} style={{ marginBottom: 16 }} />
      <Form form={form} layout="vertical" initialValues={{ type: 'Rename' }}>
        <Form.Item name="type" label={tx.department.changeType} rules={[{ required: true, message: tx.common.required }]}>
          <Select options={(['Reparent', 'Rename', 'Deactivate'] as const).map((v) => ({ value: v, label: tx.department.changeTypes[v] }))} />
        </Form.Item>
        {type === 'Reparent' && (
          <Form.Item name="newParentDepartmentId" label={tx.department.newParent}>
            <Select allowClear showSearch filterOption={filterOption} options={departments.options.filter((o) => o.value !== department?.id)} />
          </Form.Item>
        )}
        {type === 'Rename' && (
          <Form.Item name="newName" label={tx.department.newName} rules={[{ required: true, whitespace: true, message: tx.common.required }, { max: 200 }]}>
            <Input />
          </Form.Item>
        )}
        <Form.Item name="effectiveDate" label={tx.department.effectiveDate} rules={[{ required: true, message: tx.common.required }]}>
          <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
        </Form.Item>
        <Form.Item name="reason" label={tx.department.reason} rules={[{ required: true, whitespace: true, message: tx.common.required }, { max: 1000 }]}>
          <Input.TextArea rows={3} />
        </Form.Item>
      </Form>
    </Modal>
  );
}

/** Danh sách phương án (mặc định: chưa áp dụng), trình duyệt và hủy. */
export function ChangePlanList() {
  const { can } = useAuth();
  const departments = useDepartmentOptions();
  const [openOnly, setOpenOnly] = useState(true);
  const [cancelling, setCancelling] = useState<ChangePlan | null>(null);
  const [reason, setReason] = useState('');
  const q = useQuery({
    queryKey: ['orgChangePlan'],
    queryFn: () => json<ChangePlanView[]>(`/api/v1/${RESOURCE}`),
  });
  const submit = useApiMutation(
    (p: ChangePlan) => json<unknown>(`/api/v1/${RESOURCE}/${p.id}/Submit`, { method: 'POST' }),
    { invalidate: [['orgChangePlan'], ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );
  const cancel = useApiMutation(
    (v: { plan: ChangePlan; reason: string }) =>
      json<ChangePlanView>(`/api/v1/${RESOURCE}/${v.plan.id}/Cancel`, {
        method: 'POST',
        headers: ifMatch(v.plan.rowVersion),
        body: JSON.stringify({ reason: v.reason.trim() }),
      }),
    {
      invalidate: [['orgChangePlan']],
      success: tx.department.planCancelled,
      onSuccess: () => {
        setCancelling(null);
        setReason('');
      },
    },
  );

  const rows = (q.data ?? []).filter((r) => !openOnly || OPEN.includes(r.plan.status));
  const describe = (p: ChangePlan) => {
    const old = p.status === 'Applied' ? p : null;
    switch (p.type) {
      case 'Rename':
        return `${old?.oldName ? `${old.oldName} → ` : ''}${p.newName ?? ''}`;
      case 'Reparent':
        return `${old ? `${departments.name(p.oldParentDepartmentId) || '—'} → ` : ''}${departments.name(p.newParentDepartmentId) || '—'}`;
      default:
        return tx.department.changeTypes.Deactivate;
    }
  };

  return (
    <>
      <Space style={{ marginBottom: 16 }}>
        <Checkbox checked={openOnly} onChange={(e) => setOpenOnly(e.target.checked)}>
          {tx.department.openOnly}
        </Checkbox>
      </Space>
      <Table<ChangePlanView>
        rowKey={(r) => r.plan.id}
        loading={q.isFetching}
        dataSource={rows}
        pagination={{ pageSize: 20 }}
        scroll={{ x: 900 }}
        columns={[
          { title: tx.department.title, render: (_, r) => departments.name(r.plan.departmentId) },
          { title: tx.department.changeType, width: 150, render: (_, r) => tx.department.changeTypes[r.plan.type] ?? r.plan.type },
          { title: tx.department.change, render: (_, r) => describe(r.plan) },
          { title: tx.department.effectiveDate, width: 120, render: (_, r) => formatDate(r.plan.effectiveDate) },
          { title: tx.department.reason, render: (_, r) => r.plan.reason },
          {
            title: tx.common.status,
            width: 220,
            render: (_, r) => (
              <>
                <Tag color={r.plan.status === 'Failed' ? 'red' : r.plan.status === 'Applied' ? 'green' : r.plan.status === 'Approved' ? 'blue' : 'default'}>
                  {r.pendingApproval ? tx.department.pendingApproval : (tx.department.planStatuses[r.plan.status] ?? r.plan.status)}
                </Tag>
                {r.plan.status === 'Draft' && <WorkflowProgressButton resourceType={RESOURCE} resourceId={r.plan.id} />}
                {r.plan.note && <div style={{ fontSize: 12 }}>{r.plan.note}</div>}
              </>
            ),
          },
          {
            title: tx.common.actions,
            width: 220,
            render: (_, r) => (
              <Space wrap>
                {r.plan.status === 'Draft' && !r.pendingApproval && can(P.department.submit) && (
                  <SubmitButton resourceType={RESOURCE} onConfirm={() => submit.mutate(r.plan)} />
                )}
                {OPEN.includes(r.plan.status) && !r.pendingApproval && can(P.department.update) && (
                  <ConfirmButton title={`${tx.department.cancelPlan}?`} danger onConfirm={() => setCancelling(r.plan)}>
                    {tx.department.cancelPlan}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ]}
      />
      <Modal
        open={cancelling !== null}
        title={tx.department.cancelPlan}
        okButtonProps={{ danger: true, disabled: reason.trim().length === 0 }}
        confirmLoading={cancel.isPending}
        onOk={() => cancelling && cancel.mutate({ plan: cancelling, reason })}
        onCancel={() => setCancelling(null)}
      >
        <Input.TextArea rows={3} maxLength={1000} placeholder={tx.department.cancelReason} value={reason} onChange={(e) => setReason(e.target.value)} />
      </Modal>
    </>
  );
}
