import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, DatePicker, Drawer, Form, Input, InputNumber, Select, Space, Tabs, Tag, Tooltip, Typography } from 'antd';
import { useMemo, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useDepartmentOptions, usePositionOptions } from '@/shared/lookups';
import { ConfirmButton, useOpenParam } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { useSubmitLabel } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type RosterView = Schemas['RosterViewDto'];
type ShiftSetting = Schemas['ShiftSettingViewDto'];
const r = tx.time.roster;
const WEEKDAYS = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'];

function useShiftSettings() {
  const q = useQuery({ queryKey: ['roster', 'shiftSettings'], queryFn: () => unwrap(api.GET('/api/v1/Work_Shift_Setting')) });
  return { list: q.data ?? [], byId: new Map((q.data ?? []).map((s) => [s.shift.id, s])), query: q };
}

/** Phân ca bệnh viện (chốt 2026-11-14): bảng phân ca khoa/kỳ, định biên, mẫu xoay ca, thuộc tính ca. */
export function RostersPage() {
  return (
    <Card title={r.title}>
      <Tabs items={[
        { key: 'rosters', label: r.rosters, children: <RosterList /> },
        { key: 'requirements', label: r.requirements, children: <RequirementsTab /> },
        { key: 'patterns', label: r.patterns, children: <PatternsTab /> },
        { key: 'settings', label: r.shiftSettings, children: <ShiftSettingsTab /> },
      ]} />
    </Card>
  );
}

function RosterList() {
  const { can } = useAuth();
  const departments = useDepartmentOptions();
  const [department, setDepartment] = useState<string | undefined>();
  const [creating, setCreating] = useState(false);
  const [openId, clearOpen] = useOpenParam();
  const [selected, setSelected] = useState<string | null>(null);
  const current = selected ?? openId;
  const q = useQuery({
    queryKey: ['roster', 'list', department],
    queryFn: () => unwrap(api.GET('/api/v1/Roster', { params: { query: { Department_ID: department } } })),
  });
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable<Schemas['RosterDto']>
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={can(P.roster.manage) ? () => setCreating(true) : undefined} createLabel={r.create}
        exportType="Roster" exportParams={{ Department_ID: department }}
        filters={<Select allowClear showSearch optionFilterProp="label" placeholder={r.department} style={{ width: 280 }} value={department} onChange={setDepartment} options={departments.options} />}
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={20}
        onRow={(x) => ({ onClick: () => setSelected(x.id), style: { cursor: 'pointer' } })}
        columns={[
          { title: r.department, render: (_, x) => departments.name(x.departmentId) },
          { title: r.period, render: (_, x) => `${formatDate(x.startDate)} – ${formatDate(x.endDate)}` },
          { title: r.version, dataIndex: 'versionNumber' },
          { title: tx.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
          { title: r.note, dataIndex: 'note', ellipsis: true },
        ]}
      />
      <FormModal<{ departmentId: string; range: [dayjs.Dayjs, dayjs.Dayjs] }> open={creating} title={r.create}
        onSubmit={async (v) => {
          const created = await unwrap(api.POST('/api/v1/Roster', { body: { departmentId: v.departmentId, startDate: toDateOnly(v.range[0])!, endDate: toDateOnly(v.range[1])! } }));
          setSelected(created.roster.id);
          return created;
        }}
        invalidate={[['roster']]} onClose={() => setCreating(false)}>
        <Form.Item name="departmentId" label={r.department} rules={required}><Select showSearch optionFilterProp="label" options={departments.options} /></Form.Item>
        <Form.Item name="range" label={r.period} rules={required} extra={r.periodHint}><DatePicker.RangePicker format="DD/MM/YYYY" /></Form.Item>
      </FormModal>
      <RosterDrawer id={current} onClose={() => { setSelected(null); clearOpen(); }} />
    </Space>
  );
}

function RosterDrawer({ id, onClose }: { id: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const submitLabel = useSubmitLabel('Roster'); // ADR-0010: tắt duyệt → "Xác nhận"
  const shifts = useShiftSettings();
  const departments = useDepartmentOptions();
  const [patternOpen, setPatternOpen] = useState(false);
  const [versionOpen, setVersionOpen] = useState(false);
  const q = useQuery({
    queryKey: ['roster', 'detail', id],
    queryFn: () => unwrap(api.GET('/api/v1/Roster/{id}', { params: { path: { id: id! } } })),
    enabled: id !== null,
  });
  const d = q.data;
  const draft = d?.roster.status === 'Draft';
  const manage = can(P.roster.manage) && draft;
  const tag = d ? ifMatch(d.roster.rowVersion) : undefined;
  const setCell = useApiMutation(
    (cell: Schemas['RosterCellRequest']) => unwrap(api.PUT('/api/v1/Roster/{id}/Cells', { params: { path: { id: d!.roster.id } }, body: { cells: [cell] }, headers: tag })),
    { invalidate: [['roster', 'detail', id]], success: r.saved },
  );
  const generate = useApiMutation(
    () => unwrap(api.POST('/api/v1/Roster/{id}/Generate', { params: { path: { id: d!.roster.id } }, headers: tag })),
    { invalidate: [['roster']], success: r.generated },
  );
  const submit = useApiMutation(
    () => unwrap(api.POST('/api/v1/Roster/{id}/Submit', { params: { path: { id: d!.roster.id } } })),
    { invalidate: [['roster']], success: tx.common.submitted },
  );
  const cancel = useApiMutation(
    () => unwrap(api.POST('/api/v1/Roster/{id}/Cancel', { params: { path: { id: d!.roster.id } }, headers: tag })),
    { invalidate: [['roster']] },
  );

  const dates = useMemo(() => {
    if (!d) return [] as string[];
    const out: string[] = [];
    for (let x = dayjs(d.roster.startDate); !x.isAfter(dayjs(d.roster.endDate)); x = x.add(1, 'day')) out.push(x.format('YYYY-MM-DD'));
    return out;
  }, [d]);
  // Tra ô theo (nhân viên, ngày) bằng Map dựng một lần mỗi khi dữ liệu đổi (tối ưu 2026-11-29: 50 người × 31 ngày trước đây quét toàn bộ mảng mỗi ô).
  const lookup = useMemo(() => {
    const key = (employeeId: string, date: string) => `${employeeId}|${date}`;
    const entries = new Map((d?.entries ?? []).map((e) => [key(e.employeeId, e.workDate), e]));
    const externals = new Map((d?.external ?? []).map((e) => [key(e.employeeId, e.workDate), e]));
    const violations = new Map<string, Schemas['RosterViolationDto'][]>();
    (d?.violations ?? []).forEach((v) => violations.set(key(v.employeeId, v.date), [...(violations.get(key(v.employeeId, v.date)) ?? []), v]));
    const shortages = new Map<string, Schemas['RosterShortageDto'][]>();
    (d?.shortages ?? []).forEach((x) => shortages.set(x.date, [...(shortages.get(x.date) ?? []), x]));
    const loads = new Map((d?.loads ?? []).map((l) => [l.employeeId, l]));
    return { key, entries, externals, violations, shortages, loads };
  }, [d]);
  const cell = (employeeId: string, date: string) => lookup.entries.get(lookup.key(employeeId, date));
  const external = (employeeId: string, date: string) => lookup.externals.get(lookup.key(employeeId, date));
  const violation = (employeeId: string, date: string) => lookup.violations.get(lookup.key(employeeId, date)) ?? [];
  const code = (shiftId?: string | null) => (shiftId ? (shifts.byId.get(shiftId)?.shift.code ?? '?') : '');
  const shortagesByDate = (date: string) => lookup.shortages.get(date) ?? [];
  const options = useMemo(
    () => shifts.list.map((s: ShiftSetting) => ({ value: s.shift.id, label: `${s.shift.code}${s.kind !== 'Work' ? ` (${r.kinds[s.kind] ?? s.kind})` : ''}` })),
    [shifts.list],
  );
  // Chỉ ô đang sửa mới là ô chọn (trước đây mọi ô đều là Select – hàng nghìn ô chọn trên một bảng).
  const [editing, setEditing] = useState<string | null>(null);

  return (
    <Drawer open={id !== null} onClose={onClose} width="95%" destroyOnHidden
      title={d ? `${r.title} · ${departments.name(d.roster.departmentId)} · ${formatDate(d.roster.startDate)}–${formatDate(d.roster.endDate)} · v${d.roster.versionNumber}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {d && (
        <Space direction="vertical" style={{ width: '100%' }}>
          <Space wrap>
            <StatusTag status={d.roster.status} />
            <WorkflowProgressButton resourceType="Roster" resourceId={d.roster.id} />
            {manage && <Button onClick={() => generate.mutate()} loading={generate.isPending}>{r.generate}</Button>}
            {manage && <Button onClick={() => setPatternOpen(true)}>{r.applyPattern}</Button>}
            {draft && can(P.roster.submit) && (
              <ConfirmButton title={submitLabel.title()} onConfirm={() => submit.mutate()}>{submitLabel.label}</ConfirmButton>
            )}
            {d.roster.status === 'Published' && can(P.roster.manage) && <Button onClick={() => setVersionOpen(true)}>{r.newVersion}</Button>}
            {manage && <ConfirmButton title={`${tx.common.cancel}?`} onConfirm={() => cancel.mutate()}>{tx.common.cancel}</ConfirmButton>}
          </Space>
          {d.roster.note && <Alert type="info" showIcon message={d.roster.note} />}
          {d.violations.length > 0 && (
            <Alert type="error" showIcon message={r.violations(d.violations.length)}
              description={d.violations.slice(0, 8).map((v) => `${d.employees.find((e) => e.employeeId === v.employeeId)?.code ?? ''} ${formatDate(v.date)}: ${v.message}`).join(' · ')} />
          )}
          {d.shortages.length > 0 && <Alert type="warning" showIcon message={r.shortages(d.shortages.length)} />}
          <Typography.Text type="secondary">{r.legend}</Typography.Text>
          <ClientTable<Schemas['RosterEmployeeDto']>
            rowKey="employeeId"
            size="small"
            bordered
            pageSize={50}

            scroll={{ x: 'max-content' }}
            dataSource={d.employees}
            columns={[
              { title: tx.time.employee, fixed: 'left', width: 200, render: (_, e) => <><b>{e.code}</b> {e.name}</> },
              ...dates.map((date) => {
                const shortage = shortagesByDate(date);
                return {
                  title: (
                    <Tooltip title={shortage.map((s) => `${code(s.workShiftId)}: ${s.assigned}/${s.required}`).join(', ')}>
                      <div style={{ textAlign: 'center', color: shortage.length ? 'var(--ems-warning)' : undefined }}>
                        {dayjs(date).format('DD/MM')}<br />{WEEKDAYS[dayjs(date).day()]}
                      </div>
                    </Tooltip>
                  ),
                  key: date,
                  width: 74,
                  render: (_: unknown, e: Schemas['RosterEmployeeDto']) => {
                    const entry = cell(e.employeeId, date);
                    const other = external(e.employeeId, date);
                    const bad = violation(e.employeeId, date);
                    const style = { background: bad.length ? 'var(--ems-danger-bg)' : undefined, outline: bad.length ? '1px solid var(--ems-danger-border)' : undefined };
                    if (other && !entry) return <Tooltip title={r.external}><Typography.Text type="secondary" italic>{code(other.workShiftId)}</Typography.Text></Tooltip>;
                    const cellKey = lookup.key(e.employeeId, date);
                    const text = <span>{code(entry?.workShiftId)}{entry?.source === 'Auto' ? '*' : ''}</span>;
                    const content = manage && editing === cellKey
                      ? (
                        <Select size="small" variant="borderless" style={{ width: 66 }} allowClear autoFocus defaultOpen value={entry?.workShiftId ?? undefined}
                          options={options} aria-label={`${e.code} ${date}`} onBlur={() => setEditing(null)}
                          onChange={(value) => { setEditing(null); setCell.mutate({ employeeId: e.employeeId, workDate: date, workShiftId: value ?? null }); }} />
                      )
                      : manage
                        ? (
                          <div role="button" tabIndex={0} aria-label={`${e.code} ${date}`} style={{ minHeight: 22, cursor: 'pointer' }}
                            onClick={() => setEditing(cellKey)} onKeyDown={(ev) => { if (ev.key === 'Enter' || ev.key === ' ') setEditing(cellKey); }}>
                            {text}
                          </div>
                        )
                        : text;
                    return <Tooltip title={bad.map((b) => b.message).join(' ')}><div style={style}>{content}</div></Tooltip>;
                  },
                };
              }),
              { title: r.load, fixed: 'right', width: 140, render: (_, e) => {
                const l = lookup.loads.get(e.employeeId);
                return l ? tx.misc.rosterLoad(l.shifts, l.nights, l.duties) : '';
              } },
            ]}
          />
          <PatternModal open={patternOpen} roster={d} onClose={() => setPatternOpen(false)} />
          <FormModal<{ reason: string }> open={versionOpen} title={r.newVersion}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Roster/{id}/New_Version', { params: { path: { id: d.roster.id } }, body: { reason: v.reason } }))}
            invalidate={[['roster']]} onClose={() => setVersionOpen(false)}>
            <Form.Item name="reason" label={tx.shared.reason} rules={required}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}

function PatternModal({ open, roster, onClose }: { open: boolean; roster: RosterView; onClose: () => void }) {
  const patterns = useQuery({ queryKey: ['roster', 'patterns'], queryFn: () => unwrap(api.GET('/api/v1/Rotation_Pattern')), enabled: open });
  return (
    <FormModal<{ rotationPatternId: string; employeeIds: string[]; cycleStart?: dayjs.Dayjs; offset?: number; staggerEmployees?: boolean; overwrite?: boolean }>
      open={open} title={r.applyPattern} initialValues={{ offset: 0, staggerEmployees: true, overwrite: false }}
      onSubmit={(v) => unwrap(api.POST('/api/v1/Roster/{id}/Apply_Pattern', {
        params: { path: { id: roster.roster.id } }, headers: ifMatch(roster.roster.rowVersion),
        body: { rotationPatternId: v.rotationPatternId, employeeIds: v.employeeIds, cycleStart: toDateOnly(v.cycleStart), offset: v.offset ?? 0,
          staggerEmployees: !!v.staggerEmployees, overwrite: !!v.overwrite },
      }))}
      invalidate={[['roster', 'detail', roster.roster.id]]} onClose={onClose}>
      <Form.Item name="rotationPatternId" label={r.pattern} rules={required}>
        <Select options={(patterns.data ?? []).filter((p) => p.pattern.status === 'Active').map((p) => ({ value: p.pattern.id, label: `${p.pattern.code} · ${p.days.map((x) => x ?? '–').join('-')}` }))} />
      </Form.Item>
      <Form.Item name="employeeIds" label={tx.time.employees} rules={required}>
        <Select mode="multiple" optionFilterProp="label" options={roster.employees.map((e) => ({ value: e.employeeId, label: `${e.code} ${e.name}` }))} />
      </Form.Item>
      <Form.Item name="cycleStart" label={r.cycleStart} extra={r.cycleStartHint}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      <Form.Item name="offset" label={r.offset}><InputNumber min={0} max={61} /></Form.Item>
      <Form.Item name="staggerEmployees" valuePropName="checked"><Checkbox>{r.stagger}</Checkbox></Form.Item>
      <Form.Item name="overwrite" valuePropName="checked"><Checkbox>{r.overwrite}</Checkbox></Form.Item>
    </FormModal>
  );
}

function RequirementsTab() {
  const { can } = useAuth();
  const departments = useDepartmentOptions();
  const shifts = useShiftSettings();
  const [department, setDepartment] = useState<string | undefined>();
  const positions = usePositionOptions(department ?? null);
  const [editing, setEditing] = useState<Schemas['StaffingRequirementDto'] | 'new' | null>(null);
  const q = useQuery({
    queryKey: ['roster', 'requirements', department],
    queryFn: () => unwrap(api.GET('/api/v1/Staffing_Requirement', { params: { query: { Department_ID: department } } })),
  });
  const current = editing && editing !== 'new' ? editing : null;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Alert type="info" showIcon message={r.requirementHint} />
      <Space wrap>
        <Select allowClear showSearch optionFilterProp="label" placeholder={r.department} style={{ width: 280 }} value={department} onChange={setDepartment}
          options={departments.options} />
        {can(P.roster.manage) && <Button type="primary" disabled={!department} onClick={() => setEditing('new')}>{r.addRequirement}</Button>}
      </Space>
      <ClientTable<Schemas['StaffingRequirementDto']>
        rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []}
        columns={[
          { title: r.department, render: (_, x) => departments.name(x.departmentId) },
          { title: r.shift, render: (_, x) => shifts.byId.get(x.workShiftId)?.shift.code ?? '' },
          { title: r.position, render: (_, x) => (x.positionId ? positions.name(x.positionId) : r.anyPosition) },
          { title: r.minCount, dataIndex: 'minCount' },
          { title: r.days, dataIndex: 'daysOfWeek' },
          { title: tx.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
          { title: '', render: (_, x) => can(P.roster.manage) && <Button size="small" onClick={() => setEditing(x)}>{tx.common.edit}</Button> },
        ]}
      />
      <FormModal<Schemas['SaveStaffingRequirementRequest'] & { active?: boolean }> open={editing !== null} title={r.requirements}
        initialValues={current ? { ...current, active: current.status === 'Active' } : { departmentId: department, minCount: 1, daysOfWeek: '1234567', active: true }}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Staffing_Requirement', { params: { query: { Department_ID: current.departmentId } } }))).find((y) => y.id === current.id);
            if (!x) throw new Error(tx.common.notFound);
            return { values: { ...x, active: x.status === 'Active' }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'workShiftId', label: r.shift, format: (v) => shifts.byId.get(String(v))?.shift.code ?? '—' },
            { name: 'positionId', label: r.position, format: (v) => (v ? positions.name(String(v)) : r.anyPosition) },
            { name: 'minCount', label: r.minCount },
            { name: 'daysOfWeek', label: r.days },
            { name: 'active', label: r.active },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const body = { departmentId: v.departmentId, workShiftId: v.workShiftId, positionId: v.positionId ?? null, minCount: v.minCount, daysOfWeek: v.daysOfWeek };
          return current
            ? unwrap(api.PATCH('/api/v1/Staffing_Requirement/{id}', { params: { path: { id: current.id }, query: { Active: v.active !== false } }, body, headers: ifMatch(rv ?? current.rowVersion) }))
            : unwrap(api.POST('/api/v1/Staffing_Requirement', { body }));
        }}
        invalidate={[['roster']]} onClose={() => setEditing(null)}>
        <Form.Item name="departmentId" hidden><Input /></Form.Item>
        <Form.Item name="workShiftId" label={r.shift} rules={required}><Select options={shifts.list.map((s) => ({ value: s.shift.id, label: `${s.shift.code} · ${s.shift.name}` }))} /></Form.Item>
        <Form.Item name="positionId" label={r.position}><Select allowClear options={positions.options} /></Form.Item>
        <Form.Item name="minCount" label={r.minCount} rules={required}><InputNumber min={1} max={500} /></Form.Item>
        <Form.Item name="daysOfWeek" label={r.days} rules={required} extra={r.daysHint}><Input /></Form.Item>
        {current && <Form.Item name="active" valuePropName="checked"><Checkbox>{r.active}</Checkbox></Form.Item>}
      </FormModal>
    </Space>
  );
}

const patternValues = (x: Schemas['RotationPatternViewDto']) => ({
  code: x.pattern.code, name: x.pattern.name, days: x.days.map((d) => d ?? '-').join(','), active: x.pattern.status === 'Active',
});

function PatternsTab() {
  const { can } = useAuth();
  const [editing, setEditing] = useState<Schemas['RotationPatternViewDto'] | 'new' | null>(null);
  const q = useQuery({ queryKey: ['roster', 'patterns'], queryFn: () => unwrap(api.GET('/api/v1/Rotation_Pattern')) });
  const current = editing && editing !== 'new' ? editing : null;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Alert type="info" showIcon message={r.patternHint} />
      {can(P.roster.manage) && <Button type="primary" onClick={() => setEditing('new')}>{r.addPattern}</Button>}
      <ClientTable<Schemas['RotationPatternViewDto']>
        rowKey={(x) => x.pattern.id} size="small" loading={q.isFetching} dataSource={q.data ?? []}
        columns={[
          { title: r.code, render: (_, x) => x.pattern.code },
          { title: tx.common.name, render: (_, x) => x.pattern.name },
          { title: r.cycle, render: (_, x) => x.days.map((d) => d ?? '–').join(' · ') },
          { title: tx.common.status, render: (_, x) => <StatusTag status={x.pattern.status} /> },
          { title: '', render: (_, x) => can(P.roster.manage) && <Button size="small" onClick={() => setEditing(x)}>{tx.common.edit}</Button> },
        ]}
      />
      <FormModal<{ code: string; name: string; days: string; active?: boolean }> open={editing !== null} title={r.patterns}
        initialValues={current ? patternValues(current) : { active: true }}
        versioned={current ? {
          rowVersion: current.pattern.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Rotation_Pattern'))).find((y) => y.pattern.id === current.pattern.id);
            if (!x) throw new Error(tx.common.notFound);
            return { values: patternValues(x), rowVersion: x.pattern.rowVersion };
          },
          compare: [
            { name: 'name', label: tx.common.name },
            { name: 'days', label: r.cycle },
            { name: 'active', label: r.active },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          // null = ngày nghỉ (API nhận phần tử null; OpenAPI không mô tả được phần tử rỗng trong mảng).
          const days = v.days.split(',').map((x) => x.trim()).map((x) => (x === '' || x === '-' ? null : x));
          return current
            ? unwrap(api.PATCH('/api/v1/Rotation_Pattern/{id}', { params: { path: { id: current.pattern.id }, query: { Active: v.active !== false } }, body: { code: current.pattern.code, name: v.name, days: days as string[] }, headers: ifMatch(rv ?? current.pattern.rowVersion) }))
            : unwrap(api.POST('/api/v1/Rotation_Pattern', { body: { code: v.code, name: v.name, days: days as string[] } }));
        }}
        invalidate={[['roster']]} onClose={() => setEditing(null)}>
        <Form.Item name="code" label={r.code} rules={required}><Input disabled={!!current} /></Form.Item>
        <Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="days" label={r.cycle} rules={required} extra={r.cycleHint}><Input placeholder="S,C,D,-" /></Form.Item>
        {current && <Form.Item name="active" valuePropName="checked"><Checkbox>{r.active}</Checkbox></Form.Item>}
      </FormModal>
    </Space>
  );
}

function ShiftSettingsTab() {
  const { can } = useAuth();
  const shifts = useShiftSettings();
  const [editing, setEditing] = useState<ShiftSetting | null>(null);
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Alert type="info" showIcon message={r.settingHint} />
      <ClientTable<ShiftSetting>
        rowKey={(x) => x.shift.id} size="small" loading={shifts.query.isFetching} dataSource={shifts.list}
        columns={[
          { title: r.code, render: (_, x) => x.shift.code },
          { title: tx.common.name, render: (_, x) => x.shift.name },
          { title: r.hours, render: (_, x) => `${x.shift.startTime.slice(0, 5)}–${x.shift.endTime.slice(0, 5)}${x.shift.crossesMidnight ? ' (+1)' : ''}` },
          { title: r.kind, render: (_, x) => <Tag color={x.kind === 'Duty' ? 'purple' : x.kind === 'Overtime' ? 'orange' : 'blue'}>{r.kinds[x.kind] ?? x.kind}</Tag> },
          { title: r.night, render: (_, x) => (x.isNight ? '✓' : '') },
          { title: r.restAfter, render: (_, x) => (x.restAfterMinutes ? tx.misc.hours(String(x.restAfterMinutes / 60)) : r.defaultRest) },
          { title: '', render: (_, x) => can(P.roster.manage) && <Button size="small" onClick={() => setEditing(x)}>{tx.common.edit}</Button> },
        ]}
      />
      <FormModal<Schemas['SaveShiftSettingRequest']> open={editing !== null} title={editing ? `${r.shiftSettings} · ${editing.shift.code}` : ''}
        initialValues={editing ? { workShiftId: editing.shift.id, kind: editing.kind, isNight: editing.isNight, restAfterMinutes: editing.restAfterMinutes } : {}}
        onSubmit={(v) => unwrap(api.PUT('/api/v1/Work_Shift_Setting', { body: { ...v, isNight: !!v.isNight } }))}
        invalidate={[['roster']]} onClose={() => setEditing(null)}>
        <Form.Item name="workShiftId" hidden><Input /></Form.Item>
        <Form.Item name="kind" label={r.kind} rules={required}><Select options={[{ value: 'Work', label: r.kinds.Work }, { value: 'Duty', label: r.kinds.Duty }, { value: 'Overtime', label: r.kinds.Overtime }]} /></Form.Item>
        <Form.Item name="isNight" valuePropName="checked"><Checkbox>{r.night}</Checkbox></Form.Item>
        <Form.Item name="restAfterMinutes" label={r.restAfterMinutes} extra={r.restHint}><InputNumber min={0} max={4320} /></Form.Item>
      </FormModal>
    </Space>
  );
}

