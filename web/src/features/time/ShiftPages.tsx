import { ReloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, DatePicker, Form, Input, InputNumber, Radio, Select, Space, Table, Tabs, Tag, TimePicker } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, toDateOnly } from '@/shared/dates';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useWorkShiftOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ExportButton, ListToolbar } from '@/shared/PageParts';
import { DepartmentSelect, EmployeeMultiSelect, EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Shift = Schemas['WorkShiftDto'];
type Assignment = Schemas['ShiftAssignmentDto'];
type FixedSchedule = Schemas['WorkScheduleViewDto'];
const f = tx.time.fixed;
const KIND_COLOR: Record<string, string> = { Work: 'blue', Duty: 'purple', Overtime: 'orange' };

interface ShiftValues {
  code: string;
  name: string;
  startTime: Dayjs | null;
  endTime: Dayjs | null;
  crossesMidnight: boolean;
  breakMinutes: number;
}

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
    <Card title={tx.time.shifts}>
      <ListToolbar list={list} fields={q.data?.fields} onSearch={list.setSearch} onReload={() => void q.refetch()} exportType="Work_Shift" exportParams={list.query} onCreate={can(P.workShift.manage) ? () => setEditing(null) : undefined} />
      <Table<Shift>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.common.code, dataIndex: 'code', width: 120 },
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.time.startTime, dataIndex: 'startTime', width: 100, render: shortTime },
          { title: tx.time.endTime, dataIndex: 'endTime', width: 100, render: shortTime },
          { title: tx.time.crossesMidnight, dataIndex: 'crossesMidnight', width: 100, render: (b: boolean) => (b ? tx.common.yes : '') },
          { title: tx.time.breakMinutes, dataIndex: 'breakMinutes', width: 150 },
          { title: '', width: 90, render: (_, s) => can(P.workShift.manage) && <Button size="small" onClick={() => setEditing(s)}>{tx.common.edit}</Button> },
        ], q.data)}
      />
      <EntityFormModal<Shift, ShiftValues>
        open={editing !== undefined}
        title={editing ? `${tx.common.edit} ${editing.code}` : `${tx.common.create} ${tx.time.shift.toLowerCase()}`}
        entity={editing}
        defaults={{ crossesMidnight: false, breakMinutes: 60 }}
        toValues={(s) => ({ code: s.code, name: s.name, startTime: fromTime(s.startTime), endTime: fromTime(s.endTime), crossesMidnight: s.crossesMidnight, breakMinutes: s.breakMinutes })}
        create={(v) => unwrap(api.POST('/api/v1/Work_Shift', { body: toBody(v) }))}
        update={(s, v, rv) => unwrap(api.PATCH('/api/v1/Work_Shift/{id}', { params: { path: { id: s.id } }, body: toBody(v), headers: ifMatch(rv) }))}
        reload={async (id) => {
          const all = await unwrap(api.GET('/api/v1/Work_Shift', { params: { query: { Page_Size: 200 } } }));
          const found = all.items.find((x) => x.id === id);
          if (!found) throw new Error(tx.common.notFound);
          return found;
        }}
        compare={[
          { name: 'code', label: tx.common.code },
          { name: 'name', label: tx.common.name },
          { name: 'startTime', label: tx.time.startTime, format: (v) => (v ? (v as Dayjs).format('HH:mm') : '—') },
          { name: 'endTime', label: tx.time.endTime, format: (v) => (v ? (v as Dayjs).format('HH:mm') : '—') },
          { name: 'crossesMidnight', label: tx.time.crossesMidnight },
          { name: 'breakMinutes', label: tx.time.breakMinutes },
        ]}
        invalidate={[['workShift']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            {editing && <p style={{ color: 'var(--ems-text-secondary)' }}>{tx.time.shiftHint}</p>}
            <Form.Item name="code" label={tx.common.code} rules={required}><Input /></Form.Item>
            <Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item>
            <Space>
              <Form.Item name="startTime" label={tx.time.startTime} rules={required}><TimePicker format="HH:mm" minuteStep={5} /></Form.Item>
              <Form.Item name="endTime" label={tx.time.endTime} rules={required}><TimePicker format="HH:mm" minuteStep={5} /></Form.Item>
              <Form.Item name="breakMinutes" label={tx.time.breakMinutes}><InputNumber min={0} /></Form.Item>
            </Space>
            <Form.Item name="crossesMidnight" valuePropName="checked"><Checkbox>{tx.time.crossesMidnight}</Checkbox></Form.Item>
          </>
        )}
      </EntityFormModal>
    </Card>
  );
}

/** Lịch làm việc (2026-12-11): thẻ phân ca theo ngày (ca chính + ca làm thêm/trực bổ sung) và thẻ lịch cố định theo tuần. */
export function SchedulePage() {
  return (
    <Card title={tx.time.schedule}>
      <Tabs
        destroyOnHidden
        items={[
          { key: 'daily', label: f.tabDaily, children: <DailyAssignments /> },
          { key: 'fixed', label: f.tabFixed, children: <FixedSchedules /> },
        ]}
      />
    </Card>
  );
}

/** Phân ca nhiều người theo khoảng ngày (gồm hai đầu), hủy phân ca (không xóa). Mỗi ngày một ca chính + ca làm thêm/trực không chồng giờ. */
function DailyAssignments() {
  const { can } = useAuth();
  const canManage = can(P.shiftAssignment.manage);
  const shifts = useWorkShiftOptions();
  const [employeeId, setEmployeeId] = useState<string | null>(null);
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('week'), dayjs().endOf('week')]);
  const [assigning, setAssigning] = useState(false);
  // Loại ca (Làm / Trực / Làm thêm) – chỉ đọc được khi có quyền xem cấu hình lịch trực; thiếu quyền thì không hiện cột loại.
  const settings = useQuery({
    queryKey: ['roster', 'shiftSettings'],
    queryFn: () => unwrap(api.GET('/api/v1/Work_Shift_Setting')),
    enabled: can(P.roster.read),
  });
  const kindOf = (shiftId: string) => settings.data?.find((s) => s.shift.id === shiftId)?.kind ?? 'Work';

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
    <>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <div style={{ width: 260 }}><EmployeeSelect value={employeeId} onChange={setEmployeeId} /></div>
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
        </div>
        <div className="ems-toolbar-actions">
          <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{tx.common.reload}</Button>
          <ExportButton type="Shift_Assignment" params={{ Employee_ID: employeeId, From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} />
          {canManage && <Button type="primary" onClick={() => setAssigning(true)}>{tx.time.assign}</Button>}
        </div>
      </div>
      <ClientTable<Assignment>
        rowKey="id"
        loading={q.isFetching}
        dataSource={[...(q.data ?? [])].sort((a, b) => a.workDate.localeCompare(b.workDate))}
        pageSize={50}
        columns={[
          { title: tx.time.workDate, dataIndex: 'workDate', width: 120, render: formatDate },
          { title: tx.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
          { title: tx.time.shift, dataIndex: 'workShiftId', render: (id: string) => shifts.name(id) },
          ...(settings.data ? [{
            title: f.kind, dataIndex: 'workShiftId', key: 'kind', width: 130,
            render: (id: string) => { const k = kindOf(id); return <Tag color={KIND_COLOR[k]}>{tx.time.roster.kinds[k] ?? k}</Tag>; },
          }] : []),
          { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
          {
            title: '',
            width: 90,
            render: (_, a) => canManage && a.status === 'Planned' && (
              <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => cancel.mutate(a)}>{tx.shared.cancel}</ConfirmButton>
            ),
          },
        ]}
      />
      <FormModal<{ employeeIds: string[]; workShiftId: string; range: [Dayjs, Dayjs] }>
        open={assigning}
        title={tx.time.assign}
        onSubmit={async (v) => {
          const rows = await unwrap(api.POST('/api/v1/Shift_Assignment', {
            body: { employeeIds: v.employeeIds, workShiftId: v.workShiftId, fromDate: toDateOnly(v.range[0]) ?? '', toDate: toDateOnly(v.range[1]) ?? '' },
          }));
          return `${tx.common.saved} (${rows.length})`;
        }}
        invalidate={[['shiftAssignment']]}
        onClose={() => setAssigning(false)}
      >
        <Form.Item name="employeeIds" label={tx.time.employees} rules={required}>
          <EmployeeMultiSelect />
        </Form.Item>
        <Form.Item name="workShiftId" label={tx.time.shift} rules={required}>
          <Select showSearch filterOption={filterOption} options={shifts.options} />
        </Form.Item>
        <Form.Item name="range" label={tx.time.dateRange} rules={required}>
          <DatePicker.RangePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
        </Form.Item>
      </FormModal>
    </>
  );
}

interface AssignFixedValues { target: 'employees' | 'department'; employeeIds?: string[]; departmentId?: string; rotationPatternId: string; from: Dayjs; to?: Dayjs | null }

/** Lịch cố định theo tuần (TN-14): gán đồng loạt cho nhiều người hoặc cả khoa, kết thúc (không xóa), sinh phân ca theo khoảng ngày. */
function FixedSchedules() {
  const { can } = useAuth();
  const canManage = can(P.shiftAssignment.manage);
  const [employeeId, setEmployeeId] = useState<string | null>(null);
  const [departmentId, setDepartmentId] = useState<string | null>(null);
  const [includeEnded, setIncludeEnded] = useState(false);
  const [assigning, setAssigning] = useState(false);
  const [generating, setGenerating] = useState(false);
  const [ending, setEnding] = useState<FixedSchedule | null>(null);

  const q = useQuery({
    queryKey: ['workSchedule', employeeId, departmentId, includeEnded],
    queryFn: () => unwrap(api.GET('/api/v1/Work_Schedule', {
      params: { query: { ...(employeeId ? { Employee_ID: employeeId } : {}), ...(departmentId ? { Department_ID: departmentId } : {}), Include_Ended: includeEnded } },
    })),
  });
  const patterns = useQuery({ queryKey: ['workSchedule', 'patterns'], queryFn: () => unwrap(api.GET('/api/v1/Work_Schedule/Patterns')) });
  const patternOptions = (patterns.data ?? []).map((p) => ({ value: p.pattern.id, label: `${p.pattern.code} · ${p.pattern.name} (${p.days.map((d) => d || '–').join(' ')})` }));
  const summary = (g: Schemas['ScheduleGenerationDto']) => f.generated(g.created, g.skippedExisting, g.skippedHoliday, g.skippedLocked);

  return (
    <>
      <Alert type="info" showIcon message={f.intro} style={{ marginBottom: 12 }} />
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <div style={{ width: 240 }}><EmployeeSelect value={employeeId} onChange={setEmployeeId} /></div>
          <div style={{ width: 240 }}><DepartmentSelect value={departmentId} onChange={setDepartmentId} allowClear placeholder={tx.time.grid.department} /></div>
          <Checkbox checked={includeEnded} onChange={(e) => setIncludeEnded(e.target.checked)}>{f.includeEnded}</Checkbox>
        </div>
        <div className="ems-toolbar-actions">
          <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{tx.common.reload}</Button>
          {canManage && <Button onClick={() => setGenerating(true)}>{f.generate}</Button>}
          {canManage && <Button type="primary" onClick={() => setAssigning(true)}>{f.assign}</Button>}
        </div>
      </div>
      <ClientTable<FixedSchedule>
        rowKey={(x) => x.schedule.id}
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={50}
        columns={[
          { title: tx.cer.employee, key: 'employee', render: (_, x) => (x.employeeCode ? `${x.employeeCode} · ${x.employeeName ?? ''}` : <EmployeeName id={x.schedule.employeeId} />) },
          { title: f.pattern, key: 'pattern', render: (_, x) => `${x.patternCode} · ${x.patternName}` },
          {
            title: f.validity, key: 'validity', width: 230,
            render: (_, x) => `${formatDate(x.schedule.effectiveFrom)} – ${x.schedule.effectiveTo ? formatDate(x.schedule.effectiveTo) : f.noEnd}`,
          },
          { title: tx.common.status, key: 'status', width: 120, render: (_, x) => <StatusTag status={x.schedule.status} /> },
          {
            title: '', key: 'actions', width: 100,
            render: (_, x) => canManage && x.schedule.status === 'Active' && <Button size="small" onClick={() => setEnding(x)}>{f.end}</Button>,
          },
        ]}
      />
      <FormModal<AssignFixedValues>
        open={assigning}
        title={f.assign}
        initialValues={{ target: 'employees', from: dayjs().add(1, 'day').startOf('day') }}
        onSubmit={async (v) => {
          const r = await unwrap(api.POST('/api/v1/Work_Schedule', {
            body: {
              employeeIds: v.target === 'employees' ? (v.employeeIds ?? []) : null,
              departmentId: v.target === 'department' ? (v.departmentId ?? null) : null,
              rotationPatternId: v.rotationPatternId,
              from: toDateOnly(v.from) ?? '',
              to: v.to ? toDateOnly(v.to) : null,
            },
          }));
          return `${tx.common.saved} (${r.schedules.length}) · ${summary(r.generated)}`;
        }}
        invalidate={[['workSchedule'], ['shiftAssignment']]}
        onClose={() => setAssigning(false)}
      >
        {(form) => (
          <>
            <Form.Item name="target" label={f.target}>
              <Radio.Group options={[{ value: 'employees', label: f.targetEmployees }, { value: 'department', label: f.targetDepartment }]} />
            </Form.Item>
            <Form.Item noStyle shouldUpdate={(a, b) => a.target !== b.target}>
              {() => (form.getFieldValue('target') === 'department'
                ? <Form.Item name="departmentId" label={tx.time.grid.department} rules={required}><DepartmentSelect /></Form.Item>
                : <Form.Item name="employeeIds" label={tx.time.employees} rules={required}><EmployeeMultiSelect /></Form.Item>)}
            </Form.Item>
            <Form.Item name="rotationPatternId" label={f.pattern} extra={f.patternHint} rules={required}>
              <Select showSearch filterOption={filterOption} options={patternOptions} loading={patterns.isFetching} />
            </Form.Item>
            <Space size={12} style={{ display: 'flex' }}>
              <Form.Item name="from" label={f.from} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
              <Form.Item name="to" label={f.to}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            </Space>
          </>
        )}
      </FormModal>
      <FormModal<{ range: [Dayjs, Dayjs] }>
        open={generating}
        title={f.generate}
        extra={<Alert type="info" showIcon message={f.generateHint} style={{ marginBottom: 12 }} />}
        initialValues={{ range: [dayjs().startOf('month'), dayjs().endOf('month')] }}
        onSubmit={async (v) => summary(await unwrap(api.POST('/api/v1/Work_Schedule/Generate', {
          body: {
            from: toDateOnly(v.range[0]) ?? '', to: toDateOnly(v.range[1]) ?? '',
            employeeIds: employeeId ? [employeeId] : null, departmentId: departmentId ?? null,
          },
        })))}
        invalidate={[['shiftAssignment']]}
        onClose={() => setGenerating(false)}
      >
        <Form.Item name="range" label={tx.time.dateRange} rules={required}>
          <DatePicker.RangePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
        </Form.Item>
      </FormModal>
      <FormModal<{ lastDay: Dayjs }>
        open={ending !== null}
        title={f.endTitle}
        extra={<Alert type="warning" showIcon message={f.endHint} style={{ marginBottom: 12 }} />}
        initialValues={{ lastDay: dayjs() }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Work_Schedule/{id}/End', {
          params: { path: { id: ending!.schedule.id } },
          headers: ifMatch(ending!.schedule.rowVersion),
          body: { lastDay: toDateOnly(v.lastDay) ?? '' },
        }))}
        invalidate={[['workSchedule']]}
        onClose={() => setEnding(null)}
      >
        <Form.Item name="lastDay" label={f.lastDay} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </FormModal>
    </>
  );
}
