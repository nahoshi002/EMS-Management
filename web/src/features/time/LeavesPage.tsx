import { ReloadOutlined, PlusOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, AutoComplete, Button, Card, DatePicker, Form, Input, InputNumber, Select, Space, Table, Tabs } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, rawFetch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDateTime, toIsoOffset } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal } from '@/shared/FormModal';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ExportButton, useOpenParam } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { AdvancedSearch } from '@/shared/columnFilters';
import { useApprovalPolicy } from '@/shared/approvalPolicy';

type Leave = Schemas['LeaveRequestListItemDto'];
type LeaveStatus = 'Draft' | 'Pending_Approval' | 'Approved' | 'Rejected' | 'Cancelled';
/** "Chờ duyệt" không phải trạng thái lưu (đơn vẫn Nháp khi đang duyệt) → lọc bằng Pending_Approval; "Nháp" = nháp chưa trình. */
const statusQuery = (s?: LeaveStatus) =>
  s === 'Pending_Approval' ? { Pending_Approval: true } : s === 'Draft' ? { Status: s, Pending_Approval: false } : s ? { Status: s } : {};

interface LeaveValues {
  employeeId: string;
  type: string;
  range: [Dayjs, Dayjs];
  reason: string | null;
}

const required = [{ required: true, message: vi.common.required }];
/** Gợi ý loại nghỉ – giá trị thật do cấu hình máy chủ quyết định (Attendance:LeaveTypes). */
const TYPE_SUGGESTIONS = Object.entries(vi.time.leaveTypes).map(([value, label]) => ({ value, label: `${label} (${value})` }));
const leaveTypeName = (code: string) => vi.time.leaveTypes[code] ?? code;

/** API-TIME-08, FR-TIME-004: đơn nghỉ (nháp, trình, hủy có duyệt) và quỹ phép năm. */
export function LeavesPage() {
  const { can } = useAuth();
  const approval = useApprovalPolicy('Leave_Request'); // ADR-0010: tắt duyệt → nút "Xác nhận"
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const list = useListState();
  const url = useUrlFilters();
  const [onDate, setOnDate] = useState(() => url.get('On_Date'));
  const [employeeId, setEmployeeId] = useState<string | null>(null);
  const [status, setStatus] = useState<LeaveStatus>();
  const [editing, setEditing] = useState<Leave | null | undefined>(undefined);
  const [highlight, setHighlight] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();

  useEffect(() => {
    if (!openId) return;
    setHighlight(openId);
    clearOpen();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const q = useQuery({
    queryKey: ['leave', 'list', list.query, employeeId, status, onDate],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Leave_Request', {
        params: { query: { ...list.query, ...(employeeId ? { Employee_ID: employeeId } : {}), ...statusQuery(status), ...(onDate ? { On_Date: onDate } : {}) } },
      })),
  });

  const run = async (fn: () => Promise<unknown>, success: string) => {
    try {
      await fn();
      await queryClient.invalidateQueries({ queryKey: ['leave'] });
      await queryClient.invalidateQueries({ queryKey: ['workflowTask'] });
      message.success(success);
    } catch (e) {
      message.error(errorMessage(e), 6);
    }
  };

  const submit = (l: Leave) => run(() => unwrap(api.POST('/api/v1/Leave_Request/{id}/Submit', { params: { path: { id: l.id } } })), vi.common.submitted);
  // Hủy: nháp → 200 hủy ngay; đã duyệt → 202 trình hủy qua SYS (FR-TIME-004).
  const cancel = (l: Leave) =>
    run(async () => {
      const res = await rawFetch(`/api/v1/Leave_Request/${l.id}/Cancel`, { method: 'POST', headers: ifMatch(l.rowVersion) });
      if (res.status === 202) message.info(vi.time.cancelSubmitted);
    }, vi.common.done);

  const rows = (q.data?.items ?? []).filter((l) => !highlight || l.id === highlight);

  const toBody = (v: LeaveValues) => ({
    employeeId: v.employeeId,
    type: v.type.trim(),
    startAt: toIsoOffset(v.range[0]) ?? '',
    endAt: toIsoOffset(v.range[1]) ?? '',
    reason: v.reason || null,
  });

  return (
    <Card title={vi.time.leaves}>
      <Tabs
        items={[
          {
            key: 'requests',
            label: vi.time.leaves,
            children: (
              <>
                <div className="ems-toolbar">
                  <div className="ems-toolbar-filters">
                    <ViewFilterTag view={onDate ? 'Today' : undefined} onClear={() => { setOnDate(undefined); url.clear('On_Date'); list.resetPage(); }} />
                    <Input.Search allowClear placeholder={vi.common.searchLeave} onSearch={list.setSearch} style={{ width: 260 }} />
                    <AdvancedSearch fields={q.data?.fields} filters={list.filters} setFilters={list.setFilters} labels={list.labels} scope={window.location.pathname} />
                    <div style={{ width: 240 }}><EmployeeSelect value={employeeId} onChange={(v) => { setEmployeeId(v); list.resetPage(); }} /></div>
                    <Select allowClear placeholder={vi.common.status} style={{ width: 160 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
                      options={statusOptions(['Draft', 'Pending_Approval', 'Approved', 'Rejected', 'Cancelled'])} />
                    {highlight && <Button onClick={() => setHighlight(null)}>{vi.common.all}</Button>}
                  </div>
                  <div className="ems-toolbar-actions">
                    <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{vi.common.reload}</Button>
                    <ExportButton type="Leave_Request" params={{ ...list.query, Employee_ID: employeeId, ...statusQuery(status), On_Date: onDate }} />
                    {can(P.leave.create) && <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing(null)}>{vi.common.create}</Button>}
                  </div>
                </div>
                <Table<Leave>
                  rowKey="id"
                  loading={q.isFetching}
                  dataSource={rows}
                  pagination={list.pagination(q.data)}
                  columns={list.columns([
                    { title: vi.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
                    { title: vi.time.leaveType, dataIndex: 'type', width: 140, render: leaveTypeName },
                    { title: vi.ast.startAt, dataIndex: 'startAt', width: 150, render: formatDateTime },
                    { title: vi.ast.endAt, dataIndex: 'endAt', width: 150, render: formatDateTime },
                    { title: vi.shared.reason, dataIndex: 'reason', ellipsis: true },
                    {
                      title: vi.common.status, dataIndex: 'status', width: 130,
                      render: (s: string, l) => <Space size={4} wrap><StatusTag status={s} pending={l.pendingApproval} />{l.pendingApproval && <WorkflowProgressButton resourceType="Leave_Request" resourceId={l.id} />}{l.pendingCancellation && <StatusTag status="Pending_Cancellation" />}</Space>,
                    },
                    {
                      title: vi.common.actions,
                      width: 230,
                      render: (_, l) => (
                        <Space wrap>
                          {l.status === 'Draft' && can(P.leave.create) && <Button size="small" onClick={() => setEditing(l)}>{vi.common.edit}</Button>}
                          {l.status === 'Draft' && !l.pendingApproval && can(P.leave.submit) && (
                            <ConfirmButton title={approval.approvalEnabled ? vi.common.submitConfirm : vi.approvalMode.confirmHint} onConfirm={() => void submit(l)}>{approval.approvalEnabled ? vi.common.submit : vi.approvalMode.confirm}</ConfirmButton>
                          )}
                          {['Draft', 'Approved'].includes(l.status) && !l.pendingCancellation && can(P.leave.cancel) && (
                            <ConfirmButton title={vi.time.cancelLeaveConfirm} danger onConfirm={() => void cancel(l)}>{vi.shared.cancel}</ConfirmButton>
                          )}
                        </Space>
                      ),
                    },
                  ], q.data)}
                />
              </>
            ),
          },
          { key: 'balance', label: vi.time.balance, children: <BalancePanel /> },
        ]}
      />
      <FormModal<LeaveValues>
        open={editing !== undefined}
        title={editing ? vi.common.edit : `${vi.common.create} ${vi.time.leaves.toLowerCase()}`}
        initialValues={
          editing
            ? { employeeId: editing.employeeId, type: editing.type, range: [dayjs(editing.startAt), dayjs(editing.endAt)], reason: editing.reason }
            : { employeeId: employeeId ?? undefined, type: 'Annual', range: [dayjs().add(1, 'day').hour(8).minute(0), dayjs().add(1, 'day').hour(17).minute(0)] }
        }
        versioned={editing ? {
          rowVersion: editing.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Leave_Request', { params: { query: { Employee_ID: editing.employeeId, Page_Size: 200 } } }))).items.find((y) => y.id === editing.id);
            if (!x) throw new Error(vi.common.notFound);
            return { values: { employeeId: x.employeeId, type: x.type, range: [dayjs(x.startAt), dayjs(x.endAt)], reason: x.reason ?? undefined }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'type', label: vi.time.leaveType },
            { name: 'range', label: `${vi.ast.startAt} – ${vi.ast.endAt}`, format: (v) => (Array.isArray(v) ? v.map((d: Dayjs | null) => (d ? d.format('DD/MM/YYYY HH:mm') : '…')).join(' – ') : '—') },
            { name: 'reason', label: vi.shared.reason },
          ],
        } : undefined}
        onSubmit={(v, rv) =>
          editing
            ? unwrap(api.PATCH('/api/v1/Leave_Request/{id}', { params: { path: { id: editing.id } }, body: toBody(v), headers: ifMatch(rv ?? editing.rowVersion) }))
            : unwrap(api.POST('/api/v1/Leave_Request', { body: toBody(v) }))
        }
        invalidate={[['leave']]}
        onClose={() => setEditing(undefined)}
      >
        <Form.Item name="employeeId" label={vi.cer.employee} rules={required}><EmployeeSelect /></Form.Item>
        <Form.Item name="type" label={vi.time.leaveType} rules={required} extra={vi.time.leaveTypeHint}>
          <AutoComplete options={TYPE_SUGGESTIONS} />
        </Form.Item>
        <Form.Item name="range" label={`${vi.ast.startAt} – ${vi.ast.endAt}`} rules={required}>
          <DatePicker.RangePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} />
        </Form.Item>
        <Form.Item name="reason" label={vi.shared.reason}><Input.TextArea rows={2} /></Form.Item>
      </FormModal>
    </Card>
  );
}

function BalancePanel() {
  const [employeeId, setEmployeeId] = useState<string | null>(null);
  const [year, setYear] = useState(dayjs().year());
  const q = useQuery({
    queryKey: ['leave', 'balance', employeeId, year],
    queryFn: () => unwrap(api.GET('/api/v1/Leave_Request/Balance', { params: { query: { Employee_ID: employeeId!, Year: year } } })),
    enabled: !!employeeId,
  });
  return (
    <>
      <Space wrap style={{ marginBottom: 16 }}>
        <div style={{ width: 260 }}><EmployeeSelect value={employeeId} onChange={setEmployeeId} /></div>
        {vi.time.year}
        <InputNumber min={2000} max={2100} value={year} onChange={(v) => setYear(v ?? dayjs().year())} />
      </Space>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table
        rowKey="type"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={false}
        columns={[
          { title: vi.time.leaveType, dataIndex: 'type', render: leaveTypeName },
          { title: vi.time.entitlement, dataIndex: 'entitlement', render: (n: number) => formatAmount(n) },
          { title: vi.time.used, dataIndex: 'used', render: (n: number) => formatAmount(n) },
          { title: vi.time.pending, dataIndex: 'pending', render: (n: number) => formatAmount(n) },
          { title: vi.time.remaining, dataIndex: 'remaining', render: (n: number) => <strong>{formatAmount(n)}</strong> },
        ]}
      />
    </>
  );
}
