import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Checkbox, DatePicker, Form, Input, InputNumber, Select, Space, Table } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, formatDateTime, toDateOnly, toIsoOffset } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useDepartmentOptions, useUserOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { eligibilityOf, EligibilityView, NotEligibleAlert, type EligibilityResult } from './Eligibility';
import { ClientTable } from '@/shared/ClientTable';
import { tx } from '@/i18n';

type Equipment = Schemas['EquipmentDto'];
type Assignment = Schemas['EquipmentAssignmentDto'];
type Booking = Schemas['EquipmentBookingDto'];
type Maintenance = Schemas['MaintenanceRequestDto'];

const range = [{ required: true, message: tx.common.required }];
const RANGE_FORMAT = 'DD/MM/YYYY HH:mm';

/** FR-AST-002/003: bàn giao, điều chuyển, cho mượn – người nhận xác nhận; thu hồi. */
export function AssignmentsTab({ equipment }: { equipment: Equipment }) {
  const { can, me } = useAuth();
  // Người nhận xác nhận: nhân viên được giao; bàn giao cho đơn vị thì trưởng đơn vị (web không biết – để máy chủ kiểm).
  const isReceiver = (a: { employeeId?: string | null }) => !a.employeeId || a.employeeId === me?.employeeId;
  const canManage = can(P.equipmentAssignment.manage);
  const departments = useDepartmentOptions();
  const [creating, setCreating] = useState(false);
  const [returning, setReturning] = useState<Assignment | null>(null);
  const key = ['equipment', 'assignments', equipment.id];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Equipment/{id}/Assignments', { params: { path: { id: equipment.id } } })),
  });

  const act = useApiMutation(
    ({ a, action }: { a: Assignment; action: 'Accept' | 'Cancel' }) =>
      action === 'Accept'
        ? unwrap(api.POST('/api/v1/Equipment_Assignment/{id}/Accept', { params: { path: { id: a.id } }, headers: ifMatch(a.rowVersion) }))
        : unwrap(api.POST('/api/v1/Equipment_Assignment/{id}/Cancel', { params: { path: { id: a.id } }, headers: ifMatch(a.rowVersion) })),
    { invalidate: [key] },
  );

  return (
    <>
      {canManage && equipment.lifecycleStatus === 'Active' && (
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>
          {tx.ast.newAssignment}
        </Button>
      )}
      <ClientTable<Assignment>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: tx.ast.department, dataIndex: 'departmentId', render: (id: string) => departments.name(id) },
          { title: tx.ast.holder, dataIndex: 'employeeId', render: (id: string | null) => <EmployeeName id={id} /> },
          { title: tx.ast.startAt, dataIndex: 'startAt', width: 140, render: formatDateTime },
          { title: tx.ast.endAt, dataIndex: 'endAt', width: 140, render: formatDateTime },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} labels={tx.shared.assignmentStatus} /> },
          {
            title: tx.common.actions,
            width: 220,
            render: (_, a) => (
              <Space wrap>
                {a.status === 'Pending_Acceptance' && (
                  <>
                    {isReceiver(a) && <ConfirmButton title={tx.ast.accept} onConfirm={() => act.mutate({ a, action: 'Accept' })}>
                      {tx.ast.accept}
                    </ConfirmButton>}
                    {canManage && (
                      <ConfirmButton title={tx.shared.cancel} danger onConfirm={() => act.mutate({ a, action: 'Cancel' })}>
                        {tx.shared.cancel}
                      </ConfirmButton>
                    )}
                  </>
                )}
                {a.status === 'Active' && canManage && (
                  <Button size="small" onClick={() => setReturning(a)}>
                    {tx.ast.returnBack}
                  </Button>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<{ departmentId: string; employeeId: string | null; range: [Dayjs, Dayjs | null] }>
        open={creating}
        title={tx.ast.newAssignment}
        initialValues={{ range: [dayjs(), null] }}
        onSubmit={(v) =>
          unwrap(
            api.POST('/api/v1/Equipment/{id}/Assignments', {
              params: { path: { id: equipment.id } },
              body: {
                departmentId: v.departmentId,
                employeeId: v.employeeId ?? null,
                startAt: toIsoOffset(v.range[0]) ?? '',
                endAt: toIsoOffset(v.range[1]),
              },
            }),
          )
        }
        invalidate={[key]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="departmentId" label={tx.ast.department} rules={range}>
          <Select showSearch filterOption={filterOption} options={departments.options} />
        </Form.Item>
        <Form.Item name="employeeId" label={tx.ast.holder}>
          <EmployeeSelect />
        </Form.Item>
        <Form.Item name="range" label={`${tx.ast.startAt} – ${tx.ast.endAt}`} rules={range}>
          <DatePicker.RangePicker showTime={{ format: 'HH:mm' }} format={RANGE_FORMAT} allowEmpty={[false, true]} style={{ width: '100%' }} />
        </Form.Item>
      </FormModal>
      <FormModal<{ endAt: Dayjs | null }>
        open={returning !== null}
        title={tx.ast.returnBack}
        onSubmit={(v) =>
          unwrap(
            api.POST('/api/v1/Equipment_Assignment/{id}/Return', {
              params: { path: { id: returning!.id } },
              body: { endAt: toIsoOffset(v.endAt) },
              headers: ifMatch(returning!.rowVersion),
            }),
          )
        }
        invalidate={[key]}
        onClose={() => setReturning(null)}
      >
        <Form.Item name="endAt" label={tx.ast.endAt} extra={tx.labels.deTrongThoiDiemHienTai}>
          <DatePicker showTime={{ format: 'HH:mm' }} format={RANGE_FORMAT} style={{ width: '100%' }} />
        </Form.Item>
      </FormModal>
    </>
  );
}

/** API-AST-07/08: đặt lịch và bắt đầu dùng đều kiểm tra điều kiện; bị chặn thì hiện lý do. */
export function BookingsTab({ equipment }: { equipment: Equipment }) {
  const { can, me } = useAuth();
  // Lịch của mình: AST.EquipmentBooking.Create; lịch của người khác: AST.EquipmentBooking.Manage (máy chủ kiểm như vậy).
  const canAct = (b: { requestedByUserId: string }) => (b.requestedByUserId === me?.userId ? can(P.booking.create) : can(P.booking.manage));
  const users = useUserOptions();
  const [creating, setCreating] = useState(false);
  const [blocked, setBlocked] = useState<EligibilityResult | null>(null);
  const key = ['equipment', 'bookings', equipment.id];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Equipment/{id}/Bookings', { params: { path: { id: equipment.id } } })),
  });

  const act = useApiMutation(
    async ({ b, action }: { b: Booking; action: 'Start' | 'Complete' | 'Cancel' }) => {
      setBlocked(null);
      const opts = { params: { path: { id: b.id } }, headers: ifMatch(b.rowVersion) };
      try {
        if (action === 'Start') return await unwrap(api.POST('/api/v1/Equipment_Booking/{id}/Start', opts));
        if (action === 'Complete') return await unwrap(api.POST('/api/v1/Equipment_Booking/{id}/Complete', opts));
        return await unwrap(api.POST('/api/v1/Equipment_Booking/{id}/Cancel', opts));
      } catch (e) {
        setBlocked(eligibilityOf(e));
        throw e;
      }
    },
    { invalidate: [key, ['equipment', 'eligibilityLogs', equipment.id]] },
  );

  return (
    <>
      {can(P.booking.create) && equipment.lifecycleStatus === 'Active' && (
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>
          {tx.ast.newBooking}
        </Button>
      )}
      {blocked && (
        <div style={{ marginBottom: 12 }}>
          <NotEligibleAlert result={blocked} />
        </div>
      )}
      <ClientTable<Booking>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: tx.ast.startAt, dataIndex: 'startAt', width: 150, render: formatDateTime },
          { title: tx.ast.endAt, dataIndex: 'endAt', width: 150, render: formatDateTime },
          { title: tx.ast.requestedBy, dataIndex: 'requestedByUserId', render: (id: string) => users.name(id) || shortId(id) },
          { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.common.actions,
            width: 260,
            render: (_, b) => (
              <Space wrap>
                {b.status === 'Booked' && canAct(b) && (
                  <>
                    <ConfirmButton title={`${tx.shared.start}?`} onConfirm={() => act.mutate({ b, action: 'Start' })}>
                      {tx.shared.start}
                    </ConfirmButton>
                    <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => act.mutate({ b, action: 'Cancel' })}>
                      {tx.shared.cancel}
                    </ConfirmButton>
                  </>
                )}
                {b.status === 'In_Use' && canAct(b) && (
                  <ConfirmButton title={`${tx.shared.complete}?`} onConfirm={() => act.mutate({ b, action: 'Complete' })}>
                    {tx.shared.complete}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<{ range: [Dayjs, Dayjs] }>
        open={creating}
        title={tx.ast.newBooking}
        extra={<Alert type="info" showIcon message={tx.ast.notEligibleHint} style={{ marginBottom: 12 }} />}
        onSubmit={async (v) => {
          setBlocked(null);
          try {
            await unwrap(
              api.POST('/api/v1/Equipment_Booking', {
                body: { equipmentId: equipment.id, startAt: toIsoOffset(v.range[0]) ?? '', endAt: toIsoOffset(v.range[1]) ?? '' },
              }),
            );
          } catch (e) {
            setBlocked(eligibilityOf(e));
            throw e;
          }
        }}
        invalidate={[key, ['equipment', 'eligibilityLogs', equipment.id]]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="range" label={tx.ast.useRange} rules={range}>
          <DatePicker.RangePicker showTime={{ format: 'HH:mm' }} format={RANGE_FORMAT} style={{ width: '100%' }} />
        </Form.Item>
      </FormModal>
    </>
  );
}

/** FR-AST-004/005: báo hỏng (dừng ngay), bảo trì phòng ngừa; hoàn thành có kết quả và xác nhận khôi phục. */
export function MaintenanceTab({ equipment }: { equipment: Equipment }) {
  const { can } = useAuth();
  const canProcess = can(P.maintenance.process);
  const [creating, setCreating] = useState(false);
  const [completing, setCompleting] = useState<Maintenance | null>(null);
  const key = ['equipment', 'maintenance', equipment.id];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Equipment/{id}/Maintenance_Requests', { params: { path: { id: equipment.id } } })),
  });

  const act = useApiMutation(
    ({ m, action }: { m: Maintenance; action: 'Start' | 'Cancel' }) =>
      action === 'Start'
        ? unwrap(api.POST('/api/v1/Maintenance_Request/{id}/Start', { params: { path: { id: m.id } }, headers: ifMatch(m.rowVersion) }))
        : unwrap(api.POST('/api/v1/Maintenance_Request/{id}/Cancel', { params: { path: { id: m.id } }, headers: ifMatch(m.rowVersion) })),
    { invalidate: [key, ['equipment', 'detail', equipment.id], ['equipment', 'list']] },
  );

  return (
    <>
      {can(P.maintenance.create) && equipment.lifecycleStatus === 'Active' && (
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>
          {tx.ast.newMaintenance}
        </Button>
      )}
      <ClientTable<Maintenance>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: tx.ast.maintenanceType, dataIndex: 'type', render: (t: string) => tx.ast.maintenanceTypes[t] ?? t },
          { title: tx.shared.dueDate, dataIndex: 'dueDate', width: 110, render: formatDate },
          { title: tx.shared.result, dataIndex: 'result' },
          { title: tx.shared.cost, dataIndex: 'cost', width: 120, render: (c: number | null) => formatAmount(c) },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          { title: tx.common.createdAt, dataIndex: 'createdAt', width: 140, render: formatDateTime },
          {
            title: tx.common.actions,
            width: 240,
            render: (_, m) =>
              canProcess && (
                <Space wrap>
                  {m.status === 'Open' && (
                    <>
                      <ConfirmButton title={`${tx.shared.start}?`} onConfirm={() => act.mutate({ m, action: 'Start' })}>
                        {tx.shared.start}
                      </ConfirmButton>
                      <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => act.mutate({ m, action: 'Cancel' })}>
                        {tx.shared.cancel}
                      </ConfirmButton>
                    </>
                  )}
                  {(m.status === 'Open' || m.status === 'In_Progress') && (
                    <Button size="small" type="primary" onClick={() => setCompleting(m)}>
                      {tx.shared.complete}
                    </Button>
                  )}
                </Space>
              ),
          },
        ]}
      />
      <FormModal<{ type: 'Preventive' | 'Breakdown'; dueDate: Dayjs | null }>
        open={creating}
        title={tx.ast.newMaintenance}
        initialValues={{ type: 'Breakdown' }}
        extra={<Alert type="warning" showIcon message={tx.ast.breakdownHint} style={{ marginBottom: 12 }} />}
        onSubmit={(v) =>
          unwrap(
            api.POST('/api/v1/Equipment/{id}/Maintenance_Requests', {
              params: { path: { id: equipment.id } },
              body: { type: v.type, dueDate: toDateOnly(v.dueDate) },
            }),
          )
        }
        invalidate={[key, ['equipment', 'detail', equipment.id], ['equipment', 'list']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="type" label={tx.ast.maintenanceType} rules={range}>
          <Select options={Object.entries(tx.ast.maintenanceTypes).filter(([value]) => value !== 'Recertification').map(([value, label]) => ({ value, label }))} />
        </Form.Item>
        <Form.Item name="dueDate" label={tx.shared.dueDate}>
          <DatePicker format="DD/MM/YYYY" />
        </Form.Item>
      </FormModal>
      <FormModal<{ result: string; cost: number | null; restored: boolean }>
        open={completing !== null}
        title={`${tx.shared.complete} · ${completing ? tx.ast.maintenanceTypes[completing.type] : ''}`}
        initialValues={{ restored: true }}
        onSubmit={(v) =>
          unwrap(
            api.POST('/api/v1/Maintenance_Request/{id}/Complete', {
              params: { path: { id: completing!.id } },
              body: { result: v.result, cost: v.cost ?? null, restored: v.restored },
              headers: ifMatch(completing!.rowVersion),
            }),
          )
        }
        invalidate={[key, ['equipment', 'detail', equipment.id], ['equipment', 'list']]}
        onClose={() => setCompleting(null)}
      >
        <Form.Item name="result" label={tx.shared.result} rules={[{ required: true, whitespace: true, message: tx.common.required }]}>
          <Input.TextArea rows={3} />
        </Form.Item>
        <Form.Item name="cost" label={tx.shared.cost}>
          <InputNumber min={0} style={{ width: 200 }} />
        </Form.Item>
        <Form.Item name="restored" valuePropName="checked">
          <Checkbox>{tx.ast.restored}</Checkbox>
        </Form.Item>
      </FormModal>
    </>
  );
}

/** Lý do trong nhật ký được lưu dạng JSON [{code, message,…}] → các câu thông báo. */
export function reasonText(raw: string | null | undefined): string {
  if (!raw) return '';
  try {
    const parsed: unknown = JSON.parse(raw);
    if (Array.isArray(parsed)) {
      return parsed.map((r) => (r && typeof r === 'object' && 'message' in r ? String((r as { message: unknown }).message) : String(r))).join(' · ');
    }
  } catch {
    /* không phải JSON */
  }
  return raw;
}

/** API-EQC-07: đánh giá điều kiện tại một khoảng sử dụng + nhật ký đánh giá (BR-EQC-06). */
export function EligibilityTab({ equipment }: { equipment: Equipment }) {
  const list = useListState(10);
  const [result, setResult] = useState<EligibilityResult | null>(null);
  const [form] = Form.useForm<{ range: [Dayjs, Dayjs] }>();
  const key = ['equipment', 'eligibilityLogs', equipment.id];

  const logs = useQuery({
    queryKey: [...key, list.query],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Equipment/{id}/Eligibility_Logs', { params: { path: { id: equipment.id }, query: list.query } })),
  });

  const evaluate = useApiMutation(
    (v: { range: [Dayjs, Dayjs] }) =>
      unwrap(
        api.POST('/api/v1/Equipment/{id}/Evaluate_Eligibility', {
          params: { path: { id: equipment.id } },
          body: { useFrom: toIsoOffset(v.range[0]) ?? '', useTo: toIsoOffset(v.range[1]) ?? '' },
        }),
      ),
    { invalidate: [key], onSuccess: setResult },
  );

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Form form={form} layout="inline" initialValues={{ range: [dayjs(), dayjs().add(1, 'hour')] }}
        onFinish={(v) => evaluate.mutate(v)}>
        <Form.Item name="range" label={tx.ast.useRange} rules={range}>
          <DatePicker.RangePicker showTime={{ format: 'HH:mm' }} format={RANGE_FORMAT} />
        </Form.Item>
        <Button type="primary" htmlType="submit" loading={evaluate.isPending}>
          {tx.ast.evaluate}
        </Button>
      </Form>
      {result && <EligibilityView result={result} />}
      <Table
        rowKey="id"
        size="small"
        loading={logs.isFetching}
        dataSource={logs.data?.items ?? []}
        pagination={list.pagination(logs.data)}
        columns={list.columns([
          { title: tx.ast.evaluatedAt, dataIndex: 'evaluatedAt', width: 140, render: formatDateTime },
          { title: tx.ast.startAt, dataIndex: 'useFrom', width: 140, render: formatDateTime },
          { title: tx.ast.endAt, dataIndex: 'useTo', width: 140, render: formatDateTime },
          { title: tx.shared.result, dataIndex: 'result', width: 150, render: (s: string) => <StatusTag status={s} /> },
          { title: tx.ast.reasons, dataIndex: 'reasons', render: (raw: string) => reasonText(raw) },
        ], logs.data)}
      />
    </Space>
  );
}
