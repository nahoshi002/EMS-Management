import { DownloadOutlined, ReloadOutlined, PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Select, Space, Table, Tag, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, formatDateTime, toDateOnly, toIsoOffset } from '@/shared/dates';
import { useUrlFilters } from '@/shared/urlFilters';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useAttendancePeriodOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ExportButton, ReportFileButtons, useOpenParam } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';

type Period = Schemas['AttendancePeriodDto'];
type Attendance = Schemas['AttendanceListItemDto'];
type AttendanceStatus = 'Draft' | 'Present' | 'Late_Or_Early' | 'Incomplete' | 'Absent' | 'Leave';
const required = [{ required: true, message: vi.common.required }];
const minutes = (m: number) => vi.time.minutes(m);

/** Kỳ công có phiên bản: tạo, tính/tính lại (CL03), khóa có kiểm tra, mở khóa có lý do → phiên bản mới (FR-TIME-007). */
export function AttendancePeriodsPage() {
  const { can } = useAuth();
  const { message } = App.useApp();
  const [code, setCode] = useState('');
  const [creating, setCreating] = useState(false);
  const [calculating, setCalculating] = useState<Period | null>(null);
  const [unlocking, setUnlocking] = useState<Period | null>(null);

  const q = useQuery({
    queryKey: ['attendancePeriod', 'list', code],
    queryFn: () => unwrap(api.GET('/api/v1/Attendance_Period', { params: { query: code ? { Code: code } : {} } })),
  });

  const close = useApiMutation(
    (p: Period) => unwrap(api.POST('/api/v1/Attendance_Period/{id}/Close', { params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion) })),
    { invalidate: [['attendancePeriod']] },
  );

  const report = async (p: Period) => {
    try {
      await downloadFile(`/api/v1/Attendance/Report?Attendance_Period_ID=${p.id}&Format=csv`, `bang-cong-${p.code}-v${p.versionNumber}.csv`);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  return (
    <Card title={vi.time.periods} extra={can(P.attendancePeriod.manage) && <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>{vi.common.create}</Button>}>
      <Space style={{ marginBottom: 12 }}>
        <Input.Search allowClear placeholder={vi.common.code} onSearch={(v) => setCode(v.trim())} style={{ width: 220 }} />
        <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{vi.common.reload}</Button>
        <ExportButton type="Attendance_Period" params={{ Code: code }} />
      </Space>
      <Table<Period>
        rowKey="id"
        loading={q.isFetching}
        dataSource={[...(q.data ?? [])].sort((a, b) => b.startDate.localeCompare(a.startDate) || b.versionNumber - a.versionNumber)}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: vi.common.code, dataIndex: 'code', width: 140 },
          { title: vi.time.version, dataIndex: 'versionNumber', width: 90 },
          { title: vi.time.startDate, dataIndex: 'startDate', width: 120, render: formatDate },
          { title: vi.time.endDate, dataIndex: 'endDate', width: 120, render: formatDate },
          { title: vi.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions,
            render: (_, p) => (
              <Space wrap>
                {p.status === 'Open' && can(P.attendancePeriod.manage) && <Button size="small" onClick={() => setCalculating(p)}>{vi.time.calculate}</Button>}
                {p.status === 'Open' && can(P.attendancePeriod.close) && (
                  <ConfirmButton title={vi.time.closeConfirm} onConfirm={() => close.mutate(p)}>{vi.time.close}</ConfirmButton>
                )}
                {p.status === 'Locked' && can(P.attendancePeriod.unlock) && <Button size="small" danger onClick={() => setUnlocking(p)}>{vi.time.unlock}</Button>}
                {can(P.attendance.report) && <Button size="small" icon={<DownloadOutlined />} onClick={() => void report(p)}>{vi.shared.downloadCsv}</Button>}
                {can(P.attendance.report) && (
                  <ReportFileButtons path="/api/v1/Attendance/Report" params={{ Attendance_Period_ID: p.id }} name={`bang-cong-${p.code}-v${p.versionNumber}`} />
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<{ code: string; range: [Dayjs, Dayjs] }>
        open={creating}
        title={`${vi.common.create} ${vi.time.period.toLowerCase()}`}
        initialValues={{ range: [dayjs().startOf('month'), dayjs().endOf('month')] }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Attendance_Period', { body: { code: v.code, startDate: toDateOnly(v.range[0]) ?? '', endDate: toDateOnly(v.range[1]) ?? '' } }))
        }
        invalidate={[['attendancePeriod']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="code" label={vi.common.code} rules={required} extra={vi.labels.viDu202611}><Input /></Form.Item>
        <Form.Item name="range" label={vi.time.dateRange} rules={required}><DatePicker.RangePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item>
      </FormModal>
      <FormModal<{ employeeId: string | null }>
        open={calculating !== null}
        title={`${vi.time.calculate} ${calculating?.code ?? ''}`}
        extra={<Alert type="info" showIcon message={vi.time.calculateHint} style={{ marginBottom: 12 }} />}
        okText={vi.time.calculate}
        onSubmit={async (v) => {
          const r = await unwrap(api.POST('/api/v1/Attendance_Period/{id}/Calculate', {
            params: { path: { id: calculating!.id } }, body: { employeeId: v.employeeId ?? null },
          }));
          return vi.time.calculated(r.created, r.recalculated, r.skipped);
        }}
        invalidate={[['attendance']]}
        onClose={() => setCalculating(null)}
      >
        <Form.Item name="employeeId" label={vi.cer.employee}><EmployeeSelect /></Form.Item>
      </FormModal>
      <ReasonModal
        open={unlocking !== null}
        title={`${vi.time.unlock} ${unlocking?.code ?? ''}`}
        extra={<Alert type="warning" showIcon message={vi.time.unlockHint} style={{ marginBottom: 12 }} />}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Attendance_Period/{id}/Unlock', { params: { path: { id: unlocking!.id } }, body: { reason }, headers: ifMatch(unlocking!.rowVersion) }))
        }
        invalidate={[['attendancePeriod']]}
        onClose={() => setUnlocking(null)}
      />
    </Card>
  );
}

/** API-TIME-01..05: bảng công ngày, chi tiết lượt ghép, công nhập tay, giải trình/điều chỉnh. */
export function AttendancePage() {
  const { can } = useAuth();
  const list = useListState(50);
  const periods = useAttendancePeriodOptions();
  const [periodId, setPeriodId] = useState<string>();
  const url = useUrlFilters();
  const [employeeId, setEmployeeId] = useState<string | null>(() => url.get('Employee_ID') ?? null);
  const [status, setStatus] = useState<AttendanceStatus>();
  const [range, setRange] = useState<[Dayjs, Dayjs] | null>(() => {
    const from = url.get('From');
    const to = url.get('To');
    return from && to ? [dayjs(from), dayjs(to)] : null;
  });
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();

  useEffect(() => {
    if (!openId) return;
    setViewing(openId);
    clearOpen();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const q = useQuery({
    queryKey: ['attendance', 'list', list.query, periodId, employeeId, status, range && toDateOnly(range[0]), range && toDateOnly(range[1])],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Attendance', {
        params: {
          query: {
            ...list.query,
            ...(periodId ? { Attendance_Period_ID: periodId } : {}),
            ...(employeeId ? { Employee_ID: employeeId } : {}),
            ...(status ? { Status: status } : {}),
            ...(range ? { From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '' } : {}),
          },
        },
      })),
  });

  return (
    <Card title={vi.time.attendance} extra={can(P.attendance.create) && <Button type="primary" onClick={() => setCreating(true)}>{vi.time.manual}</Button>}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Select allowClear showSearch filterOption={filterOption} placeholder={vi.time.period} style={{ width: 180 }} options={periods.options} value={periodId}
            onChange={(v) => { setPeriodId(v); list.resetPage(); }} />
          <div style={{ width: 240 }}><EmployeeSelect value={employeeId} onChange={(v) => { setEmployeeId(v); list.resetPage(); }} /></div>
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} onChange={(v) => { setRange(v && v[0] && v[1] ? [v[0], v[1]] : null); list.resetPage(); }} />
          <Select allowClear placeholder={vi.common.status} style={{ width: 160 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
            options={statusOptions(['Draft', 'Present', 'Late_Or_Early', 'Incomplete', 'Absent', 'Leave'])} />
        </div>
        <div className="ems-toolbar-actions">
          <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{vi.common.reload}</Button>
          {/* Bộ xuất Attendance (có sẵn): lọc theo kỳ công (bắt buộc), nhân viên, trạng thái. */}
          <ExportButton type="Attendance" params={{ Attendance_Period_ID: periodId, Employee_ID: employeeId, Status: status }} />
        </div>
      </div>
      <Table<Attendance>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.time.workDate, dataIndex: 'workDate', width: 110, render: formatDate },
          { title: vi.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
          { title: vi.time.workedTime, dataIndex: 'workedMinutes', width: 100, render: minutes },
          { title: vi.time.overtimeTime, dataIndex: 'approvedOvertimeMinutes', width: 150, render: minutes },
          { title: vi.time.period, dataIndex: 'periodId', width: 130, render: (id: string) => periods.name(id) },
          { title: vi.common.status, dataIndex: 'status', width: 130, render: (s: string, r) => <><StatusTag status={s} pending={r.pendingApproval} />{r.pendingApproval && <WorkflowProgressButton resourceType="Attendance_Adjustment" resourceId={r.id} />}</> },
          { title: '', width: 90, render: (_, a) => <Button size="small" onClick={() => setViewing(a.id)}>{vi.common.detail}</Button> },
        ], q.data)}
      />
      <FormModal<{ employeeId: string; workDate: Dayjs; workedMinutes: number }>
        open={creating}
        title={vi.time.manual}
        extra={<Alert type="info" showIcon message={vi.time.manualHint} style={{ marginBottom: 12 }} />}
        initialValues={{ workDate: dayjs(), workedMinutes: 480 }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Attendance', { body: { employeeId: v.employeeId, workDate: toDateOnly(v.workDate) ?? '', workedMinutes: v.workedMinutes } }))
        }
        invalidate={[['attendance']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="employeeId" label={vi.cer.employee} rules={required}><EmployeeSelect /></Form.Item>
        <Form.Item name="workDate" label={vi.time.workDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        <Form.Item name="workedMinutes" label={vi.time.workedMinutes} rules={required}><InputNumber min={0} max={1440} /></Form.Item>
      </FormModal>
      <AttendanceDrawer attendanceId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function AttendanceDrawer({ attendanceId, onClose }: { attendanceId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const periods = useAttendancePeriodOptions();
  const [editing, setEditing] = useState(false);
  const [adjusting, setAdjusting] = useState(false);
  const key = ['attendance', 'detail', attendanceId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Attendance/{id}', { params: { path: { id: attendanceId! } } })),
    enabled: attendanceId !== null,
  });
  const d = q.data;
  const a = d?.attendance;
  // Công nhập tay ở trạng thái nháp (API-TIME-02/04); công từ lượt máy không có trạng thái nháp.
  const isManual = a?.status === 'Draft';
  // Đã trình, đang chờ xác nhận: không trình lại (SYS báo đang có quy trình chạy); sửa vẫn được – duyệt gắn phiên bản (BR-WF-01).
  const canResubmit = isManual && !d?.pendingApproval;
  const pendingAdjustments = new Set(d?.pendingAdjustmentIds ?? []);

  const submit = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Attendance/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [['attendance'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );
  const submitAdjustment = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Attendance_Adjustment/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [key, ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );

  return (
    <Drawer open={attendanceId !== null} onClose={onClose} width={900} destroyOnHidden
      title={a ? <><EmployeeName id={a.employeeId} /> · {formatDate(a.workDate)}</> : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {a && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={vi.common.status}><StatusTag status={a.status} pending={d?.pendingApproval} /><WorkflowProgressButton resourceType="Attendance" resourceId={a.id} /></Descriptions.Item>
            <Descriptions.Item label={vi.time.period}>{periods.name(a.periodId)}</Descriptions.Item>
            <Descriptions.Item label={vi.time.ruleVersion}>{a.ruleVersion}</Descriptions.Item>
            <Descriptions.Item label={vi.time.workedTime}>{minutes(a.workedMinutes)}</Descriptions.Item>
            <Descriptions.Item label={vi.time.overtimeTime}>{minutes(a.approvedOvertimeMinutes)}</Descriptions.Item>
            <Descriptions.Item label={vi.time.outside}>{d.outsideShiftMinutes}</Descriptions.Item>
            <Descriptions.Item label={vi.time.late}>{d.lateMinutes}</Descriptions.Item>
            <Descriptions.Item label={vi.time.early}>{d.earlyMinutes}</Descriptions.Item>
          </Descriptions>
          <Space wrap>
            {isManual && can(P.attendance.update) && <Button size="small" onClick={() => setEditing(true)}>{vi.common.edit}</Button>}
            {canResubmit && can(P.attendance.submit) && (
              <ConfirmButton title={vi.common.submitConfirm} onConfirm={() => submit.mutate(a.id)}>{vi.common.submit}</ConfirmButton>
            )}
            {can(P.attendanceAdjustment.create) && <Button size="small" type="primary" onClick={() => setAdjusting(true)}>{vi.time.newAdjustment}</Button>}
          </Space>
          <Typography.Title level={5}>{vi.time.punches}</Typography.Title>
          <Space size={4} wrap>
            {(d.punches as unknown[]).length === 0 && <Typography.Text type="secondary">{vi.common.empty}</Typography.Text>}
            {(d.punches as unknown[]).map((p, i) => (
              <Tag key={i}>{typeof p === 'string' ? formatDateTime(p) : JSON.stringify(p)}</Tag>
            ))}
          </Space>
          <Table
            rowKey="id"
            size="small"
            title={() => vi.time.adjustments}
            dataSource={d.adjustments}
            pagination={false}
            columns={[
              { title: vi.shared.reason, dataIndex: 'reason' },
              { title: vi.time.proposed, dataIndex: 'proposedValue', ellipsis: true },
              { title: vi.common.status, dataIndex: 'status', width: 120, render: (s: string, x) => <StatusTag status={s} pending={pendingAdjustments.has(x.id)} /> },
              { title: vi.common.createdAt, dataIndex: 'createdAt', width: 140, render: formatDateTime },
              {
                title: '',
                width: 110,
                render: (_, x) => x.status === 'Draft' && !pendingAdjustments.has(x.id) && can(P.attendanceAdjustment.submit) && (
                  <ConfirmButton title={vi.common.submitConfirm} onConfirm={() => submitAdjustment.mutate(x.id)}>{vi.common.submit}</ConfirmButton>
                ),
              },
            ]}
          />
          <FormModal<{ workedMinutes: number }>
            open={editing}
            title={vi.common.edit}
            initialValues={{ workedMinutes: a.workedMinutes }}
            versioned={{
              rowVersion: a.rowVersion,
              reload: async () => {
                const x = (await unwrap(api.GET('/api/v1/Attendance/{id}', { params: { path: { id: a.id } } }))).attendance;
                return { values: { workedMinutes: x.workedMinutes }, rowVersion: x.rowVersion };
              },
              compare: [{ name: 'workedMinutes', label: vi.time.workedMinutes }],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Attendance/{id}', { params: { path: { id: a.id } }, body: v, headers: ifMatch(rv ?? a.rowVersion) }))}
            invalidate={[['attendance']]}
            onClose={() => setEditing(false)}
          >
            <Form.Item name="workedMinutes" label={vi.time.workedMinutes} rules={required}><InputNumber min={0} max={1440} /></Form.Item>
          </FormModal>
          <FormModal<{ reason: string; workedMinutes: number | null; approvedOvertimeMinutes: number | null; status: string | null }>
            open={adjusting}
            title={vi.time.newAdjustment}
            extra={<Alert type="info" showIcon message={vi.time.adjustmentHint} style={{ marginBottom: 12 }} />}
            onSubmit={(v) =>
              unwrap(api.POST('/api/v1/Attendance/{id}/Adjustments', {
                params: { path: { id: a.id } },
                body: { reason: v.reason, workedMinutes: v.workedMinutes ?? null, approvedOvertimeMinutes: v.approvedOvertimeMinutes ?? null, status: v.status ?? null },
              }))
            }
            invalidate={[key]}
            onClose={() => setAdjusting(false)}
          >
            <Form.Item name="reason" label={vi.shared.reason} rules={[{ required: true, whitespace: true, message: vi.common.required }]}><Input.TextArea rows={3} /></Form.Item>
            <Space>
              <Form.Item name="workedMinutes" label={vi.time.workedMinutes}><InputNumber min={0} max={1440} /></Form.Item>
              <Form.Item name="approvedOvertimeMinutes" label={vi.time.overtime}><InputNumber min={0} max={1440} /></Form.Item>
            </Space>
            <Form.Item name="status" label={vi.time.proposedStatus}>
              <Select allowClear options={statusOptions(['Present', 'Late_Or_Early', 'Incomplete', 'Absent', 'Leave'])} />
            </Form.Item>
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}

/** FR-TIME-002: lượt chấm công gốc (chỉ thêm, không sửa). */
export function RawPunchesPage() {
  const [employeeId, setEmployeeId] = useState<string | null>(null);
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().subtract(7, 'day').startOf('day'), dayjs().endOf('day')]);
  const q = useQuery({
    queryKey: ['attendanceRaw', employeeId, range[0].valueOf(), range[1].valueOf()],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Attendance_Raw', {
        params: { query: { Employee_ID: employeeId!, From: toIsoOffset(range[0]) ?? '', To: toIsoOffset(range[1]) ?? '' } },
      })),
    enabled: !!employeeId,
  });
  return (
    <Card title={vi.time.raw}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <div style={{ width: 260 }}><EmployeeSelect value={employeeId} onChange={setEmployeeId} /></div>
          <DatePicker.RangePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" value={range} allowClear={false}
            onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
        </div>
        <div className="ems-toolbar-actions">
          {employeeId && <ExportButton type="Attendance_Raw" params={{ Employee_ID: employeeId, From: toIsoOffset(range[0]), To: toIsoOffset(range[1]) }} />}
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        columns={[
          { title: vi.time.occurredAt, dataIndex: 'occurredAt', width: 170, render: formatDateTime },
          { title: vi.time.source, dataIndex: 'source', width: 140 },
          { title: vi.labels.idSuKien, dataIndex: 'sourceEventId' },
          { title: vi.common.createdAt, dataIndex: 'createdAt', width: 170, render: formatDateTime },
        ]}
      />
    </Card>
  );
}
