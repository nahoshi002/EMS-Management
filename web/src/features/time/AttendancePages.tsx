import { CheckCircleFilled, ClockCircleOutlined, CloudUploadOutlined, DownloadOutlined, MinusCircleOutlined, MobileOutlined, ReloadOutlined, ScanOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Modal, Segmented, Select, Space, Table, Tag, Tooltip, Typography, theme as antdTheme } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, formatDateTime, toDateOnly, toIsoOffset } from '@/shared/dates';
import { useUrlFilters } from '@/shared/urlFilters';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useAttendancePeriodOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ExportButton, ReportFileButtons, useOpenParamEffect } from '@/shared/PageParts';
import { DepartmentSelect, EmployeeMultiSelect, EmployeeSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';
import { AttendanceGridView } from './AttendanceGrid';

/** Nguồn dữ liệu chấm công (2026-12-10): biểu tượng + màu theo loại nguồn, dùng chung cho chi tiết công ngày và trang lượt gốc. */
const SOURCE_KIND: Record<string, { icon: React.ReactNode; color: string }> = {
  Time_Clock: { icon: <ScanOutlined />, color: 'blue' },
  Mobile: { icon: <MobileOutlined />, color: 'purple' },
  Import: { icon: <CloudUploadOutlined />, color: 'default' },
};
const ORIGIN_COLOR: Record<string, string> = { Calculated: 'blue', Manual: 'gold', Adjusted: 'purple' };

/** Loại nguồn theo mã nguồn lượt gốc: "ZK:&lt;serial&gt;" = máy chấm công, "Mobile" = app, còn lại = nhập tệp / tích hợp (khớp PunchSourceKind ở máy chủ). */
export function sourceKindOf(source: string): string {
  return source.startsWith('ZK:') ? 'Time_Clock' : source === 'Mobile' ? 'Mobile' : 'Import';
}

function SourceTag({ kind }: { kind: string }) {
  const k = SOURCE_KIND[kind] ?? SOURCE_KIND.Import;
  return <Tag icon={k.icon} color={k.color}>{tx.time.sources.kinds[kind] ?? kind}</Tag>;
}

/** Tên nguồn dễ đọc: máy chấm công → tên máy (nếu có) + số serial; app → "App điện thoại"; nguồn khác giữ mã nguồn. */
function sourceLabel(kind: string, source: string, name?: string | null): string {
  if (kind === 'Time_Clock') {
    const serial = tx.time.sources.clockSerial(source.slice(3));
    return name ? `${name} · ${serial}` : serial;
  }
  return kind === 'Mobile' ? '' : source;
}

const hhmm = (iso: string) => dayjs(iso).format('HH:mm');

/** Ô giờ vào/ra trên danh sách: biểu tượng loại nguồn + giờ (thêm ngày nếu khác ngày công, vd ca đêm); đỏ khi đi muộn / về sớm; "Thiếu" khi không có lượt. */
function ClockCell({ clock, workDate, warn, show }: { clock?: Schemas['AttendanceClockDto'] | null; workDate: string; warn: boolean; show: boolean }) {
  const { token } = antdTheme.useToken();
  if (!show) return null;
  if (!clock) return <Tooltip title={tx.time.sources.missingHint}><Typography.Text type="danger">{tx.time.sources.missing}</Typography.Text></Tooltip>;
  const k = SOURCE_KIND[clock.kind] ?? SOURCE_KIND.Import;
  const sameDay = dayjs(clock.at).format('YYYY-MM-DD') === workDate;
  return (
    <Tooltip title={tx.time.sources.kinds[clock.kind] ?? clock.kind}>
      <span style={{ whiteSpace: 'nowrap', color: warn ? token.colorError : undefined, fontWeight: warn ? 600 : undefined }}>
        <span style={{ color: token.colorTextTertiary, marginRight: 6 }}>{k.icon}</span>
        {sameDay ? hhmm(clock.at) : ddhhmm(clock.at)}
      </span>
    </Tooltip>
  );
}
const ddhhmm = (iso: string) => dayjs(iso).format('HH:mm DD/MM');

type Period = Schemas['AttendancePeriodDto'];
type Attendance = Schemas['AttendanceListItemDto'];
type AttendanceStatus = 'Draft' | 'Present' | 'Late_Or_Early' | 'Incomplete' | 'Absent' | 'Leave';
const minutes = (m: number) => tx.time.minutes(m);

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

  const [incomplete, setIncomplete] = useState<Schemas['AttendancePeriodLockDto'] | null>(null);
  const close = useApiMutation(
    (p: Period) => unwrap(api.POST('/api/v1/Attendance_Period/{id}/Close', { params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion) })),
    // C6 (chốt 2026-12-12): ngày thiếu lượt chưa giải trình chỉ cảnh báo khi khóa kỳ, không chặn.
    { invalidate: [['attendancePeriod']], onSuccess: (r) => setIncomplete((r.incompleteDays ?? []).length > 0 ? r : null) },
  );

  const report = async (p: Period) => {
    try {
      await downloadFile(`/api/v1/Attendance/Report?Attendance_Period_ID=${p.id}&Format=csv`, `bang-cong-${p.code}-v${p.versionNumber}.csv`);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  return (
    <Card title={tx.time.periods}>
      <ClientTable<Period>
        toolbar="full"
        onSearch={(v) => setCode(v.trim())}
        searchPlaceholder={tx.common.code}
        onReload={() => void q.refetch()}
        onCreate={can(P.attendancePeriod.manage) ? () => setCreating(true) : undefined}
        exportType="Attendance_Period" exportParams={{ Code: code }}
        rowKey="id"
        loading={q.isFetching}
        dataSource={[...(q.data ?? [])].sort((a, b) => b.startDate.localeCompare(a.startDate) || b.versionNumber - a.versionNumber)}
        pageSize={20}
        columns={[
          { title: tx.common.code, dataIndex: 'code', width: 140 },
          { title: tx.time.version, dataIndex: 'versionNumber', width: 90 },
          { title: tx.time.startDate, dataIndex: 'startDate', width: 120, render: formatDate },
          { title: tx.time.endDate, dataIndex: 'endDate', width: 120, render: formatDate },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.common.actions,
            render: (_, p) => (
              <Space wrap>
                {p.status === 'Open' && can(P.attendancePeriod.manage) && <Button size="small" onClick={() => setCalculating(p)}>{tx.time.calculate}</Button>}
                {p.status === 'Open' && can(P.attendancePeriod.close) && (
                  <ConfirmButton title={tx.time.closeConfirm} onConfirm={() => close.mutate(p)}>{tx.time.close}</ConfirmButton>
                )}
                {p.status === 'Locked' && can(P.attendancePeriod.unlock) && <Button size="small" danger onClick={() => setUnlocking(p)}>{tx.time.unlock}</Button>}
                {can(P.attendance.report) && <Button size="small" icon={<DownloadOutlined />} onClick={() => void report(p)}>{tx.shared.downloadCsv}</Button>}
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
        title={`${tx.common.create} ${tx.time.period.toLowerCase()}`}
        initialValues={{ range: [dayjs().startOf('month'), dayjs().endOf('month')] }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Attendance_Period', { body: { code: v.code, startDate: toDateOnly(v.range[0]) ?? '', endDate: toDateOnly(v.range[1]) ?? '' } }))
        }
        invalidate={[['attendancePeriod']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="code" label={tx.common.code} rules={required} extra={tx.labels.viDu202611}><Input /></Form.Item>
        <Form.Item name="range" label={tx.time.dateRange} rules={required}><DatePicker.RangePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item>
      </FormModal>
      <FormModal<{ employeeId: string | null }>
        open={calculating !== null}
        title={`${tx.time.calculate} ${calculating?.code ?? ''}`}
        extra={<Alert type="info" showIcon message={tx.time.calculateHint} style={{ marginBottom: 12 }} />}
        okText={tx.time.calculate}
        onSubmit={async (v) => {
          const r = await unwrap(api.POST('/api/v1/Attendance_Period/{id}/Calculate', {
            params: { path: { id: calculating!.id } }, body: { employeeId: v.employeeId ?? null },
          }));
          return tx.time.calculated(r.created, r.recalculated, r.skipped);
        }}
        invalidate={[['attendance']]}
        onClose={() => setCalculating(null)}
      >
        <Form.Item name="employeeId" label={tx.cer.employee}><EmployeeSelect /></Form.Item>
      </FormModal>
      <ReasonModal
        open={unlocking !== null}
        title={`${tx.time.unlock} ${unlocking?.code ?? ''}`}
        extra={<Alert type="warning" showIcon message={tx.time.unlockHint} style={{ marginBottom: 12 }} />}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Attendance_Period/{id}/Unlock', { params: { path: { id: unlocking!.id } }, body: { reason }, headers: ifMatch(unlocking!.rowVersion) }))
        }
        invalidate={[['attendancePeriod']]}
        onClose={() => setUnlocking(null)}
      />
      <Modal
        open={incomplete !== null}
        title={incomplete ? tx.time.incompleteTitle(incomplete.code, incomplete.incompleteDays.length) : ''}
        width={720}
        onCancel={() => setIncomplete(null)}
        footer={<Button type="primary" onClick={() => setIncomplete(null)}>{tx.common.close}</Button>}
      >
        <Alert type="warning" showIcon message={tx.time.incompleteHint} style={{ marginBottom: 12 }} />
        <ClientTable<Schemas['IncompleteDayWarningDto']>
          rowKey="attendanceId"
          size="small"
          dataSource={incomplete?.incompleteDays ?? []}
          pageSize={20}
          columns={[
            { title: tx.common.code, dataIndex: 'employeeCode', width: 120 },
            { title: tx.cer.employee, dataIndex: 'employeeName' },
            { title: tx.time.workDate, dataIndex: 'workDate', width: 130, render: formatDate },
          ]}
        />
      </Modal>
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
  const [employeeIds, setEmployeeIds] = useState<string[]>(() => { const id = url.get('Employee_ID'); return id ? [id] : []; });
  const [listDepartment, setListDepartment] = useState<string | null>(null);
  const [status, setStatus] = useState<AttendanceStatus>();
  const [range, setRange] = useState<[Dayjs, Dayjs] | null>(() => {
    const from = url.get('From');
    const to = url.get('To');
    return from && to ? [dayjs(from), dayjs(to)] : null;
  });
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  useOpenParamEffect((id) => setViewing(id));
  // Chế độ xem (2026-12-11): danh sách ngày công hoặc lưới theo kỳ; trình duyệt nhớ lựa chọn.
  const [view, setView] = useState<'list' | 'grid'>(() => (localStorage.getItem('ems.attendance.view') === 'grid' ? 'grid' : 'list'));
  const changeView = (v: 'list' | 'grid') => {
    setView(v);
    localStorage.setItem('ems.attendance.view', v);
  };

  const q = useQuery({
    queryKey: ['attendance', 'list', list.query, periodId, employeeIds, listDepartment, status, range && toDateOnly(range[0]), range && toDateOnly(range[1])],
    enabled: view === 'list',
    queryFn: () =>
      unwrap(api.GET('/api/v1/Attendance', {
        params: {
          query: {
            ...list.query,
            ...(periodId ? { Attendance_Period_ID: periodId } : {}),
            ...(employeeIds.length ? { Employee_IDs: employeeIds } : {}),
            ...(listDepartment ? { Department_ID: listDepartment } : {}),
            ...(status ? { Status: status } : {}),
            ...(range ? { From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '' } : {}),
          },
        },
      })),
  });

  return (
    <Card title={tx.time.attendance} extra={can(P.attendance.create) && <Button type="primary" onClick={() => setCreating(true)}>{tx.time.manual}</Button>}>
      <Segmented
        style={{ marginBottom: 12 }}
        value={view}
        onChange={(v) => changeView(v as 'list' | 'grid')}
        options={[{ value: 'list', label: tx.time.grid.viewList }, { value: 'grid', label: tx.time.grid.viewGrid }]}
      />
      {view === 'grid' ? (
        <AttendanceGridView onOpen={setViewing} />
      ) : (<>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Select allowClear showSearch filterOption={filterOption} placeholder={tx.time.period} style={{ width: 180 }} options={periods.options} value={periodId}
            onChange={(v) => { setPeriodId(v); list.resetPage(); }} />
          <div style={{ width: 220 }}>
            <DepartmentSelect allowClear placeholder={tx.time.grid.department} value={listDepartment} onChange={(v) => { setListDepartment(v ?? null); list.resetPage(); }} />
          </div>
          <div style={{ minWidth: 240, maxWidth: 400 }}><EmployeeMultiSelect value={employeeIds} onChange={(v) => { setEmployeeIds(v); list.resetPage(); }} /></div>
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} onChange={(v) => { setRange(v && v[0] && v[1] ? [v[0], v[1]] : null); list.resetPage(); }} />
          <Select allowClear placeholder={tx.common.status} style={{ width: 160 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
            options={statusOptions(['Draft', 'Present', 'Late_Or_Early', 'Incomplete', 'Absent', 'Leave'])} />
        </div>
        <div className="ems-toolbar-actions">
          <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{tx.common.reload}</Button>
          {/* Bộ xuất Attendance (có sẵn): lọc theo kỳ công (bắt buộc), nhân viên, trạng thái. */}
          <ExportButton type="Attendance" params={{ Attendance_Period_ID: periodId, Employee_ID: employeeIds.length === 1 ? employeeIds[0] : undefined, Status: status }} />
        </div>
      </div>
      <Table<Attendance>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.time.workDate, dataIndex: 'workDate', width: 110, render: formatDate },
          { title: tx.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
          { title: tx.time.sources.shiftCol, dataIndex: 'shiftCode', width: 90, render: (c?: string | null) => c || '—' },
          {
            title: tx.time.sources.roles.In, key: 'clockIn', width: 110,
            render: (_, r) => <ClockCell clock={r.clockIn} workDate={r.workDate} warn={(r.lateMinutes ?? 0) > 0} show={r.origin !== 'Manual' && r.status !== 'Leave' && !!r.shiftCode} />,
          },
          {
            title: tx.time.sources.roles.Out, key: 'clockOut', width: 110,
            render: (_, r) => <ClockCell clock={r.clockOut} workDate={r.workDate} warn={(r.earlyMinutes ?? 0) > 0} show={r.origin !== 'Manual' && r.status !== 'Leave' && !!r.shiftCode} />,
          },
          {
            title: tx.time.sources.lateEarly, key: 'lateEarly', width: 130,
            render: (_, r) => {
              const text = tx.time.sources.lateEarlyValue(r.lateMinutes ?? 0, r.earlyMinutes ?? 0);
              return text ? <Typography.Text type="warning">{text}</Typography.Text> : null;
            },
          },
          { title: tx.time.workedTime, dataIndex: 'workedMinutes', width: 100, render: minutes },
          { title: tx.time.overtimeTime, dataIndex: 'approvedOvertimeMinutes', width: 150, render: minutes },
          {
            title: tx.time.grid.duty, key: 'duty', width: 120,
            render: (_, x) => ((x.dutyCount ?? 0) > 0 ? tx.time.grid.dutyValue(x.dutyCount ?? 0, minutes(x.dutyMinutes ?? 0)) : '—'),
          },
          { title: tx.time.period, dataIndex: 'periodId', width: 130, render: (id: string) => periods.name(id) },
          {
            title: tx.time.sources.origin, dataIndex: 'origin', width: 170,
            render: (o: string) => <Tooltip title={tx.time.sources.originHints[o]}><Tag color={ORIGIN_COLOR[o]}>{tx.time.sources.origins[o] ?? o}</Tag></Tooltip>,
          },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string, r) => <><StatusTag status={s} pending={r.pendingApproval} />{r.pendingApproval && <WorkflowProgressButton resourceType="Attendance_Adjustment" resourceId={r.id} />}</> },
          { title: '', width: 90, render: (_, a) => <Button size="small" onClick={() => setViewing(a.id)}>{tx.common.detail}</Button> },
        ], q.data)}
      />
      </>)}
      <FormModal<{ employeeId: string; workDate: Dayjs; workedMinutes: number }>
        open={creating}
        title={tx.time.manual}
        extra={<Alert type="info" showIcon message={tx.time.manualHint} style={{ marginBottom: 12 }} />}
        initialValues={{ workDate: dayjs(), workedMinutes: 480 }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Attendance', { body: { employeeId: v.employeeId, workDate: toDateOnly(v.workDate) ?? '', workedMinutes: v.workedMinutes } }))
        }
        invalidate={[['attendance']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="employeeId" label={tx.cer.employee} rules={required}><EmployeeSelect /></Form.Item>
        <Form.Item name="workDate" label={tx.time.workDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        <Form.Item name="workedMinutes" label={tx.time.workedMinutes} rules={required}><InputNumber min={0} max={1440} /></Form.Item>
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
    { invalidate: [['attendance'], ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );
  const submitAdjustment = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Attendance_Adjustment/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [key, ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );

  return (
    <Drawer open={attendanceId !== null} onClose={onClose} width={900} destroyOnHidden
      title={a ? <><EmployeeName id={a.employeeId} /> · {formatDate(a.workDate)}</> : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {a && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={tx.common.status}><StatusTag status={a.status} pending={d?.pendingApproval} /><WorkflowProgressButton resourceType="Attendance" resourceId={a.id} /></Descriptions.Item>
            <Descriptions.Item label={tx.time.period}>{periods.name(a.periodId)}</Descriptions.Item>
            <Descriptions.Item label={tx.time.ruleVersion}>{a.ruleVersion}</Descriptions.Item>
            <Descriptions.Item label={tx.time.sources.origin} span={3}>
              <Tag color={ORIGIN_COLOR[d.origin ?? 'Calculated']}>{tx.time.sources.origins[d.origin ?? 'Calculated']}</Tag>
              <Typography.Text type="secondary">{tx.time.sources.originHints[d.origin ?? 'Calculated']}</Typography.Text>
            </Descriptions.Item>
            {d.shift && (
              <Descriptions.Item label={tx.time.sources.shift} span={3}>
                <Typography.Text strong>{d.shift.code} · {d.shift.name}</Typography.Text>{' '}
                {tx.time.sources.shiftTime(hhmm(d.shift.start), hhmm(d.shift.end), d.shift.breakMinutes)}
                <br />
                <Typography.Text type="secondary">{tx.time.sources.acceptWindow(ddhhmm(d.shift.acceptFrom), ddhhmm(d.shift.acceptTo))}</Typography.Text>
              </Descriptions.Item>
            )}
            {(d.extraShifts?.length ?? 0) > 0 && (
              <Descriptions.Item label={tx.time.grid.extraShifts} span={3}>
                <Space direction="vertical" size={2}>
                  {(d.extraShifts ?? []).map((x) => (
                    <span key={`${x.code}-${x.start}`}>
                      <Tag color={x.kind === 'Duty' ? 'purple' : 'orange'}>{tx.time.roster.kinds[x.kind] ?? x.kind}</Tag>
                      <Typography.Text strong>{x.code}</Typography.Text> · {ddhhmm(x.start)} – {ddhhmm(x.end)} ·{' '}
                      {tx.time.sources.roles.In} {x.clockIn ? hhmm(x.clockIn) : '—'} → {tx.time.sources.roles.Out} {x.clockOut ? hhmm(x.clockOut) : '—'} · {minutes(x.workedMinutes)}{' '}
                      <StatusTag status={x.status} />
                    </span>
                  ))}
                </Space>
              </Descriptions.Item>
            )}
            <Descriptions.Item label={tx.time.workedTime}>{minutes(a.workedMinutes)}</Descriptions.Item>
            <Descriptions.Item label={tx.time.overtimeTime}>{minutes(a.approvedOvertimeMinutes)}</Descriptions.Item>
            {(d.dutyCount ?? 0) > 0 && (
              <Descriptions.Item label={tx.time.grid.duty}>{tx.time.grid.dutyValue(d.dutyCount ?? 0, minutes(d.dutyMinutes ?? 0))}</Descriptions.Item>
            )}
            <Descriptions.Item label={tx.time.outside}>{d.outsideShiftMinutes}</Descriptions.Item>
            <Descriptions.Item label={tx.time.late}>{d.lateMinutes}</Descriptions.Item>
            <Descriptions.Item label={tx.time.early}>{d.earlyMinutes}</Descriptions.Item>
          </Descriptions>
          <Space wrap>
            {isManual && can(P.attendance.update) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
            {canResubmit && can(P.attendance.submit) && (
              <SubmitButton resourceType="Attendance" onConfirm={() => submit.mutate(a.id)} />
            )}
            {can(P.attendanceAdjustment.create) && <Button size="small" type="primary" onClick={() => setAdjusting(true)}>{tx.time.newAdjustment}</Button>}
          </Space>
          {!isManual && (
            <>
              <Typography.Title level={5} style={{ marginBottom: 0 }}>{tx.time.sources.punchTitle}</Typography.Title>
              <Typography.Text type="secondary">{tx.time.sources.punchHint}</Typography.Text>
              <ClientTable
                rowKey={(p) => `${p.occurredAt}|${p.source}`}
                size="small"
                dataSource={d.punchDetails ?? []}
                locale={{ emptyText: tx.time.sources.noPunch }}
                columns={[
                  { title: tx.time.occurredAt, dataIndex: 'occurredAt', width: 170, render: formatDateTime },
                  { title: tx.time.sources.kindFilter, dataIndex: 'kind', width: 190, render: (k: string) => <SourceTag kind={k} /> },
                  { title: tx.time.source, render: (_, p) => sourceLabel(p.kind, p.source, p.sourceName) },
                  {
                    // Lượt đầu / cuối trong các lượt được tính là mốc vào / ra của ca (FR-TIME-003); lượt giữa chỉ để đối chiếu.
                    title: tx.time.sources.role, width: 130,
                    render: (_, p) => {
                      const counted = (d.punchDetails ?? []).filter((x) => x.counted);
                      if (!p.counted || counted.length < 2) return null; // 1 lượt = thiếu lượt (Incomplete), không có mốc vào/ra
                      const role = p === counted[0] ? 'In' : p === counted[counted.length - 1] ? 'Out' : 'Middle';
                      return <Typography.Text strong={role !== 'Middle'} type={role === 'Middle' ? 'secondary' : undefined}>{tx.time.sources.roles[role]}</Typography.Text>;
                    },
                  },
                  {
                    title: '', dataIndex: 'counted', width: 210,
                    render: (c: boolean) => c
                      ? <Tag icon={<CheckCircleFilled />} color="success">{tx.time.sources.counted}</Tag>
                      : <Tag icon={<MinusCircleOutlined />}>{tx.time.sources.notCounted}</Tag>,
                  },
                ]}
              />
              {(d.uncountedMobilePunches ?? []).length > 0 && (
                <Alert
                  type="warning"
                  showIcon
                  icon={<ClockCircleOutlined />}
                  message={tx.time.sources.uncountedTitle}
                  description={
                    <Space direction="vertical" size={4}>
                      <Typography.Text type="secondary">{tx.time.sources.uncountedHint}</Typography.Text>
                      {(d.uncountedMobilePunches ?? []).map((m) => (
                        <Space key={m.id} size={4} wrap>
                          <Tag>{formatDateTime(m.occurredAt)}</Tag>
                          <Tag color={m.status === 'Rejected' ? 'red' : 'orange'}>{tx.time.mobile.punchStatuses[m.status] ?? m.status}</Tag>
                          {(m.reviewReason ?? '').split(',').filter(Boolean).map((x) => <Tag key={x}>{tx.time.mobile.reasons[x] ?? x}</Tag>)}
                        </Space>
                      ))}
                    </Space>
                  }
                />
              )}
            </>
          )}
          <ClientTable
            rowKey="id"
            size="small"
            title={() => tx.time.adjustments}
            dataSource={d.adjustments}
            columns={[
              { title: tx.shared.reason, dataIndex: 'reason' },
              { title: tx.time.proposed, dataIndex: 'proposedValue', ellipsis: true },
              { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string, x) => <StatusTag status={s} pending={pendingAdjustments.has(x.id)} /> },
              { title: tx.common.createdAt, dataIndex: 'createdAt', width: 140, render: formatDateTime },
              {
                title: '',
                width: 110,
                render: (_, x) => x.status === 'Draft' && !pendingAdjustments.has(x.id) && can(P.attendanceAdjustment.submit) && (
                  <SubmitButton resourceType="Attendance_Adjustment" onConfirm={() => submitAdjustment.mutate(x.id)} />
                ),
              },
            ]}
          />
          <FormModal<{ workedMinutes: number }>
            open={editing}
            title={tx.common.edit}
            initialValues={{ workedMinutes: a.workedMinutes }}
            versioned={{
              rowVersion: a.rowVersion,
              reload: async () => {
                const x = (await unwrap(api.GET('/api/v1/Attendance/{id}', { params: { path: { id: a.id } } }))).attendance;
                return { values: { workedMinutes: x.workedMinutes }, rowVersion: x.rowVersion };
              },
              compare: [{ name: 'workedMinutes', label: tx.time.workedMinutes }],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Attendance/{id}', { params: { path: { id: a.id } }, body: v, headers: ifMatch(rv ?? a.rowVersion) }))}
            invalidate={[['attendance']]}
            onClose={() => setEditing(false)}
          >
            <Form.Item name="workedMinutes" label={tx.time.workedMinutes} rules={required}><InputNumber min={0} max={1440} /></Form.Item>
          </FormModal>
          <FormModal<{ reason: string; workedMinutes: number | null; approvedOvertimeMinutes: number | null; status: string | null }>
            open={adjusting}
            title={tx.time.newAdjustment}
            extra={<Alert type="info" showIcon message={tx.time.adjustmentHint} style={{ marginBottom: 12 }} />}
            onSubmit={(v) =>
              unwrap(api.POST('/api/v1/Attendance/{id}/Adjustments', {
                params: { path: { id: a.id } },
                body: { reason: v.reason, workedMinutes: v.workedMinutes ?? null, approvedOvertimeMinutes: v.approvedOvertimeMinutes ?? null, status: v.status ?? null },
              }))
            }
            invalidate={[key]}
            onClose={() => setAdjusting(false)}
          >
            <Form.Item name="reason" label={tx.shared.reason} rules={[{ required: true, whitespace: true, message: tx.common.required }]}><Input.TextArea rows={3} /></Form.Item>
            <Space>
              <Form.Item name="workedMinutes" label={tx.time.workedMinutes}><InputNumber min={0} max={1440} /></Form.Item>
              <Form.Item name="approvedOvertimeMinutes" label={tx.time.overtime}><InputNumber min={0} max={1440} /></Form.Item>
            </Space>
            <Form.Item name="status" label={tx.time.proposedStatus}>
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
  const [kind, setKind] = useState<string>();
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
    <Card title={tx.time.raw}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <div style={{ width: 260 }}><EmployeeSelect value={employeeId} onChange={setEmployeeId} /></div>
          <DatePicker.RangePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" value={range} allowClear={false}
            onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
          <Select allowClear placeholder={tx.time.sources.kindFilter} style={{ width: 200 }} value={kind} onChange={setKind}
            options={Object.keys(SOURCE_KIND).map((k) => ({ value: k, label: tx.time.sources.kinds[k] }))} />
        </div>
        <div className="ems-toolbar-actions">
          {employeeId && <ExportButton type="Attendance_Raw" params={{ Employee_ID: employeeId, From: toIsoOffset(range[0]), To: toIsoOffset(range[1]) }} />}
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <ClientTable
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={(q.data ?? []).filter((r) => !kind || sourceKindOf(r.source) === kind)}
        pageSize={50}
        columns={[
          { title: tx.time.occurredAt, dataIndex: 'occurredAt', width: 170, render: formatDateTime },
          { title: tx.time.sources.kindFilter, dataIndex: 'source', width: 190, render: (src: string) => <SourceTag kind={sourceKindOf(src)} /> },
          { title: tx.time.source, dataIndex: 'source', width: 200, render: (src: string) => sourceLabel(sourceKindOf(src), src) || '—' },
          { title: tx.labels.idSuKien, dataIndex: 'sourceEventId' },
          { title: tx.common.createdAt, dataIndex: 'createdAt', width: 170, render: formatDateTime },
        ]}
      />
    </Card>
  );
}
