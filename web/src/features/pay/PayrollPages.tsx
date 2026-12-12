import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Card, Descriptions, Drawer, Empty, Form, Input, InputNumber, Select, Space, Statistic, Table, Tabs, Tag, Typography } from 'antd';
import { useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, ReportFileButtons, useOpenParamEffect } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { ComponentsTable } from './PolicyPages';
import { BatchBankActions } from './BankPayments';
import { EmployeeSelect } from '@/shared/pickers';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Period = Schemas['PayrollPeriodViewDto'];
type Line = Schemas['PayrollLineDetailDto'];
type Batch = Schemas['PaymentBatchDto'];
type Adjustment = Schemas['PayrollAdjustmentViewDto'];
type PeriodStatus = 'Draft' | 'Approved' | 'Payment_Requested' | 'Partially_Paid' | 'Paid' | 'Closed' | 'Cancelled';
const STATUSES: PeriodStatus[] = ['Draft', 'Approved', 'Payment_Requested', 'Partially_Paid', 'Paid', 'Closed', 'Cancelled'];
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
  useOpenParamEffect((id) => setViewing(id));

  const q = useQuery({
    queryKey: ['payrollPeriod', 'list', list.query, status, inProgress],
    queryFn: () => unwrap(api.GET('/api/v1/Payroll_Period', { params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(inProgress ? { In_Progress: true } : {}) } } })),
  });

  return (
    <Card title={tx.pay.periods}>
      <ViewFilterTag view={inProgress ? 'In_Progress' : undefined} onClear={() => { setInProgress(false); url.clear('In_Progress'); list.resetPage(); }} />
<ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Payroll_Period" exportParams={{ ...list.query, Status: status, In_Progress: inProgress || undefined }}
        onCreate={can(P.payrollPeriod.manage) ? () => setCreating(true) : undefined}
        filters={<Select allowClear placeholder={tx.common.status} style={{ width: 190 }} options={statusOptions(STATUSES)} value={status}
          onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <Table<Period>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.common.code, dataIndex: 'code', width: 160 },
          { title: tx.time.version, dataIndex: 'versionNumber', width: 90 },
          { title: tx.common.status, dataIndex: 'status', width: 170, render: (s: string, p) => <StatusTag status={s} pending={p.pendingApproval} /> },
          { title: tx.common.updatedAt, width: 160, render: (_, p) => formatDateTime(p.updatedAt ?? p.createdAt) },
          { title: '', width: 90, render: (_, p) => <Button size="small" onClick={() => setViewing(p.id)}>{tx.common.detail}</Button> },
        ], q.data)}
      />
      <FormModal<Schemas['CreatePayrollPeriodRequest']>
        open={creating}
        title={`${tx.common.create} ${tx.pay.periods.toLowerCase()}`}
        onSubmit={async (v) => {
          const created = await unwrap(api.POST('/api/v1/Payroll_Period', { body: v }));
          setViewing(created.id);
        }}
        invalidate={[['payrollPeriod']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="code" label={tx.common.code} rules={required} extra={tx.labels.viDu202611}><Input /></Form.Item>
        <Form.Item name="attendancePeriodCode" label={tx.pay.attendancePeriodCode} rules={required}><Input /></Form.Item>
        <Form.Item name="salaryPolicyCode" label={tx.pay.salaryPolicyCode} rules={required}><Input /></Form.Item>
      </FormModal>
      <PeriodDrawer periodId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

export function PeriodDrawer({ periodId, onClose }: { periodId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const { message } = App.useApp();
  const [changingPolicy, setChangingPolicy] = useState(false);
  const [cancelling, setCancelling] = useState(false);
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
    { invalidate: [['payrollPeriod']], success: (r) => tx.pay.calculated(r.lines, r.withErrors) },
  );
  const submit = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Payroll_Period/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [['payrollPeriod'], ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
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
    <Drawer open={periodId !== null} onClose={onClose} width={1180} destroyOnHidden title={p ? `${tx.pay.periods} ${p.code} v${p.versionNumber}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {p && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space size="large" wrap>
            <StatusTag status={p.status} pending={p.pendingApproval} />
            <WorkflowProgressButton resourceType="Payroll_Period" resourceId={p.id} />
            <Statistic title={tx.pay.lines} value={rows.length} />
            <Statistic title={tx.pay.gross} value={money(totals.gross)} />
            <Statistic title={tx.pay.deductions} value={money(totals.ded)} />
            <Statistic title={tx.pay.net} value={money(totals.net)} />
            {withErrors > 0 && <Statistic title={tx.pay.errors} value={withErrors} valueStyle={{ color: 'var(--ems-danger)' }} />}
          </Space>
          <Space wrap>
            {p.status === 'Draft' && can(P.payrollPeriod.manage) && (
              <>
                <Button size="small" type="primary" loading={calculate.isPending} onClick={() => calculate.mutate(p.id)}>{tx.pay.calculate}</Button>
                <Button size="small" onClick={() => setChangingPolicy(true)}>{tx.pay.changePolicy}</Button>
              </>
            )}
            {p.status === 'Draft' && !p.pendingApproval && can(P.payrollPeriod.submit) && (
              <SubmitButton resourceType="Payroll_Period" hint={tx.pay.submitHint} onConfirm={() => submit.mutate(p.id)} />
            )}
            {/* Rà soát A3: hủy bảng lương nháp (lý do + If-Match); kỳ công được dùng cho bảng lương mới. */}
            {p.status === 'Draft' && !p.pendingApproval && can(P.payrollPeriod.manage) && (
              <Button size="small" danger onClick={() => setCancelling(true)}>{tx.pay.cancelPeriod}</Button>
            )}
            {p.status === 'Paid' && can(P.payrollPeriod.close) && (
              <ConfirmButton title={tx.pay.closeConfirm} onConfirm={() => close.mutate(p)}>{tx.pay.close}</ConfirmButton>
            )}
            {can(P.payrollPeriod.report) && <Button size="small" icon={<DownloadOutlined />} onClick={() => void report()}>{tx.shared.downloadCsv}</Button>}
            {can(P.payrollPeriod.report) && <ReportFileButtons path="/api/v1/Payroll_Period/Report" params={{ Payroll_Period_ID: periodId }} name={`quy-luong-${p?.code ?? ''}`} />}
          </Space>
          <Tabs
            destroyOnHidden
            items={[
              { key: 'lines', label: tx.pay.lines, children: <LinesTable rows={rows} loading={lines.isFetching} /> },
              { key: 'review', label: tx.pay.review, children: <ReviewTab periodId={p.id} /> },
              ...(p.status === 'Draft' && can(P.payrollPeriod.manage) ? [{ key: 'items', label: tx.pay.items, children: <ItemsTab periodId={p.id} /> }] : []),
              { key: 'batches', label: tx.pay.batches, children: <BatchesTab period={p} lines={rows} /> },
              { key: 'adjustments', label: tx.pay.adjustments, children: <AdjustmentsTab period={p} lines={rows} /> },
            ]}
          />
          <FormModal<{ salaryPolicyCode: string }>
            open={changingPolicy}
            title={tx.pay.changePolicy}
            versioned={{
              rowVersion: p.rowVersion,
              reload: async () => {
                const x = await unwrap(api.GET('/api/v1/Payroll_Period/{id}', { params: { path: { id: p.id } } }));
                const policy = (await unwrap(api.GET('/api/v1/Salary_Policy'))).find((y) => y.id === x.salaryPolicyId);
                return { values: { salaryPolicyCode: policy?.code ?? '' }, rowVersion: x.rowVersion };
              },
              compare: [{ name: 'salaryPolicyCode', label: tx.pay.salaryPolicyCode }],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Payroll_Period/{id}', { params: { path: { id: p.id } }, body: v, headers: ifMatch(rv ?? p.rowVersion) }))}
            invalidate={[['payrollPeriod']]}
            onClose={() => setChangingPolicy(false)}
          >
            <Form.Item name="salaryPolicyCode" label={tx.pay.salaryPolicyCode} rules={required}><Input /></Form.Item>
          </FormModal>
          <ReasonModal
            open={cancelling}
            title={`${tx.pay.cancelPeriod} ${p.code}`}
            okText={tx.pay.cancelPeriod}
            extra={<Alert type="warning" showIcon message={tx.pay.cancelPeriodHint} style={{ marginBottom: 12 }} />}
            onSubmit={async (reason) => {
              await unwrap(api.POST('/api/v1/Payroll_Period/{id}/Cancel', { params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion), body: { reason } }));
              message.success(tx.pay.periodCancelled);
            }}
            invalidate={[['payrollPeriod']]}
            onClose={() => setCancelling(false)}
          />
        </Space>
      )}
    </Drawer>
  );
}

function LinesTable({ rows, loading }: { rows: Line[]; loading: boolean }) {
  return (
    <ClientTable<Line>
      rowKey="id"
      size="small"
      loading={loading}
      dataSource={rows}
      pageSize={50}
      scroll={{ x: 1000 }}
      expandable={{
        expandedRowRender: (l) => (
          <Space direction="vertical" style={{ width: '100%' }}>
            <Descriptions size="small" column={4}>
              <Descriptions.Item label={tx.pay.position}>{l.positionCode}</Descriptions.Item>
              <Descriptions.Item label={tx.pay.baseSalary}>{money(l.baseSalary)}</Descriptions.Item>
              <Descriptions.Item label={tx.pay.paidDays}>{l.paidDays}</Descriptions.Item>
              <Descriptions.Item label={tx.time.overtime}>{l.overtimeMinutes}</Descriptions.Item>
              <Descriptions.Item label={tx.time.period}>{l.attendancePeriodCode} v{l.attendanceVersion}</Descriptions.Item>
              <Descriptions.Item label={tx.pay.policies}>{l.salaryPolicyCode} v{l.salaryPolicyVersion}</Descriptions.Item>
            </Descriptions>
            <ComponentsTable rows={l.components} />
          </Space>
        ),
      }}
      columns={[
        { title: tx.common.code, dataIndex: 'employeeCode', width: 110 },
        { title: tx.cer.employee, dataIndex: 'employeeName' },
        { title: tx.pay.gross, dataIndex: 'grossAmount', align: 'right', render: money },
        { title: tx.pay.deductions, dataIndex: 'deductionAmount', align: 'right', render: money },
        { title: tx.pay.net, dataIndex: 'netAmount', align: 'right', render: (n: number) => <strong>{money(n)}</strong> },
        { title: tx.pay.errors, dataIndex: 'errors', render: (e: string[]) => e.map((x) => <Tag key={x} color="red">{x}</Tag>) },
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
      <Typography.Paragraph type="secondary">{tx.pay.previous}: {q.data?.previousPeriodCode ?? '—'}</Typography.Paragraph>
      <ClientTable
        rowKey="employeeId"
        size="small"
        loading={q.isFetching}
        dataSource={[...(q.data?.rows ?? [])].sort((a, b) => b.flags.length - a.flags.length)}
        pageSize={50}
        columns={[
          { title: tx.common.code, dataIndex: 'employeeCode', width: 120 },
          { title: tx.pay.net, dataIndex: 'net', align: 'right', render: money },
          { title: tx.pay.previous, dataIndex: 'previousNet', align: 'right', render: money },
          { title: tx.pay.change, dataIndex: 'change', align: 'right', render: (n: number | null) => (n === null ? '' : <span style={{ color: n < 0 ? 'var(--ems-danger)' : undefined }}>{money(n)}</span>) },
          { title: tx.pay.flags, dataIndex: 'flags', render: (f: string[]) => f.map((x) => <Tag key={x} color="orange">{x}</Tag>) },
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
    { invalidate: [['payrollPeriod']], success: (n) => `${tx.common.saved} (${n})` },
  );
  return (
    <>
      <Alert type="info" showIcon message={tx.pay.itemsHint} style={{ marginBottom: 12 }} />
      <Form form={form} initialValues={{ items: [] }} onFinish={(v) => save.mutate(v.items)}>
        <Form.List name="items">
          {(fields, { add, remove }) => (
            <>
              {fields.map((field) => (
                <Space key={field.key} align="start" wrap>
                  <Form.Item name={[field.name, 'employeeId']} rules={required}>
                    <EmployeeSelect allowClear={false} placeholder={tx.cer.employee} style={{ width: 260 }} />
                  </Form.Item>
                  <Form.Item name={[field.name, 'code']} rules={required}><Input placeholder={tx.pay.itemCode} style={{ width: 140 }} /></Form.Item>
                  <Form.Item name={[field.name, 'amount']} rules={required}><InputNumber placeholder={tx.pay.amount} style={{ width: 160 }} /></Form.Item>
                  <Form.Item name={[field.name, 'note']}><Input placeholder={tx.shared.note} style={{ width: 220 }} /></Form.Item>
                  <Button danger onClick={() => remove(field.name)}>−</Button>
                </Space>
              ))}
              <Space>
                <Button onClick={() => add({ amount: 0 })}>{tx.pay.addItem}</Button>
                <Button type="primary" htmlType="submit" loading={save.isPending} disabled={fields.length === 0}>{tx.common.save}</Button>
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
      {canCreate && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>{tx.pay.newBatch}</Button>}
      {!q.isFetching && (q.data ?? []).length === 0 ? (
        <Empty />
      ) : (
        <ClientTable<Batch>
          rowKey="id"
          size="small"
          loading={q.isFetching}
          dataSource={q.data ?? []}
          expandable={canManage ? { expandedRowRender: (b) => <BatchLinesTable batchId={b.id} /> } : undefined}
          columns={[
            { title: tx.pay.batchNumber, dataIndex: 'number' },
            { title: tx.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
            { title: tx.pay.reconciledAt, dataIndex: 'reconciledAt', width: 160, render: formatDateTime },
            {
              title: tx.common.actions,
              width: 420,
              render: (_, b) => (
                <Space wrap>
                  <Button size="small" icon={<DownloadOutlined />} onClick={() => void download(b)}>{tx.pay.paymentList}</Button>
                  {/* Bước 7 (2026-12-06): tệp chi lương theo mẫu ngân hàng, lệnh chi qua API ngân hàng, đối soát. */}
                  <BatchBankActions batch={b} invalidate={[key, ['payrollPeriod']]} />
                  {canManage && b.status === 'Requested' && (
                    <>
                      <Button size="small" type="primary" onClick={() => setReconciling(b)}>{tx.pay.reconcile}</Button>
                      <ConfirmButton title={`${tx.shared.cancel} ${b.number}?`} danger onConfirm={() => cancel.mutate(b)}>{tx.shared.cancel}</ConfirmButton>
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
        title={tx.pay.newBatch}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Payroll_Period/{id}/Payment_Batches', { params: { path: { id: period.id } }, body: v }))}
        invalidate={[key, ['payrollPeriod']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="number" label={tx.pay.batchNumber} rules={required}><Input /></Form.Item>
      </FormModal>
      <FormModal<{ unpaidEmployeeIds: string[]; note: string | null }>
        open={reconciling !== null}
        title={`${tx.pay.reconcile} ${reconciling?.number ?? ''}`}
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
        <Form.Item name="unpaidEmployeeIds" label={tx.pay.unpaid} extra={tx.pay.unpaidHint}>
          <Select mode="multiple" showSearch filterOption={filterOption}
            options={lines.map((l) => ({ value: l.employeeId, label: `${l.employeeCode ?? shortId(l.employeeId)} · ${l.employeeName ?? ''}` }))} />
        </Form.Item>
        <Form.Item name="note" label={tx.shared.note}><Input.TextArea rows={2} /></Form.Item>
      </FormModal>
    </>
  );
}

/** Rà soát A1: dòng chi của lô – số tiền chi ở lô này và kết quả từng người (quyền PAY.PaymentBatch.Manage). */
function BatchLinesTable({ batchId }: { batchId: string }) {
  const q = useQuery({
    queryKey: ['payrollPeriod', 'batchLines', batchId],
    queryFn: () => unwrap(api.GET('/api/v1/Payment_Batch/{id}/Lines', { params: { path: { id: batchId } } })),
  });
  if (q.error) return <Alert type="error" showIcon message={errorMessage(q.error)} />;
  const rows = q.data ?? [];
  const total = rows.filter((l) => l.status !== 'Cancelled').reduce((t, l) => t + l.amount, 0);
  return (
    <ClientTable<Schemas['PaymentBatchLineViewDto']>
      rowKey="id"
      size="small"
      loading={q.isFetching}
      dataSource={rows}
      pageSize={50}
      title={() => <strong>{tx.pay.batchLines} · {money(total)}</strong>}
      columns={[
        { title: tx.common.code, width: 120, render: (_, l) => l.employeeCode ?? shortId(l.employeeId) },
        { title: tx.cer.employee, dataIndex: 'employeeName' },
        { title: tx.pay.amount, dataIndex: 'amount', align: 'right', width: 160, render: money },
        { title: tx.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} labels={tx.pay.batchLineStatuses} /> },
      ]}
    />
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
    { invalidate: [key, ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );
  const lineLabel = (id: string) => {
    const l = lines.find((x) => x.id === id);
    return l ? `${l.employeeCode ?? ''} · ${l.employeeName ?? ''}` : shortId(id);
  };
  const released = period.status !== 'Draft';

  return (
    <>
      <Alert type="info" showIcon message={tx.pay.adjustmentHint} style={{ marginBottom: 12 }} />
      {released && can(P.payrollAdjustment.create) && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>{tx.pay.newAdjustment}</Button>}
      <ClientTable<Adjustment>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: tx.cer.employee, dataIndex: 'payrollLineId', render: lineLabel },
          { title: tx.pay.amount, dataIndex: 'amount', align: 'right', render: (n: number) => <span style={{ color: n < 0 ? 'var(--ems-danger)' : undefined }}>{money(n)}</span> },
          { title: tx.shared.reason, dataIndex: 'reason' },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string, a) => <><StatusTag status={s} pending={a.pendingApproval} />{a.pendingApproval && <WorkflowProgressButton resourceType="Payroll_Adjustment" resourceId={a.id} />}</> },
          {
            title: '',
            width: 110,
            render: (_, a) => a.status === 'Draft' && !a.pendingApproval && can(P.payrollAdjustment.submit) && (
              <SubmitButton resourceType="Payroll_Adjustment" onConfirm={() => submit.mutate(a)} />
            ),
          },
        ]}
      />
      <FormModal<Schemas['CreatePayrollAdjustmentRequest']>
        open={creating}
        title={tx.pay.newAdjustment}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Payroll_Adjustment', { body: v }))}
        invalidate={[key]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="payrollLineId" label={tx.cer.employee} rules={required}>
          <Select showSearch filterOption={filterOption} options={lines.map((l) => ({ value: l.id, label: lineLabel(l.id) }))} />
        </Form.Item>
        <Form.Item name="amount" label={tx.pay.amount} rules={required} extra={tx.labels.soDuongTruyLinhSoAm}><InputNumber style={{ width: 220 }} /></Form.Item>
        <Form.Item name="reason" label={tx.shared.reason} rules={[{ required: true, whitespace: true, message: tx.common.required }]}><Input.TextArea rows={2} /></Form.Item>
      </FormModal>
    </>
  );
}

/** FR-PAY-006: phiếu lương của tôi (kỳ đã duyệt; máy chủ ghi Audit_Log mỗi lần xem). */
export function PayslipsPage() {
  const q = useQuery({ queryKey: ['payslip', 'mine'], queryFn: () => unwrap(api.GET('/api/v1/Payslip/Mine')) });
  return (
    <Card title={tx.pay.payslips}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {!q.isFetching && (q.data ?? []).length === 0 && <Empty />}
      <Space direction="vertical" size="large" style={{ width: '100%' }}>
        {(q.data ?? []).map((s) => (
          <Card key={`${s.periodCode}-${s.line.id}`} type="inner" title={<Space>{s.periodCode}<StatusTag status={s.periodStatus} /></Space>}>
            <Space size="large" wrap style={{ marginBottom: 12 }}>
              <Statistic title={tx.pay.gross} value={money(s.line.grossAmount)} />
              <Statistic title={tx.pay.deductions} value={money(s.line.deductionAmount)} />
              <Statistic title={tx.pay.net} value={money(s.line.netAmount)} valueStyle={{ color: 'var(--ems-success)' }} />
              <Statistic title={tx.pay.paidDays} value={s.line.paidDays} />
            </Space>
            <ComponentsTable rows={s.line.components} />
          </Card>
        ))}
      </Space>
    </Card>
  );
}
