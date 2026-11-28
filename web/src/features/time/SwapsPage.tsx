import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Input, Radio, Select, Space, Tabs } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, todayDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { ConfirmButton } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { ClientTable } from '@/shared/ClientTable';

type Swap = Schemas['ShiftSwapViewDto'];
const s = vi.time.swap;
const required = [{ required: true, message: vi.common.required }];
const shiftText = (x?: Schemas['SwapShiftInfoDto'] | null) => (x ? `${formatDate(x.workDate)} · ${x.shiftCode}` : '');

/** Đổi ca / nhờ làm thay (chốt 2026-11-14): đồng nghiệp đồng ý → trưởng khoa duyệt qua SYS → lịch làm việc cập nhật. */
export function SwapsPage() {
  const { can } = useAuth();
  return (
    <Card title={s.title}>
      <Tabs items={[
        ...(can(P.shiftSwap.create) ? [{ key: 'mine', label: s.mine, children: <MySwaps /> }] : []),
        ...(can(P.shiftSwap.read) ? [{ key: 'all', label: s.department, children: <SwapTable query="all" /> }] : []),
      ]} />
    </Card>
  );
}

function MySwaps() {
  const { me } = useAuth();
  const [shift, setShift] = useState<Schemas['ShiftAssignmentDto'] | null>(null);
  const today = todayDateOnly();
  const upcoming = useQuery({
    queryKey: ['swap', 'myShifts', me?.employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Shift_Assignment', {
      params: { query: { Employee_ID: me!.employeeId!, From: today, To: dayjs(today).add(45, 'day').format('YYYY-MM-DD') } },
    })),
    enabled: !!me?.employeeId,
  });
  if (!me?.employeeId) return <Alert type="info" showIcon message={s.noEmployee} />;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Card size="small" title={s.myShifts}>
        {upcoming.error && <Alert type="error" showIcon message={errorMessage(upcoming.error)} />}
        <ClientTable<Schemas['ShiftAssignmentDto']>
          rowKey="id" size="small" loading={upcoming.isFetching} pageSize={10}
          dataSource={(upcoming.data ?? []).filter((a) => a.status === 'Planned')}
          columns={[
            { title: s.date, dataIndex: 'workDate', render: (v: string) => formatDate(v) },
            { title: s.shift, dataIndex: 'workShiftId', render: (_: string, a) => <ShiftName id={a.workShiftId} /> },
            { title: '', render: (_, a) => <Button size="small" onClick={() => setShift(a)}>{s.request}</Button> },
          ]}
        />
      </Card>
      <SwapTable query="mine" />
      <CreateSwap shift={shift} onClose={() => setShift(null)} />
    </Space>
  );
}

function ShiftName({ id }: { id: string }) {
  const q = useQuery({ queryKey: ['swap', 'shifts'], queryFn: () => unwrap(api.GET('/api/v1/Work_Shift', { params: { query: { Page_Size: 200 } } })), staleTime: 60_000 });
  const shift = q.data?.items.find((x) => x.id === id);
  return <>{shift ? `${shift.code} · ${shift.name}` : ''}</>;
}

function CreateSwap({ shift, onClose }: { shift: Schemas['ShiftAssignmentDto'] | null; onClose: () => void }) {
  const candidates = useQuery({
    queryKey: ['swap', 'candidates', shift?.id],
    queryFn: () => unwrap(api.GET('/api/v1/Shift_Swap_Request/Candidates', { params: { query: { Shift_Assignment_ID: shift!.id } } })),
    enabled: shift !== null,
  });
  return (
    <FormModal<{ type: string; counterpartEmployeeId: string; counterpartAssignmentId?: string; reason: string }> open={shift !== null}
      title={shift ? `${s.request} · ${formatDate(shift.workDate)}` : ''} initialValues={{ type: 'Cover' }}
      onSubmit={(v) => unwrap(api.POST('/api/v1/Shift_Swap_Request', { body: {
        type: v.type, shiftAssignmentId: shift!.id, counterpartEmployeeId: v.counterpartEmployeeId,
        counterpartAssignmentId: v.type === 'Swap' ? v.counterpartAssignmentId ?? null : null, reason: v.reason,
      } }))}
      invalidate={[['swap']]} onClose={onClose}>
      {(form) => {
        const type = Form.useWatch('type', form);
        const who = Form.useWatch('counterpartEmployeeId', form);
        const colleague = candidates.data?.find((c) => c.employeeId === who);
        return (
          <>
            <Form.Item name="type" label={s.type}>
              <Radio.Group options={[{ value: 'Cover', label: s.types.Cover }, { value: 'Swap', label: s.types.Swap }]} />
            </Form.Item>
            <Form.Item name="counterpartEmployeeId" label={s.colleague} rules={required}>
              <Select showSearch optionFilterProp="label" loading={candidates.isFetching}
                options={(candidates.data ?? []).map((c) => ({ value: c.employeeId, label: `${c.code} ${c.name}` }))} />
            </Form.Item>
            {type === 'Swap' && (
              <Form.Item name="counterpartAssignmentId" label={s.theirShift} rules={required}>
                <Select options={(colleague?.shifts ?? []).map((x) => ({ value: x.assignmentId, label: shiftText(x) }))} />
              </Form.Item>
            )}
            <Form.Item name="reason" label={vi.shared.reason} rules={required}><Input.TextArea rows={2} /></Form.Item>
          </>
        );
      }}
    </FormModal>
  );
}

function SwapTable({ query }: { query: 'mine' | 'all' }) {
  const q = useQuery({
    queryKey: ['swap', query],
    queryFn: () => unwrap(query === 'mine' ? api.GET('/api/v1/Shift_Swap_Request/Mine') : api.GET('/api/v1/Shift_Swap_Request', { params: { query: {} } })),
  });
  const respond = useApiMutation(
    (x: { swap: Swap; accept: boolean }) => unwrap(api.POST('/api/v1/Shift_Swap_Request/{id}/Respond', {
      params: { path: { id: x.swap.request.id } }, body: { accept: x.accept }, headers: ifMatch(x.swap.request.rowVersion),
    })),
    { invalidate: [['swap']] },
  );
  const cancel = useApiMutation(
    (x: Swap) => unwrap(api.POST('/api/v1/Shift_Swap_Request/{id}/Cancel', { params: { path: { id: x.request.id } }, headers: ifMatch(x.request.rowVersion) })),
    { invalidate: [['swap']] },
  );
  return (
    <Card size="small" title={query === 'mine' ? s.myRequests : s.department}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable<Swap>
        toolbar="full"
        onReload={() => void q.refetch()}
        exportType={query === 'all' ? 'Shift_Swap_Request' : undefined}
        rowKey={(x) => x.request.id} size="small" loading={q.isFetching} dataSource={q.data ?? []} pageSize={20}
        columns={[
          { title: s.type, render: (_, x) => s.types[x.request.type] ?? x.request.type },
          { title: s.requester, render: (_, x) => `${x.requesterName} (${shiftText(x.requesterShift)})` },
          { title: s.colleague, render: (_, x) => `${x.counterpartName}${x.counterpartShift ? ` (${shiftText(x.counterpartShift)})` : ''}` },
          { title: vi.shared.reason, render: (_, x) => x.request.reason },
          { title: vi.common.status, render: (_, x) => <StatusTag status={x.request.status} /> },
          {
            title: '',
            render: (_, x) => (
              <Space>
                {x.iAmCounterpart && x.request.status === 'Pending_Counterpart' && (
                  <>
                    <ConfirmButton title={`${s.accept}?`} onConfirm={() => respond.mutate({ swap: x, accept: true })}>{s.accept}</ConfirmButton>
                    <ConfirmButton title={`${s.decline}?`} onConfirm={() => respond.mutate({ swap: x, accept: false })}>{s.decline}</ConfirmButton>
                  </>
                )}
                {x.iAmRequester && x.request.status === 'Pending_Counterpart' && (
                  <ConfirmButton title={`${vi.common.cancel}?`} onConfirm={() => cancel.mutate(x)}>{vi.common.cancel}</ConfirmButton>
                )}
              </Space>
            ),
          },
        ]}
      />
    </Card>
  );
}
