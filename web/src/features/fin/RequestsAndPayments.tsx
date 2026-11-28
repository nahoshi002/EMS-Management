import { DownloadOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, Button, Card, Col, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Row, Select, Space, Table, Tabs } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, rawFetch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, formatDateTime, fromDateOnly, toDateOnly, toIsoOffset } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, usePartnerOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ListToolbar, ReportFileButtons, useOpenParam } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { BudgetLineSelect } from './BudgetLineSelect';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { ChartCard, GroupedColumns } from '@/shared/charts';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';

type FinanceRequest = Schemas['FinanceRequestDto'];
type FinanceRequestDetail = Schemas['FinanceRequestDetailDto'];
type Payment = Schemas['PaymentDto'];
type RequestType = 'Payment_Request' | 'Receipt_Request' | 'Advance' | 'Advance_Settlement';
type RequestStatus = 'Draft' | 'Approved' | 'Rejected' | 'Partially_Paid' | 'Paid' | 'Cancelled';

const required = [{ required: true, message: vi.common.required }];
const typeOptions = Object.entries(vi.fin.requestTypes).map(([value, label]) => ({ value, label }));

interface RequestValues {
  type: RequestType;
  employeeId: string | null;
  partnerId: string | null;
  amount: number;
  currencyCode: string;
  dueDate: Dayjs | null;
  budgetLineId: string | null;
  duplicateOverrideReason: string | null;
}

/** API-FIN-07, FR-FIN-002..004: đề nghị chi/thu/tạm ứng/quyết toán, giữ ngân sách, số dư tạm ứng. */
export function FinanceRequestsPage() {
  const { can } = useAuth();
  const list = useListState();
  const partners = usePartnerOptions();
  const [type, setType] = useState<RequestType>();
  const [status, setStatus] = useState<RequestStatus>();
  const url = useUrlFilters();
  const [unpaid, setUnpaid] = useState(() => url.flag('Unpaid'));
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
    queryKey: ['financeRequest', 'list', list.query, type, status, unpaid],
    queryFn: () => unwrap(api.GET('/api/v1/Finance_Request', { params: { query: { ...list.query, ...(type ? { Type: type } : {}), ...(status ? { Status: status } : {}), ...(unpaid ? { Unpaid: true } : {}) } } })),
  });

  return (
    <Card title={vi.fin.requests}>
      <Tabs
        items={[
          {
            key: 'list',
            label: vi.fin.requests,
            children: (
              <>
                <ViewFilterTag view={unpaid ? 'Unpaid' : undefined} onClear={() => { setUnpaid(false); url.clear('Unpaid'); list.resetPage(); }} />
<ListToolbar list={list} fields={q.data?.fields}
                  onSearch={list.setSearch}
                  onReload={() => void q.refetch()}
                  exportType="Finance_Request" exportParams={{ ...list.query, Type: type, Status: status, Unpaid: unpaid || undefined }}
                  onCreate={can(P.financeRequest.create) ? () => setCreating(true) : undefined}
                  filters={
                    <>
                      <Select allowClear placeholder={vi.fin.requestType} style={{ width: 190 }} options={typeOptions} value={type} onChange={(v) => { setType(v as RequestType); list.resetPage(); }} />
                      <Select allowClear placeholder={vi.common.status} style={{ width: 170 }} options={statusOptions(['Draft', 'Approved', 'Rejected', 'Partially_Paid', 'Paid', 'Cancelled'])}
                        value={status} onChange={(v) => { setStatus(v); list.resetPage(); }} />
                    </>
                  }
                />
                <Table<FinanceRequest>
                  rowKey="id"
                  loading={q.isFetching}
                  dataSource={q.data?.items ?? []}
                  pagination={list.pagination(q.data)}
                  columns={list.columns([
                    { title: vi.fin.requestType, dataIndex: 'type', width: 170, render: (t: string) => vi.fin.requestTypes[t] ?? t },
                    { title: `${vi.fin.employee} / ${vi.fin.partner}`, render: (_, r) => (r.employeeId ? <EmployeeName id={r.employeeId} /> : partners.name(r.partnerId)) },
                    { title: vi.fin.amount, dataIndex: 'amount', align: 'right', render: (n: number, r) => formatAmount(n, r.currencyCode) },
                    { title: vi.fin.dueDate, dataIndex: 'dueDate', width: 120, render: formatDate },
                    { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string, r) => <StatusTag status={s} labels={r.type === 'Receipt_Request' ? vi.shared.receiptStatus : undefined} /> },
                    { title: vi.common.createdAt, dataIndex: 'createdAt', width: 150, render: formatDateTime },
                    { title: '', width: 90, render: (_, r) => <Button size="small" onClick={() => setViewing(r.id)}>{vi.common.detail}</Button> },
                  ], q.data)}
                />
              </>
            ),
          },
          { key: 'advance', label: vi.fin.advanceBalance, children: <AdvanceBalancePanel /> },
        ]}
      />
      <RequestFormModal open={creating} onClose={() => setCreating(false)} onSaved={setViewing} />
      <RequestDrawer requestId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

const requestValues = (r: FinanceRequestDetail['request']): Partial<RequestValues> => ({
  type: r.type as RequestType, employeeId: r.employeeId, partnerId: r.partnerId, amount: r.amount, currencyCode: r.currencyCode, dueDate: fromDateOnly(r.dueDate),
});

function RequestFormModal({ open, detail, onClose, onSaved }: { open: boolean; detail?: FinanceRequestDetail; onClose: () => void; onSaved?: (id: string) => void }) {
  const { can } = useAuth();
  const partners = usePartnerOptions();
  const r = detail?.request;
  return (
    <FormModal<RequestValues>
      open={open}
      width={720}
      title={r ? `${vi.common.edit} · ${vi.fin.requestTypes[r.type] ?? r.type}` : `${vi.common.create} ${vi.fin.requests.toLowerCase()}`}
      initialValues={
        r
          ? requestValues(r)
          : { type: 'Payment_Request', currencyCode: 'VND' }
      }
      versioned={r ? {
        rowVersion: r.rowVersion,
        reload: async () => {
          const x = await unwrap(api.GET('/api/v1/Finance_Request/{id}', { params: { path: { id: r.id } } }));
          return { values: requestValues(x.request), rowVersion: x.request.rowVersion };
        },
        compare: [
          { name: 'partnerId', label: vi.fin.partner, format: (v) => partners.name(v as string | null) || '—' },
          { name: 'amount', label: vi.fin.amount, format: (v) => (v === null || v === undefined ? '—' : formatAmount(v as number)) },
          { name: 'currencyCode', label: vi.fin.currency },
          { name: 'dueDate', label: vi.fin.dueDate },
        ],
      } : undefined}
      onSubmit={async (v, rv) => {
        const common = { employeeId: v.employeeId ?? null, partnerId: v.partnerId ?? null, amount: v.amount, currencyCode: v.currencyCode.trim().toUpperCase(), dueDate: toDateOnly(v.dueDate) };
        const saved = r
          ? await unwrap(api.PATCH('/api/v1/Finance_Request/{id}', { params: { path: { id: r.id } }, body: common, headers: ifMatch(rv ?? r.rowVersion) }))
          : await unwrap(api.POST('/api/v1/Finance_Request', {
              body: { ...common, type: v.type, budgetLineId: v.budgetLineId ?? null, duplicateOverrideReason: v.duplicateOverrideReason || null },
            }));
        onSaved?.(saved.request.id);
      }}
      invalidate={[['financeRequest'], ['budget']]}
      onClose={onClose}
    >
      <Form.Item name="type" label={vi.fin.requestType} rules={required}><Select options={typeOptions} disabled={!!r} /></Form.Item>
      <Row gutter={12}>
        <Col span={12}><Form.Item name="employeeId" label={vi.fin.employee}><EmployeeSelect /></Form.Item></Col>
        <Col span={12}><Form.Item name="partnerId" label={vi.fin.partner}><Select allowClear showSearch filterOption={filterOption} options={partners.options} /></Form.Item></Col>
      </Row>
      <Row gutter={12}>
        <Col span={10}><Form.Item name="amount" label={vi.fin.amount} rules={required}><InputNumber min={0} style={{ width: '100%' }} /></Form.Item></Col>
        <Col span={6}><Form.Item name="currencyCode" label={vi.fin.currency} rules={[...required, { len: 3, message: 'ISO 4217' }]}><Input maxLength={3} /></Form.Item></Col>
        <Col span={8}><Form.Item name="dueDate" label={vi.fin.dueDate}><DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item></Col>
      </Row>
      {!r && <Form.Item name="budgetLineId" label={vi.fin.budgetLine}><BudgetLineSelect /></Form.Item>}
      {!r && can(P.duplicate.override) && (
        <Form.Item name="duplicateOverrideReason" label={vi.fin.duplicateOverride} extra={vi.fin.duplicateHint}><Input /></Form.Item>
      )}
    </FormModal>
  );
}

function RequestDrawer({ requestId, onClose }: { requestId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const partners = usePartnerOptions();
  const [editing, setEditing] = useState(false);
  const [paying, setPaying] = useState(false);
  const q = useQuery({
    queryKey: ['financeRequest', 'detail', requestId],
    queryFn: () => unwrap(api.GET('/api/v1/Finance_Request/{id}', { params: { path: { id: requestId! } } })),
    enabled: requestId !== null,
  });
  const payments = useQuery({
    queryKey: ['payment', 'byRequest', requestId],
    queryFn: () => unwrap(api.GET('/api/v1/Payment', { params: { query: { Finance_Request_ID: requestId!, Page_Size: 100 } } })),
    enabled: requestId !== null && can(P.payment.read),
  });
  const d = q.data;
  const r = d?.request;

  const submit = useApiMutation((id: string) => unwrap(api.POST('/api/v1/Finance_Request/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [['financeRequest'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted });
  const cancel = useApiMutation((x: FinanceRequest) => unwrap(api.POST('/api/v1/Finance_Request/{id}/Cancel', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['financeRequest'], ['budget']] });

  return (
    <Drawer open={requestId !== null} onClose={onClose} width={960} destroyOnHidden title={r ? `${vi.fin.requestTypes[r.type] ?? r.type} · ${formatAmount(r.amount, r.currencyCode)}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={vi.common.status}><StatusTag status={r.status} labels={r.type === 'Receipt_Request' ? vi.shared.receiptStatus : undefined} /><WorkflowProgressButton resourceType="Finance_Request" resourceId={r.id} /></Descriptions.Item>
            <Descriptions.Item label={vi.fin.employee}><EmployeeName id={r.employeeId} /></Descriptions.Item>
            <Descriptions.Item label={vi.fin.partner}>{partners.name(r.partnerId)}</Descriptions.Item>
            <Descriptions.Item label={vi.fin.amount}>{formatAmount(r.amount, r.currencyCode)}</Descriptions.Item>
            <Descriptions.Item label={vi.fin.paid}>{formatAmount(d.paidAmount, r.currencyCode)}</Descriptions.Item>
            <Descriptions.Item label={vi.fin.remaining}>{formatAmount(d.remainingAmount, r.currencyCode)}</Descriptions.Item>
            <Descriptions.Item label={vi.fin.dueDate}>{formatDate(r.dueDate)}</Descriptions.Item>
            <Descriptions.Item label={vi.fin.reservation} span={2}>
              {d.reservation ? <Space><StatusTag status={d.reservation.status} />{formatAmount(d.reservation.amount - d.reservation.releasedAmount, r.currencyCode)}</Space> : '—'}
            </Descriptions.Item>
          </Descriptions>
          {r.status === 'Approved' && <Alert type="info" showIcon message={vi.fin.approvedNotPaid} />}
          <Space wrap>
            {r.status === 'Draft' && can(P.financeRequest.create) && <Button size="small" onClick={() => setEditing(true)}>{vi.common.edit}</Button>}
            {r.status === 'Draft' && can(P.financeRequest.submit) && (
              <SubmitButton resourceType="Finance_Request" onConfirm={() => submit.mutate(r.id)} />
            )}
            {['Approved', 'Partially_Paid'].includes(r.status) && can(P.payment.manage) && (
              <Button size="small" type="primary" onClick={() => setPaying(true)}>{vi.fin.recordPayment}</Button>
            )}
            {['Draft', 'Approved'].includes(r.status) && can(P.financeRequest.create) && (
              <ConfirmButton title={`${vi.shared.cancel}?`} danger onConfirm={() => cancel.mutate(r)}>{vi.shared.cancel}</ConfirmButton>
            )}
          </Space>
          {can(P.payment.read) && <PaymentsTable rows={payments.data?.items ?? []} loading={payments.isFetching} />}
          <RequestFormModal open={editing} detail={d} onClose={() => setEditing(false)} />
          <RecordPaymentModal open={paying} request={r} remaining={d.remainingAmount} onClose={() => setPaying(false)} />
        </Space>
      )}
    </Drawer>
  );
}

function RecordPaymentModal({ open, request, remaining, onClose }: { open: boolean; request: FinanceRequest; remaining: number; onClose: () => void }) {
  const { can } = useAuth();
  return (
    <FormModal<{ reference: string; amount: number; currencyCode: string; occurredAt: Dayjs; duplicateOverrideReason: string | null }>
      open={open}
      title={vi.fin.recordPayment}
      initialValues={{ amount: remaining, currencyCode: request.currencyCode, occurredAt: dayjs() }}
      onSubmit={(v) =>
        unwrap(api.POST('/api/v1/Payment', {
          body: {
            financeRequestId: request.id, reference: v.reference, amount: v.amount, currencyCode: v.currencyCode,
            occurredAt: toIsoOffset(v.occurredAt) ?? '', duplicateOverrideReason: v.duplicateOverrideReason || null,
          },
        }))
      }
      invalidate={[['payment'], ['financeRequest'], ['debt'], ['budget']]}
      onClose={onClose}
    >
      <Form.Item name="reference" label={vi.fin.reference} rules={required}><Input /></Form.Item>
      <Space>
        <Form.Item name="amount" label={vi.fin.amount} rules={required} extra={`${vi.fin.remaining}: ${formatAmount(remaining, request.currencyCode)}`}><InputNumber min={0} style={{ width: 220 }} /></Form.Item>
        <Form.Item name="currencyCode" label={vi.fin.currency} rules={required}><Input maxLength={3} style={{ width: 80 }} /></Form.Item>
      </Space>
      <Form.Item name="occurredAt" label={vi.fin.occurredAt} rules={required}><DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" /></Form.Item>
      {can(P.duplicate.override) && <Form.Item name="duplicateOverrideReason" label={vi.fin.duplicateOverride} extra={vi.fin.duplicateHint}><Input /></Form.Item>}
    </FormModal>
  );
}

function PaymentsTable({ rows, loading, onOpen }: { rows: Payment[]; loading: boolean; onOpen?: (id: string) => void }) {
  return (
    <Table<Payment>
      rowKey="id"
      size="small"
      loading={loading}
      dataSource={rows}
      pagination={false}
      columns={[
        { title: vi.fin.reference, dataIndex: 'reference' },
        { title: vi.fin.amount, dataIndex: 'amount', align: 'right', render: (n: number, p) => formatAmount(n, p.currencyCode) },
        { title: vi.fin.occurredAt, dataIndex: 'occurredAt', width: 150, render: formatDateTime },
        { title: vi.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
        ...(onOpen ? [{ title: '', width: 90, render: (_: unknown, p: Payment) => <Button size="small" onClick={() => onOpen(p.id)}>{vi.common.detail}</Button> }] : []),
      ]}
    />
  );
}

/** FR-FIN-004: số còn phải thu/phải trả của nhân viên sau tạm ứng và hoàn ứng. */
function AdvanceBalancePanel() {
  const [employeeId, setEmployeeId] = useState<string | null>(null);
  const q = useQuery({
    queryKey: ['financeRequest', 'advance', employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Finance_Request/Advance_Balance', { params: { query: { Employee_ID: employeeId! } } })),
    enabled: !!employeeId,
  });
  return (
    <>
      <div style={{ width: 280, marginBottom: 12 }}><EmployeeSelect value={employeeId} onChange={setEmployeeId} /></div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table
        rowKey={(r) => `${r.employeeId}-${r.currencyCode}`}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        columns={[
          { title: vi.fin.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
          { title: vi.fin.currency, dataIndex: 'currencyCode', width: 80 },
          { title: vi.fin.requestTypes.Advance, dataIndex: 'advancesPaid', align: 'right', render: (n: number) => formatAmount(n) },
          { title: vi.fin.requestTypes.Advance_Settlement, dataIndex: 'settlementsApproved', align: 'right', render: (n: number) => formatAmount(n) },
          { title: vi.fin.balance, dataIndex: 'balance', align: 'right', render: (n: number) => <strong>{formatAmount(n)}</strong> },
          { title: vi.fin.position, dataIndex: 'position', width: 140 },
          { title: vi.fin.daysOverdue, dataIndex: 'overdueAdvanceIds', width: 120, render: (ids: string[]) => (ids.length ? <span style={{ color: '#cf1322' }}>{ids.length}</span> : '') },
        ]}
      />
    </>
  );
}

type PaymentStatus = 'Recorded' | 'Reconciled' | 'Cancelled';

/** API-FIN-08, FR-FIN-005/007: thanh toán thực tế, đối soát sao kê, hủy có lý do, xuất kế toán. */
export function PaymentsPage() {
  const { can } = useAuth();
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const list = useListState();
  const [status, setStatus] = useState<PaymentStatus>();
  const [viewing, setViewing] = useState<string | null>(null);
  const q = useQuery({
    queryKey: ['payment', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Payment', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });

  const exportAccounting = async () => {
    try {
      const res = await rawFetch('/api/v1/Payment/Accounting_Export', { method: 'POST' });
      const blob = await res.blob();
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = 'chung-tu-ke-toan.csv';
      a.click();
      URL.revokeObjectURL(url);
      message.success(vi.fin.exported(res.headers.get('X-Exported-Count') ?? '?', res.headers.get('X-Skipped-Count') ?? '?'));
      await queryClient.invalidateQueries({ queryKey: ['payment'] });
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  return (
    <Card title={vi.fin.payments} extra={can(P.payment.export) && <Button icon={<DownloadOutlined />} onClick={() => void exportAccounting()}>{vi.fin.accountingExport}</Button>}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Payment" exportParams={{ ...list.query, Status: status }}
        filters={<Select allowClear placeholder={vi.common.status} style={{ width: 160 }} options={statusOptions(['Recorded', 'Reconciled', 'Cancelled'])} value={status}
          onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <PaymentsTable rows={q.data?.items ?? []} loading={q.isFetching} onOpen={setViewing} />
      <PaymentDrawer paymentId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function PaymentDrawer({ paymentId, onClose }: { paymentId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const partners = usePartnerOptions();
  const [cancelling, setCancelling] = useState(false);
  const q = useQuery({
    queryKey: ['payment', 'detail', paymentId],
    queryFn: () => unwrap(api.GET('/api/v1/Payment/{id}', { params: { path: { id: paymentId! } } })),
    enabled: paymentId !== null,
  });
  const d = q.data;
  const p = d?.payment;
  const reconcile = useApiMutation((x: Payment) => unwrap(api.POST('/api/v1/Payment/{id}/Reconcile', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['payment']] });
  return (
    <Drawer open={paymentId !== null} onClose={onClose} width={760} destroyOnHidden title={p ? `${p.reference} · ${formatAmount(p.amount, p.currencyCode)}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {p && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={vi.common.status}><StatusTag status={p.status} /></Descriptions.Item>
            <Descriptions.Item label={vi.fin.direction}>{d.direction}</Descriptions.Item>
            <Descriptions.Item label={vi.fin.partner}>{partners.name(p.partnerId)}</Descriptions.Item>
            <Descriptions.Item label={vi.fin.occurredAt}>{formatDateTime(p.occurredAt)}</Descriptions.Item>
          </Descriptions>
          {p.status === 'Recorded' && can(P.payment.manage) && (
            <Space>
              <ConfirmButton title={`${vi.fin.reconcile}?`} onConfirm={() => reconcile.mutate(p)}>{vi.fin.reconcile}</ConfirmButton>
              <Button size="small" danger onClick={() => setCancelling(true)}>{vi.shared.cancel}</Button>
            </Space>
          )}
          <Table
            rowKey="id"
            size="small"
            title={() => vi.fin.settlements}
            dataSource={d.settlements}
            pagination={false}
            columns={[
              { title: vi.fin.debts, dataIndex: 'debtId', render: shortId },
              { title: vi.fin.amount, dataIndex: 'amount', align: 'right', render: (n: number) => formatAmount(n, p.currencyCode) },
              { title: vi.common.createdAt, dataIndex: 'createdAt', width: 150, render: formatDateTime },
            ]}
          />
          <ReasonModal
            open={cancelling}
            title={`${vi.shared.cancel} ${p.reference}`}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Payment/{id}/Cancel', { params: { path: { id: p.id } }, body: { reason }, headers: ifMatch(p.rowVersion) }))}
            invalidate={[['payment'], ['financeRequest'], ['debt']]}
            onClose={() => setCancelling(false)}
          />
        </Space>
      )}
    </Drawer>
  );
}

type DebtType = 'Receivable' | 'Payable';
type DebtStatus = 'Open' | 'Partially_Settled' | 'Settled' | 'Cancelled';

/** API-FIN-09, FR-FIN-008: công nợ, phân bổ thanh toán, tuổi nợ, dòng tiền. */
export function DebtsPage() {
  const { can } = useAuth();
  const list = useListState();
  const partners = usePartnerOptions();
  const [type, setType] = useState<DebtType>();
  const [status, setStatus] = useState<DebtStatus>();
  const url = useUrlFilters();
  const [overdue, setOverdue] = useState(() => url.flag('Overdue'));
  const [partnerId, setPartnerId] = useState<string>();
  const q = useQuery({
    queryKey: ['debt', 'list', list.query, type, status, partnerId, overdue],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Debt', {
        params: { query: { ...list.query, ...(type ? { Type: type } : {}), ...(status ? { Status: status } : {}), ...(overdue ? { Overdue: true } : {}), ...(partnerId ? { Partner_ID: partnerId } : {}) } },
      })),
  });
  return (
    <Card title={vi.fin.debts}>
      <Tabs
        items={[
          {
            key: 'list',
            label: vi.fin.debts,
            children: (
              <>
                <ViewFilterTag view={overdue ? 'Overdue' : undefined} onClear={() => { setOverdue(false); url.clear('Overdue'); list.resetPage(); }} />
<ListToolbar
                  onSearch={list.setSearch}
                  onReload={() => void q.refetch()}
                  exportType="Debt" exportParams={{ ...list.query, Type: type, Status: status, Partner_ID: partnerId, Overdue: overdue || undefined }}
                  filters={
                    <>
                      <Select allowClear placeholder={vi.fin.debtType} style={{ width: 140 }} value={type} onChange={(v) => { setType(v as DebtType); list.resetPage(); }}
                        options={Object.entries(vi.fin.debtTypes).map(([value, label]) => ({ value, label }))} />
                      <Select allowClear placeholder={vi.common.status} style={{ width: 170 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
                        options={statusOptions(['Open', 'Partially_Settled', 'Settled', 'Cancelled'])} />
                      <Select allowClear showSearch filterOption={filterOption} placeholder={vi.fin.partner} style={{ width: 220 }} options={partners.options}
                        value={partnerId} onChange={(v) => { setPartnerId(v); list.resetPage(); }} />
                    </>
                  }
                />
                <Table<Schemas['DebtBalanceDto']>
                  rowKey={(r) => r.debt.id}
                  size="small"
                  loading={q.isFetching}
                  dataSource={q.data?.items ?? []}
                  pagination={list.pagination(q.data)}
                  expandable={{ expandedRowRender: (r) => <Settlements debtId={r.debt.id} currency={r.debt.currencyCode} /> }}
                  columns={list.columns([
                    { title: vi.fin.debtType, render: (_, r) => vi.fin.debtTypes[r.debt.type] ?? r.debt.type, width: 110 },
                    { title: vi.fin.partner, render: (_, r) => partners.name(r.debt.partnerId) },
                    { title: vi.fin.source, render: (_, r) => `${r.debt.sourceType} ${shortId(r.debt.sourceId)}` },
                    { title: vi.fin.amount, align: 'right', render: (_, r) => formatAmount(r.debt.amount, r.debt.currencyCode) },
                    { title: vi.fin.balance, align: 'right', render: (_, r) => <strong>{formatAmount(r.balance, r.debt.currencyCode)}</strong> },
                    { title: vi.fin.dueDate, width: 110, render: (_, r) => formatDate(r.debt.dueDate) },
                    { title: vi.fin.daysOverdue, dataIndex: 'daysOverdue', width: 110, render: (n: number) => (n > 0 ? <span style={{ color: '#cf1322' }}>{n}</span> : '') },
                    { title: vi.common.status, width: 150, render: (_, r) => <StatusTag status={r.debt.status} /> },
                  ], q.data)}
                />
              </>
            ),
          },
          ...(can(P.finReport.read) ? [{ key: 'aging', label: vi.fin.aging, children: <AgingPanel /> }] : []),
          ...(can(P.finReport.read) ? [{ key: 'cash', label: vi.fin.cashFlow, children: <CashFlowPanel /> }] : []),
        ]}
      />
    </Card>
  );
}

function Settlements({ debtId, currency }: { debtId: string; currency: string }) {
  const q = useQuery({ queryKey: ['debt', 'settlements', debtId], queryFn: () => unwrap(api.GET('/api/v1/Debt/{id}/Settlements', { params: { path: { id: debtId } } })) });
  return (
    <Table rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={false}
      columns={[
        { title: vi.fin.payments, dataIndex: 'paymentId', render: shortId },
        { title: vi.fin.amount, dataIndex: 'amount', align: 'right', render: (n: number) => formatAmount(n, currency) },
        { title: vi.common.createdAt, dataIndex: 'createdAt', render: formatDateTime },
      ]} />
  );
}

function AgingPanel() {
  const [asOf, setAsOf] = useState<Dayjs>(dayjs());
  const q = useQuery({
    queryKey: ['debt', 'aging', toDateOnly(asOf)],
    queryFn: () => unwrap(api.GET('/api/v1/Debt/Aging', { params: { query: { As_Of: toDateOnly(asOf) ?? '' } } })),
  });
  const m = (n: number) => formatAmount(n);
  return (
    <>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">{vi.fin.asOf}<DatePicker format="DD/MM/YYYY" value={asOf} allowClear={false} onChange={(d) => d && setAsOf(d)} /></div>
        <div className="ems-toolbar-actions"><ReportFileButtons path="/api/v1/Debt/Aging" params={{ As_Of: toDateOnly(asOf) }} name="tuoi-no" /></div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table rowKey={(r) => `${r.type}-${r.currencyCode}`} size="small" loading={q.isFetching} dataSource={q.data?.rows ?? []} pagination={false}
        columns={[
          { title: vi.fin.debtType, dataIndex: 'type', render: (t: string) => vi.fin.debtTypes[t] ?? t },
          { title: vi.fin.currency, dataIndex: 'currencyCode', width: 80 },
          { title: vi.fin.notDue, dataIndex: 'notDue', align: 'right', render: m },
          { title: '1–30', dataIndex: 'days1To30', align: 'right', render: m },
          { title: '31–60', dataIndex: 'days31To60', align: 'right', render: m },
          { title: '61–90', dataIndex: 'days61To90', align: 'right', render: m },
          { title: '> 90', dataIndex: 'over90', align: 'right', render: m },
          { title: vi.fin.total, dataIndex: 'total', align: 'right', render: (n: number) => <strong>{m(n)}</strong> },
        ]} />
    </>
  );
}

function CashFlowPanel() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('year'), dayjs().endOf('month')]);
  const q = useQuery({
    queryKey: ['finance', 'cashflow', toDateOnly(range[0]), toDateOnly(range[1])],
    queryFn: () => unwrap(api.GET('/api/v1/Finance_Report/Cash_Flow', { params: { query: { From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '' } } })),
  });
  const m = (n: number) => formatAmount(n);
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Space wrap>{vi.shared.period}<DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
        <ReportFileButtons path="/api/v1/Finance_Report/Cash_Flow" params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} name="dong-tien" /></Space>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {/* Thu và chi theo tháng – mỗi loại tiền một biểu đồ (không cộng lẫn tiền tệ); bảng bên dưới giữ số chính xác. */}
      {[...new Set((q.data?.rows ?? []).map((r) => r.currencyCode))].map((currency) => {
        const rows = (q.data?.rows ?? []).filter((r) => r.currencyCode === currency).sort((x, y) => x.month.localeCompare(y.month));
        return (
          <ChartCard key={currency} title={vi.charts.cashFlow(currency)}>
            <GroupedColumns
              categories={rows.map((r) => (/^d{4}-d{2}/.test(r.month) ? `${r.month.slice(5, 7)}/${r.month.slice(0, 4)}` : r.month))}
              series={[{ name: vi.fin.inflow, values: rows.map((r) => r.inflow) }, { name: vi.fin.outflow, values: rows.map((r) => r.outflow) }]}
              format={m}
            />
          </ChartCard>
        );
      })}
      <Table rowKey={(r) => `${r.month}-${r.currencyCode}`} size="small" loading={q.isFetching} dataSource={q.data?.rows ?? []} pagination={false}
        columns={[
          { title: vi.fin.month, dataIndex: 'month', width: 100 },
          { title: vi.fin.currency, dataIndex: 'currencyCode', width: 80 },
          { title: vi.fin.inflow, dataIndex: 'inflow', align: 'right', render: m },
          { title: vi.fin.outflow, dataIndex: 'outflow', align: 'right', render: m },
          { title: vi.fin.net, dataIndex: 'net', align: 'right', render: (n: number) => <strong style={{ color: n < 0 ? '#cf1322' : undefined }}>{m(n)}</strong> },
        ]} />
      <Table rowKey="currencyCode" size="small" title={() => vi.fin.planned} dataSource={q.data?.planned ?? []} pagination={false}
        columns={[
          { title: vi.fin.currency, dataIndex: 'currencyCode', width: 80 },
          { title: vi.fin.inflow, dataIndex: 'plannedInflow', align: 'right', render: m },
          { title: vi.fin.outflow, dataIndex: 'plannedOutflow', align: 'right', render: m },
        ]} />
    </Space>
  );
}
