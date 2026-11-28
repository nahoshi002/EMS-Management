import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Card, Descriptions, Drawer, Empty, Form, Input, InputNumber, Select, Space, Statistic, Table, Tabs, Tag, Typography } from 'antd';
import { useEffect, useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal } from '@/shared/FormModal';
import { filterOption } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, ReportFileButtons, useOpenParam } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { ComponentsTable } from './PolicyPages';
import { EmployeeSelect } from '@/shared/pickers';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';

type Period = Schemas['PayrollPeriodViewDto'];
type Line = Schemas['PayrollLineDetailDto'];
type Batch = Schemas['PaymentBatchDto'];
type Adjustment = Schemas['PayrollAdjustmentViewDto'];
type PeriodStatus = 'Draft' | 'Approved' | 'Payment_Requested' | 'Partially_Paid' | 'Paid' | 'Closed';
const STATUSES: PeriodStatus[] = ['Draft', 'Approved', 'Payment_Requested', 'Partially_Paid', 'Paid', 'Closed'];
const required = [{ required: true, message: vi.common.required }];
const money = (n: number | null | undefined) => formatAmount(n);

/** API-PAY-01..07: kỳ lương từ kỳ công đã khóa và chính sách Active – tính, rà soát, trình duyệt, chi trả, khóa. */
export function PayrollPeriodsPage() {
  const { can } = useAuth();
  const list = useListState();
  const [status, setStatus] = useState<PeriodStatus>();
  const url = useUrlFilters();
  const [inProgress, setInProgress] = useState(() => url.flag('In_Progress'));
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
    queryKey: ['payrollPeriod', 'list', list.query, status, inProgress],
    queryFn: () => unwrap(api.GET('/api/v1/Payroll_Period', { params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(inProgress ? { In_Progress: true } : {}) } } })),
  });

  return (
    <Card title={vi.pay.periods}>
      <ViewFilterTag view={inProgress ? 'In_Progress' : undefined} onClear={() => { setInProgress(false); url.clear('In_Progress'); list.resetPage(); }} />
<ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Payroll_Period" exportParams={{ ...list.query, Status: status, In_Progress: inProgress || undefined }}
        onCreate={can(P.payrollPeriod.manage) ? () => setCreating(true) : undefined}
        filters={<Select allowClear placeholder={vi.common.status} style={{ width: 190 }} options={statusOptions(STATUSES)} value={status}
          onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <Table<Period>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 160 },
          { title: vi.time.version, dataIndex: 'versionNumber', width: 90 },
          { title: vi.common.status, dataIndex: 'status', width: 170, render: (s: string, p) => <StatusTag status={s} pending={p.pendingApproval} /> },
          { title: vi.common.updatedAt, width: 160, render: (_, p) => formatDateTime(p.updatedAt ?? p.createdAt) },
          { title: '', width: 90, render: (_, p) => <Button size="small" onClick={() => setViewing(p.id)}>{vi.common.detail}</Button> },
        ], q.data)}
      />
      <FormModal<Schemas['CreatePayrollPeriodRequest']>
        open={creating}
        title={`${vi.common.create} ${vi.pay.periods.toLowerCase()}`}
        onSubmit={async (v) => {
          const created = await unwrap(api.POST('/api/v1/Payroll_Period', { body: v }));
          setViewing(created.id);
        }}
        invalidate={[['payrollPeriod']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="code" label={vi.common.code} rules={required} extra={vi.labels.viDu202611}><Input /></Form.Item>
        <Form.Item name="attendancePeriodCode" label={vi.pay.attendancePeriodCode} rules={required}><Input /></Form.Item>
        <Form.Item name="salaryPolicyCode" label={vi.pay.salaryPolicyCode} rules={required}><Input /></Form.Item>
      </FormModal>
      <PeriodDrawer periodId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function PeriodDrawer({ periodId, onClose }: { periodId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const { message } = App.useApp();
  const [changingPolicy, setChangingPolicy] = useState(false);
  const key = ['payrollPeriod', 'detail', periodId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Payroll_Period/{id}', { params: { path: { id: periodId! } } })),
    enabled: periodId !== null,
  });
  const p = q.data;
  const lines = useQuery({
    queryKey: ['payrollPeriod', 'lines', periodId],
    queryFn: () => unwrap(api.GET('/api/v1/Payroll_Period/{id}/Lines', { params: { path: { id: periodId! } } })),
    enabled: periodId !== null && can(P.payrollLine.read),
  });

  const calculate = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Payroll_Period/{id}/Calculate', { params: { path: { id } } })),
    { invalidate: [['payrollPeriod']], success: (r) => vi.pay.calculated(r.lines, r.withErrors) },
  );
  const submit = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Payroll_Period/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [['payrollPeriod'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );
  const close = useApiMutation(
    (x: Period) => unwrap(api.POST('/api/v1/Payroll_Period/{id}/Close', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['payrollPeriod']] },
  );

  const report = async () => {
    try {
      await downloadFile(`/api/v1/Payroll_Period/Report?Payroll_Period_ID=${periodId}&Format=csv`, `quy-luong-${p?.code ?? ''}.csv`);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  const rows = lines.data ?? [];
  const totals = rows.reduce((t, l) => ({ gross: t.gross + l.grossAmount, ded: t.ded + l.deductionAmount, net: t.net + l.netAmount }), { gross: 0, ded: 0, net: 0 });
  const withErrors = rows.filter((l) => l.errors.length > 0).length;

  return (
    <Drawer open={periodId !== null} onClose={onClose} width={1180} destroyOnHidden title={p ? `${vi.pay.periods} ${p.code} v${p.versionNumber}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {p && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space size="large" wrap>
            <StatusTag status={p.status} pending={p.pendingApproval} />
            <WorkflowProgressButton resourceType="Payroll_Period" resourceId={p.id} />
            <Statistic title={vi.pay.lines} value={rows.length} />
            <Statistic title={vi.pay.gross} value={money(totals.gross)} />
            <Statistic title={vi.pay.deductions} value={money(totals.ded)} />
            <Statistic title={vi.pay.net} value={money(totals.net)} />
            {withErrors > 0 && <Statistic title={vi.pay.errors} value={withErrors} valueStyle={{ color: '#cf1322' }} />}
          </Space>
          <Space wrap>
            {p.status === 'Draft' && can(P.payrollPeriod.manage) && (
              <>
                <Button size="small" type="primary" loading={calculate.isPending} onClick={() => calculate.mutate(p.id)}>{vi.pay.calculate}</Button>
                <Button size="small" onClick={() => setChangingPolicy(true)}>{vi.pay.changePolicy}</Button>
              </>
            )}
            {p.status === 'Draft' && !p.pendingApproval && can(P.payrollPeriod.submit) && (
              <ConfirmButton title={`${vi.common.submitConfirm} ${vi.pay.submitHint}`} onConfirm={() => submit.mutate(p.id)}>{vi.common.submit}</ConfirmButton>
            )}
            {p.status === 'Paid' && can(P.payrollPeriod.close) && (
              <ConfirmButton title={vi.pay.closeConfirm} onConfirm={() => close.mutate(p)}>{vi.pay.close}</ConfirmButton>
            )}
            {can(P.payrollPeriod.report) && <Button size="small" icon={<DownloadOutlined />} onClick={() => void report()}>{vi.shared.downloadCsv}</Button>}
            {can(P.payrollPeriod.report) && <ReportFileButtons path="/api/v1/Payroll_Period/Report" params={{ Payroll_Period_ID: periodId }} name={`quy-luong-${p?.code ?? ''}`} />}
          </Space>
          <Tabs
            destroyOnHidden
            items={[
              { key: 'lines', label: vi.pay.lines, children: <LinesTable rows={rows} loading={lines.isFetching} /> },
              { key: 'review', label: vi.pay.review, children: <ReviewTab periodId={p.id} /> },
              ...(p.status === 'Draft' && can(P.payrollPeriod.manage) ? [{ key: 'items', label: vi.pay.items, children: <ItemsTab periodId={p.id} /> }] : []),
              { key: 'batches', label: vi.pay.batches, children: <BatchesTab period={p} lines={rows} /> },
              { key: 'adjustments', label: vi.pay.adjustments, children: <AdjustmentsTab period={p} lines={rows} /> },
            ]}
          />
          <FormModal<{ salaryPolicyCode: string }>
            open={changingPolicy}
            title={vi.pay.changePolicy}
            versioned={{
              rowVersion: p.rowVersion,
              reload: async () => {
                const x = await unwrap(api.GET('/api/v1/Payroll_Period/{id}', { params: { path: { id: p.id } } }));
                const policy = (await unwrap(api.GET('/api/v1/Salary_Policy'))).find((y) => y.id === x.salaryPolicyId);
                return { values: { salaryPolicyCode: policy?.code ?? '' }, rowVersion: x.rowVersion };
              },
              compare: [{ name: 'salaryPolicyCode', label: vi.pay.salaryPolicyCode }],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Payroll_Period/{id}', { params: { path: { id: p.id } }, body: v, headers: ifMatch(rv ?? p.rowVersion) }))}
            invalidate={[['payrollPeriod']]}
            onClose={() => setChangingPolicy(false)}
          >
            <Form.Item name="salaryPolicyCode" label={vi.pay.salaryPolicyCode} rules={required}><Input /></Form.Item>
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}

function LinesTable({ rows, loading }: { rows: Line[]; loading: boolean }) {
  return (
    <Table<Line>
      rowKey="id"
      size="small"
      loading={loading}
      dataSource={rows}
      pagination={{ pageSize: 50, hideOnSinglePage: true }}
      scroll={{ x: 1000 }}
      expandable={{
        expandedRowRender: (l) => (
          <Space direction="vertical" style={{ width: '100%' }}>
            <Descriptions size="small" column={4}>
              <Descriptions.Item label={vi.pay.position}>{l.positionCode}</Descriptions.Item>
              <Descriptions.Item label={vi.pay.baseSalary}>{money(l.baseSalary)}</Descriptions.Item>
              <Descriptions.Item label={vi.pay.paidDays}>{l.paidDays}</Descriptions.Item>
              <Descriptions.Item label={vi.time.overtime}>{l.overtimeMinutes}</Descriptions.Item>
              <Descriptions.Item label={vi.time.period}>{l.attendancePeriodCode} v{l.attendanceVersion}</Descriptions.Item>
              <Descriptions.Item label={vi.pay.policies}>{l.salaryPolicyCode} v{l.salaryPolicyVersion}</Descriptions.Item>
            </Descriptions>
            <ComponentsTable rows={l.components} />
          </Space>
        ),
      }}
      columns={[
        { title: vi.common.code, dataIndex: 'employeeCode', width: 110 },
        { title: vi.cer.employee, dataIndex: 'employeeName' },
        { title: vi.pay.gross, dataIndex: 'grossAmount', align: 'right', render: money },
        { title: vi.pay.deductions, dataIndex: 'deductionAmount', align: 'right', render: money },
        { title: vi.pay.net, dataIndex: 'netAmount', align: 'right', render: (n: number) => <strong>{money(n)}</strong> },
        { title: vi.pay.errors, dataIndex: 'errors', render: (e: string[]) => e.map((x) => <Tag key={x} color="red">{x}</Tag>) },
      ]}
    />
  );
}

/** FR-PAY-004: chênh lệch thực lĩnh so kỳ trước và cờ bất thường. */
function ReviewTab({ periodId }: { periodId: string }) {
  const q = useQuery({
    queryKey: ['payrollPeriod', 'review', periodId],
    queryFn: () => unwrap(api.GET('/api/v1/Payroll_Period/{id}/Review', { params: { path: { id: periodId } } })),
  });
  if (q.error) return <Alert type="error" showIcon message={errorMessage(q.error)} />;
  return (
    <>
      <Typography.Paragraph type="secondary">{vi.pay.previous}: {q.data?.previousPeriodCode ?? '—'}</Typography.Paragraph>
      <Table
        rowKey="employeeId"
        size="small"
        loading={q.isFetching}
        dataSource={[...(q.data?.rows ?? [])].sort((a, b) => b.flags.length - a.flags.length)}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        columns={[
          { title: vi.common.code, dataIndex: 'employeeCode', width: 120 },
          { title: vi.pay.net, dataIndex: 'net', align: 'right', render: money },
          { title: vi.pay.previous, dataIndex: 'previousNet', align: 'right', render: money },
          { title: vi.pay.change, dataIndex: 'change', align: 'right', render: (n: number | null) => (n === null ? '' : <span style={{ color: n < 0 ? '#cf1322' : undefined }}>{money(n)}</span>) },
          { title: vi.pay.flags, dataIndex: 'flags', render: (f: string[]) => f.map((x) => <Tag key={x} color="orange">{x}</Tag>) },
        ]}
      />
    </>
  );
}

interface ItemRow {
  employeeId: string;
  code: string;
  amount: number;
  note?: string;
}

/** FR-PAY-003: khoản phát sinh của kỳ (thay toàn bộ khoản của nhân viên trong danh sách). */
function ItemsTab({ periodId }: { periodId: string }) {
  const [form] = Form.useForm<{ items: ItemRow[] }>();
  const save = useApiMutation(
    (items: ItemRow[]) =>
      unwrap(api.POST('/api/v1/Payroll_Period/{id}/Items', {
        params: { path: { id: periodId } },
        body: { items: items.map((i) => ({ employeeId: i.employeeId, code: i.code, amount: i.amount, note: i.note || null })) },
      })),
    { invalidate: [['payrollPeriod']], success: (n) => `${vi.common.saved} (${n})` },
  );
  return (
    <>
      <Alert type="info" showIcon message={vi.pay.itemsHint} style={{ marginBottom: 12 }} />
      <Form form={form} initialValues={{ items: [] }} onFinish={(v) => save.mutate(v.items)}>
        <Form.List name="items">
          {(fields, { add, remove }) => (
            <>
              {fields.map((field) => (
                <Space key={field.key} align="start" wrap>
                  <Form.Item name={[field.name, 'employeeId']} rules={required}>
                    <EmployeeSelect allowClear={false} placeholder={vi.cer.employee} style={{ width: 260 }} />
                  </Form.Item>
                  <Form.Item name={[field.name, 'code']} rules={required}><Input placeholder={vi.pay.itemCode} style={{ width: 140 }} /></Form.Item>
                  <Form.Item name={[field.name, 'amount']} rules={required}><InputNumber placeholder={vi.pay.amount} style={{ width: 160 }} /></Form.Item>
                  <Form.Item name={[field.name, 'note']}><Input placeholder={vi.shared.note} style={{ width: 220 }} /></Form.Item>
                  <Button danger onClick={() => remove(field.name)}>−</Button>
                </Space>
              ))}
              <Space>
                <Button onClick={() => add({ amount: 0 })}>{vi.pay.addItem}</Button>
                <Button type="primary" htmlType="submit" loading={save.isPending} disabled={fields.length === 0}>{vi.common.save}</Button>
              </Space>
            </>
          )}
        </Form.List>
      </Form>
    </>
  );
}

/** FR-PAY-007: lô đề nghị chi, danh sách chi CSV, ghi kết quả đủ/một phần, hủy lô chưa có kết quả. */
function BatchesTab({ period, lines }: { period: Period; lines: Line[] }) {
  const { can } = useAuth();
  const { message } = App.useApp();
  const canManage = can(P.paymentBatch.manage);
  const [creating, setCreating] = useState(false);
  const [reconciling, setReconciling] = useState<Batch | null>(null);
  const key = ['payrollPeriod', 'batches', period.id];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Payroll_Period/{id}/Payment_Batches', { params: { path: { id: period.id } } })),
  });

  const cancel = useApiMutation(
    (b: Batch) => unwrap(api.POST('/api/v1/Payment_Batch/{id}/Cancel', { params: { path: { id: b.id } }, headers: ifMatch(b.rowVersion) })),
    { invalidate: [key, ['payrollPeriod']] },
  );

  const download = async (b: Batch) => {
    try {
      await downloadFile(`/api/v1/Payment_Batch/${b.id}/List`, `chi-luong-${b.number}.csv`);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  const canCreate = canManage && ['Approved', 'Partially_Paid', 'Payment_Requested'].includes(period.status);

  return (
    <>
      {canCreate && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>{vi.pay.newBatch}</Button>}
      {!q.isFetching && (q.data ?? []).length === 0 ? (
        <Empty />
      ) : (
        <Table<Batch>
          rowKey="id"
          size="small"
          loading={q.isFetching}
          dataSource={q.data ?? []}
          pagination={false}
          columns={[
            { title: vi.pay.batchNumber, dataIndex: 'number' },
            { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
            { title: vi.pay.reconciledAt, dataIndex: 'reconciledAt', width: 160, render: formatDateTime },
            {
              title: vi.common.actions,
              width: 340,
              render: (_, b) => (
                <Space wrap>
                  <Button size="small" icon={<DownloadOutlined />} onClick={() => void download(b)}>{vi.pay.paymentList}</Button>
                  {canManage && b.status === 'Requested' && (
                    <>
                      <Button size="small" type="primary" onClick={() => setReconciling(b)}>{vi.pay.reconcile}</Button>
                      <ConfirmButton title={`${vi.shared.cancel} ${b.number}?`} danger onConfirm={() => cancel.mutate(b)}>{vi.shared.cancel}</ConfirmButton>
                    </>
                  )}
                </Space>
              ),
            },
          ]}
        />
      )}
      <FormModal<{ number: string }>
        open={creating}
        title={vi.pay.newBatch}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Payroll_Period/{id}/Payment_Batches', { params: { path: { id: period.id } }, body: v }))}
        invalidate={[key, ['payrollPeriod']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="number" label={vi.pay.batchNumber} rules={required}><Input /></Form.Item>
      </FormModal>
      <FormModal<{ unpaidEmployeeIds: string[]; note: string | null }>
        open={reconciling !== null}
        title={`${vi.pay.reconcile} ${reconciling?.number ?? ''}`}
        initialValues={{ unpaidEmployeeIds: [] }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Payment_Batch/{id}/Reconcile', {
            params: { path: { id: reconciling!.id } },
            body: { unpaidEmployeeIds: v.unpaidEmployeeIds ?? [], note: v.note || null },
            headers: ifMatch(reconciling!.rowVersion),
          }))
        }
        invalidate={[key, ['payrollPeriod']]}
        onClose={() => setReconciling(null)}
      >
        <Form.Item name="unpaidEmployeeIds" label={vi.pay.unpaid} extra={vi.pay.unpaidHint}>
          <Select mode="multiple" showSearch filterOption={filterOption}
            options={lines.map((l) => ({ value: l.employeeId, label: `${l.employeeCode ?? shortId(l.employeeId)} · ${l.employeeName ?? ''}` }))} />
        </Form.Item>
        <Form.Item name="note" label={vi.shared.note}><Input.TextArea rows={2} /></Form.Item>
      </FormModal>
    </>
  );
}

/** FR-PAY-005: điều chỉnh truy lĩnh/khấu trừ cho dòng của kỳ đã duyệt; duyệt xong tính vào kỳ kế tiếp. */
function AdjustmentsTab({ period, lines }: { period: Period; lines: Line[] }) {
  const { can } = useAuth();
  const [creating, setCreating] = useState(false);
  const key = ['payrollPeriod', 'adjustments', period.id];
  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Payroll_Period/{id}/Adjustments', { params: { path: { id: period.id } } })),
  });
  const submit = useApiMutation(
    (a: Adjustment) => unwrap(api.POST('/api/v1/Payroll_Adjustment/{id}/Submit', { params: { path: { id: a.id } } })),
    { invalidate: [key, ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );
  const lineLabel = (id: string) => {
    const l = lines.find((x) => x.id === id);
    return l ? `${l.employeeCode ?? ''} · ${l.employeeName ?? ''}` : shortId(id);
  };
  const released = period.status !== 'Draft';

  return (
    <>
      <Alert type="info" showIcon message={vi.pay.adjustmentHint} style={{ marginBottom: 12 }} />
      {released && can(P.payrollAdjustment.create) && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>{vi.pay.newAdjustment}</Button>}
      <Table<Adjustment>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={false}
        columns={[
          { title: vi.cer.employee, dataIndex: 'payrollLineId', render: lineLabel },
          { title: vi.pay.amount, dataIndex: 'amount', align: 'right', render: (n: number) => <span style={{ color: n < 0 ? '#cf1322' : undefined }}>{money(n)}</span> },
          { title: vi.shared.reason, dataIndex: 'reason' },
          { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string, a) => <><StatusTag status={s} pending={a.pendingApproval} />{a.pendingApproval && <WorkflowProgressButton resourceType="Payroll_Adjustment" resourceId={a.id} />}</> },
          {
            title: '',
            width: 110,
            render: (_, a) => a.status === 'Draft' && !a.pendingApproval && can(P.payrollAdjustment.submit) && (
              <ConfirmButton title={vi.common.submitConfirm} onConfirm={() => submit.mutate(a)}>{vi.common.submit}</ConfirmButton>
            ),
          },
        ]}
      />
      <FormModal<Schemas['CreatePayrollAdjustmentRequest']>
        open={creating}
        title={vi.pay.newAdjustment}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Payroll_Adjustment', { body: v }))}
        invalidate={[key]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="payrollLineId" label={vi.cer.employee} rules={required}>
          <Select showSearch filterOption={filterOption} options={lines.map((l) => ({ value: l.id, label: lineLabel(l.id) }))} />
        </Form.Item>
        <Form.Item name="amount" label={vi.pay.amount} rules={required} extra={vi.labels.soDuongTruyLinhSoAm}><InputNumber style={{ width: 220 }} /></Form.Item>
        <Form.Item name="reason" label={vi.shared.reason} rules={[{ required: true, whitespace: true, message: vi.common.required }]}><Input.TextArea rows={2} /></Form.Item>
      </FormModal>
    </>
  );
}

/** FR-PAY-006: phiếu lương của tôi (kỳ đã duyệt; máy chủ ghi Audit_Log mỗi lần xem). */
export function PayslipsPage() {
  const q = useQuery({ queryKey: ['payslip', 'mine'], queryFn: () => unwrap(api.GET('/api/v1/Payslip/Mine')) });
  return (
    <Card title={vi.pay.payslips}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {!q.isFetching && (q.data ?? []).length === 0 && <Empty />}
      <Space direction="vertical" size="large" style={{ width: '100%' }}>
        {(q.data ?? []).map((s) => (
          <Card key={`${s.periodCode}-${s.line.id}`} type="inner" title={<Space>{s.periodCode}<StatusTag status={s.periodStatus} /></Space>}>
            <Space size="large" wrap style={{ marginBottom: 12 }}>
              <Statistic title={vi.pay.gross} value={money(s.line.grossAmount)} />
              <Statistic title={vi.pay.deductions} value={money(s.line.deductionAmount)} />
              <Statistic title={vi.pay.net} value={money(s.line.netAmount)} valueStyle={{ color: '#3f8600' }} />
              <Statistic title={vi.pay.paidDays} value={s.line.paidDays} />
            </Space>
            <ComponentsTable rows={s.line.components} />
          </Card>
        ))}
      </Space>
    </Card>
  );
}
