import { ReloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Button, Card, Checkbox, DatePicker, Form, Input, InputNumber, Select, Space, Table, TimePicker } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, toDateOnly } from '@/shared/dates';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useWorkShiftOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ExportButton, ListToolbar } from '@/shared/PageParts';
import { EmployeeMultiSelect, EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { ClientTable } from '@/shared/ClientTable';

type Shift = Schemas['WorkShiftDto'];
type Assignment = Schemas['ShiftAssignmentDto'];

interface ShiftValues {
  code: string;
  name: string;
  startTime: Dayjs | null;
  endTime: Dayjs | null;
  crossesMidnight: boolean;
  breakMinutes: number;
}

const required = [{ required: true, message: vi.common.required }];
/** "08:00:00" ⇄ Dayjs (giờ trong ngày, không múi giờ). */
const fromTime = (t: string) => dayjs(`2000-01-01T${t}`);
const toTime = (d: Dayjs | null) => (d ? d.format('HH:mm:ss') : '');
const shortTime = (t: string) => t.slice(0, 5);

/** FR-TIME-001: danh mục ca (thường/qua đêm, nghỉ giữa ca). */
export function WorkShiftsPage() {
  const { can } = useAuth();
  const list = useListState();
  const [editing, setEditing] = useState<Shift | null | undefined>(undefined);
  const q = useQuery({
    queryKey: ['workShift', 'list', list.query],
    queryFn: () => unwrap(api.GET('/api/v1/Work_Shift', { params: { query: list.query } })),
  });
  const toBody = (v: ShiftValues) => ({
    code: v.code, name: v.name, startTime: toTime(v.startTime), endTime: toTime(v.endTime), crossesMidnight: v.crossesMidnight, breakMinutes: v.breakMinutes ?? 0,
  });
  return (
    <Card title={vi.time.shifts}>
      <ListToolbar list={list} fields={q.data?.fields} onSearch={list.setSearch} onReload={() => void q.refetch()} exportType="Work_Shift" exportParams={list.query} onCreate={can(P.workShift.manage) ? () => setEditing(null) : undefined} />
      <Table<Shift>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 120 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.time.startTime, dataIndex: 'startTime', width: 100, render: shortTime },
          { title: vi.time.endTime, dataIndex: 'endTime', width: 100, render: shortTime },
          { title: vi.time.crossesMidnight, dataIndex: 'crossesMidnight', width: 100, render: (b: boolean) => (b ? vi.common.yes : '') },
          { title: vi.time.breakMinutes, dataIndex: 'breakMinutes', width: 150 },
          { title: '', width: 90, render: (_, s) => can(P.workShift.manage) && <Button size="small" onClick={() => setEditing(s)}>{vi.common.edit}</Button> },
        ], q.data)}
      />
      <EntityFormModal<Shift, ShiftValues>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.time.shift.toLowerCase()}`}
        entity={editing}
        defaults={{ crossesMidnight: false, breakMinutes: 60 }}
        toValues={(s) => ({ code: s.code, name: s.name, startTime: fromTime(s.startTime), endTime: fromTime(s.endTime), crossesMidnight: s.crossesMidnight, breakMinutes: s.breakMinutes })}
        create={(v) => unwrap(api.POST('/api/v1/Work_Shift', { body: toBody(v) }))}
        update={(s, v, rv) => unwrap(api.PATCH('/api/v1/Work_Shift/{id}', { params: { path: { id: s.id } }, body: toBody(v), headers: ifMatch(rv) }))}
        reload={async (id) => {
          const all = await unwrap(api.GET('/api/v1/Work_Shift', { params: { query: { Page_Size: 200 } } }));
          const found = all.items.find((x) => x.id === id);
          if (!found) throw new Error(vi.common.notFound);
          return found;
        }}
        compare={[
          { name: 'code', label: vi.common.code },
          { name: 'name', label: vi.common.name },
          { name: 'startTime', label: vi.time.startTime, format: (v) => (v ? (v as Dayjs).format('HH:mm') : '—') },
          { name: 'endTime', label: vi.time.endTime, format: (v) => (v ? (v as Dayjs).format('HH:mm') : '—') },
          { name: 'crossesMidnight', label: vi.time.crossesMidnight },
          { name: 'breakMinutes', label: vi.time.breakMinutes },
        ]}
        invalidate={[['workShift']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            {editing && <p style={{ color: '#888' }}>{vi.time.shiftHint}</p>}
            <Form.Item name="code" label={vi.common.code} rules={required}><Input /></Form.Item>
            <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
            <Space>
              <Form.Item name="startTime" label={vi.time.startTime} rules={required}><TimePicker format="HH:mm" minuteStep={5} /></Form.Item>
              <Form.Item name="endTime" label={vi.time.endTime} rules={required}><TimePicker format="HH:mm" minuteStep={5} /></Form.Item>
              <Form.Item name="breakMinutes" label={vi.time.breakMinutes}><InputNumber min={0} /></Form.Item>
            </Space>
            <Form.Item name="crossesMidnight" valuePropName="checked"><Checkbox>{vi.time.crossesMidnight}</Checkbox></Form.Item>
          </>
        )}
      </EntityFormModal>
    </Card>
  );
}

/** Lịch làm việc: phân ca nhiều người theo khoảng ngày (gồm hai đầu), hủy phân ca (không xóa). */
export function SchedulePage() {
  const { can } = useAuth();
  const canManage = can(P.shiftAssignment.manage);
  const shifts = useWorkShiftOptions();
  const [employeeId, setEmployeeId] = useState<string | null>(null);
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('week'), dayjs().endOf('week')]);
  const [assigning, setAssigning] = useState(false);

  const q = useQuery({
    queryKey: ['shiftAssignment', employeeId, toDateOnly(range[0]), toDateOnly(range[1])],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Shift_Assignment', {
        params: { query: { ...(employeeId ? { Employee_ID: employeeId } : {}), From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '' } },
      })),
  });

  const cancel = useApiMutation(
    (a: Assignment) => unwrap(api.POST('/api/v1/Shift_Assignment/{id}/Cancel', { params: { path: { id: a.id } }, headers: ifMatch(a.rowVersion) })),
    { invalidate: [['shiftAssignment']] },
  );

  return (
    <Card title={vi.time.schedule} extra={canManage && <Button type="primary" onClick={() => setAssigning(true)}>{vi.time.assign}</Button>}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <div style={{ width: 260 }}><EmployeeSelect value={employeeId} onChange={setEmployeeId} /></div>
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
        </div>
        <div className="ems-toolbar-actions">
          <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{vi.common.reload}</Button>
          <ExportButton type="Shift_Assignment" params={{ Employee_ID: employeeId, From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} />
        </div>
      </div>
      <ClientTable<Assignment>
        rowKey="id"
        loading={q.isFetching}
        dataSource={[...(q.data ?? [])].sort((a, b) => a.workDate.localeCompare(b.workDate))}
        pageSize={50}
        columns={[
          { title: vi.time.workDate, dataIndex: 'workDate', width: 120, render: formatDate },
          { title: vi.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
          { title: vi.time.shift, dataIndex: 'workShiftId', render: (id: string) => shifts.name(id) },
          { title: vi.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
          {
            title: '',
            width: 90,
            render: (_, a) => canManage && a.status === 'Planned' && (
              <ConfirmButton title={`${vi.shared.cancel}?`} danger onConfirm={() => cancel.mutate(a)}>{vi.shared.cancel}</ConfirmButton>
            ),
          },
        ]}
      />
      <FormModal<{ employeeIds: string[]; workShiftId: string; range: [Dayjs, Dayjs] }>
        open={assigning}
        title={vi.time.assign}
        onSubmit={async (v) => {
          const rows = await unwrap(api.POST('/api/v1/Shift_Assignment', {
            body: { employeeIds: v.employeeIds, workShiftId: v.workShiftId, fromDate: toDateOnly(v.range[0]) ?? '', toDate: toDateOnly(v.range[1]) ?? '' },
          }));
          return `${vi.common.saved} (${rows.length})`;
        }}
        invalidate={[['shiftAssignment']]}
        onClose={() => setAssigning(false)}
      >
        <Form.Item name="employeeIds" label={vi.time.employees} rules={required}>
          <EmployeeMultiSelect />
        </Form.Item>
        <Form.Item name="workShiftId" label={vi.time.shift} rules={required}>
          <Select showSearch filterOption={filterOption} options={shifts.options} />
        </Form.Item>
        <Form.Item name="range" label={vi.time.dateRange} rules={required}>
          <DatePicker.RangePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
        </Form.Item>
      </FormModal>
    </Card>
  );
}
