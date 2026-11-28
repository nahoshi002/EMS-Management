import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Select, Space, Statistic, Table, Tabs, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, formatDateTime, toDateOnly, toIsoOffset } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useItemOptions, useSupplierOptions, useWarehouseOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, ReportFileButtons, useOpenParam } from '@/shared/PageParts';
import { DocumentSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { BudgetLineSelect } from '@/features/fin/BudgetLineSelect';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { useSubmitLabel } from '@/shared/SubmitButton';

type Order = Schemas['PurchaseOrderDto'];
type OrderDetail = Schemas['PurchaseOrderDetailDto'];
type LineStatus = Schemas['PurchaseOrderLineStatusDto'];
type Invoice = Schemas['SupplierInvoiceDto'];
type OrderStatus = 'Draft' | 'Approved' | 'Partially_Received' | 'Received' | 'Closed' | 'Cancelled' | 'Superseded';
const STATUSES: OrderStatus[] = ['Draft', 'Approved', 'Partially_Received', 'Received', 'Closed', 'Cancelled', 'Superseded'];
const required = [{ required: true, message: vi.common.required }];
const money = (n: number) => formatAmount(n);

interface OrderLine {
  description: string;
  quantity: number;
  unitPrice: number;
  budgetLineId: string;
  itemId: string | null;
}

interface OrderValues {
  number: string;
  currencyCode: string;
  contractDocumentId: string | null;
  lines: OrderLine[];
}

/** API-PUR-01..06: đơn mua theo nhu cầu đã duyệt và báo giá đã chọn; nhận hàng, nghiệm thu, hóa đơn, đối chiếu 3 chiều. */
export function PurchaseOrdersPage() {
  const list = useListState();
  const suppliers = useSupplierOptions();
  const [status, setStatus] = useState<OrderStatus>();
  const url = useUrlFilters();
  const [awaitingReceipt, setAwaitingReceipt] = useState(() => url.flag('Awaiting_Receipt'));
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();

  useEffect(() => {
    if (!openId) return;
    setViewing(openId);
    clearOpen();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const q = useQuery({
    queryKey: ['purchaseOrder', 'list', list.query, status, awaitingReceipt],
    queryFn: () => unwrap(api.GET('/api/v1/Purchase_Order', { params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(awaitingReceipt ? { Awaiting_Receipt: true } : {}) } } })),
  });

  return (
    <Card title={vi.pur.orders}>
      <Alert type="info" showIcon style={{ marginBottom: 12 }} message={vi.labels.lapDonMuaTuBaoGia} />
      <ViewFilterTag view={awaitingReceipt ? 'Awaiting_Receipt' : undefined} onClear={() => { setAwaitingReceipt(false); url.clear('Awaiting_Receipt'); list.resetPage(); }} />
<ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Purchase_Order" exportParams={{ ...list.query, Status: status, Awaiting_Receipt: awaitingReceipt || undefined }}
        filters={<Select allowClear placeholder={vi.common.status} style={{ width: 180 }} options={statusOptions(STATUSES)} value={status}
          onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <Table<Order>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.pur.number, dataIndex: 'number', width: 140 },
          { title: vi.time.version, dataIndex: 'versionNumber', width: 90 },
          { title: vi.pur.supplier, dataIndex: 'supplierId', render: (id: string) => suppliers.name(id) },
          { title: vi.fin.currency, dataIndex: 'currencyCode', width: 80 },
          { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          { title: vi.common.updatedAt, width: 150, render: (_, o) => formatDateTime(o.updatedAt ?? o.createdAt) },
          { title: '', width: 90, render: (_, o) => <Button size="small" onClick={() => setViewing(o.id)}>{vi.common.detail}</Button> },
        ], q.data)}
      />
      <OrderDrawer orderId={viewing} onClose={() => setViewing(null)} onOpen={setViewing} />
    </Card>
  );
}

/** Tạo đơn từ nhu cầu + báo giá đã chọn, hoặc sửa đơn nháp. */
export function OrderFormModal({
  open,
  fromRequest,
  detail,
  onClose,
}: {
  open: boolean;
  fromRequest?: { request: Schemas['PurchaseRequestDetailDto']; quotation: Schemas['SupplierQuotationDto'] };
  detail?: OrderDetail;
  onClose: () => void;
}) {
  const items = useItemOptions();
  const suppliers = useSupplierOptions();
  const o = detail?.order;
  const initial: Partial<OrderValues> = o && detail
    ? orderValues(detail)
    : {
        currencyCode: fromRequest?.quotation.currencyCode ?? 'VND',
        lines: (fromRequest?.request.lines ?? []).map((l) => ({
          description: l.description, quantity: l.quantity, unitPrice: l.quantity ? Math.round(l.estimatedAmount / l.quantity) : 0, budgetLineId: l.budgetLineId ?? '', itemId: l.itemId,
        })),
      };
  return (
    <FormModal<OrderValues>
      open={open}
      width={1040}
      title={o ? `${vi.common.edit} ${o.number} v${o.versionNumber}` : `${vi.common.create} ${vi.pur.orders.toLowerCase()} · ${fromRequest ? suppliers.name(fromRequest.quotation.supplierId) : ''}`}
      initialValues={initial}
      versioned={o ? {
        rowVersion: o.rowVersion,
        reload: async () => {
          const x = await unwrap(api.GET('/api/v1/Purchase_Order/{id}', { params: { path: { id: o.id } } }));
          return { values: orderValues(x), rowVersion: x.order.rowVersion };
        },
        compare: [
          { name: 'contractDocumentId', label: vi.pur.contract, format: (v) => (v ? String(v).slice(0, 8) : '—') },
          { name: 'lines', label: vi.pur.lines },
        ],
      } : undefined}
      onSubmit={(v, rv) => {
        const lines = v.lines.map((l) => ({ description: l.description, quantity: l.quantity, unitPrice: l.unitPrice, budgetLineId: l.budgetLineId, itemId: l.itemId ?? null }));
        return o
          ? unwrap(api.PATCH('/api/v1/Purchase_Order/{id}', { params: { path: { id: o.id } }, body: { contractDocumentId: v.contractDocumentId ?? null, lines }, headers: ifMatch(rv ?? o.rowVersion) }))
          : unwrap(api.POST('/api/v1/Purchase_Order', {
              body: {
                number: v.number, supplierId: fromRequest!.quotation.supplierId, purchaseRequestId: fromRequest!.request.request.id,
                currencyCode: v.currencyCode, contractDocumentId: v.contractDocumentId ?? null, lines,
              },
            }));
      }}
      invalidate={[['purchaseOrder'], ['purchaseRequest']]}
      onClose={onClose}
    >
      <Space wrap>
        <Form.Item name="number" label={vi.pur.number} rules={required}><Input disabled={!!o} /></Form.Item>
        <Form.Item name="currencyCode" label={vi.fin.currency} rules={required}><Input maxLength={3} style={{ width: 80 }} disabled={!!o} /></Form.Item>
        <Form.Item name="contractDocumentId" label={vi.pur.contract} style={{ width: 420 }}><DocumentSelect /></Form.Item>
      </Space>
      <Typography.Text strong>{vi.pur.lines}</Typography.Text>
      <Form.List name="lines">
        {(fields, { add, remove }) => (
          <>
            {fields.map((field) => (
              <Space key={field.key} align="start" wrap>
                <Form.Item name={[field.name, 'description']} rules={required}><Input placeholder={vi.pur.description} style={{ width: 200 }} /></Form.Item>
                <Form.Item name={[field.name, 'itemId']}><Select allowClear showSearch filterOption={filterOption} placeholder={vi.pur.item} options={items.options} style={{ width: 180 }} /></Form.Item>
                <Form.Item name={[field.name, 'quantity']} rules={required}><InputNumber placeholder={vi.pur.quantity} min={0} style={{ width: 90 }} /></Form.Item>
                <Form.Item name={[field.name, 'unitPrice']} rules={required}><InputNumber placeholder={vi.pur.unitPrice} min={0} style={{ width: 130 }} /></Form.Item>
                <Form.Item name={[field.name, 'budgetLineId']} rules={required} style={{ width: 330 }}><BudgetLineSelect /></Form.Item>
                <Button danger onClick={() => remove(field.name)} disabled={fields.length === 1}>−</Button>
              </Space>
            ))}
            <Button onClick={() => add({ description: '', quantity: 1, unitPrice: 0, budgetLineId: '', itemId: null })}>{vi.fin.addLine}</Button>
          </>
        )}
      </Form.List>
    </FormModal>
  );
}

function OrderDrawer({ orderId, onClose, onOpen }: { orderId: string | null; onClose: () => void; onOpen: (id: string) => void }) {
  const { can } = useAuth();
  const { message } = App.useApp();
  const suppliers = useSupplierOptions();
  const [editing, setEditing] = useState(false);
  const key = ['purchaseOrder', 'detail', orderId];
  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Purchase_Order/{id}', { params: { path: { id: orderId! } } })),
    enabled: orderId !== null,
  });
  const d = q.data;
  const o = d?.order;

  const act = useApiMutation(
    async ({ x, action }: { x: Order; action: 'Submit' | 'Revise' | 'Cancel' | 'Close' }): Promise<unknown> => {
      const path = { params: { path: { id: x.id } } };
      if (action === 'Submit') return unwrap(api.POST('/api/v1/Purchase_Order/{id}/Submit', path));
      if (action === 'Revise') {
        const revised = await unwrap(api.POST('/api/v1/Purchase_Order/{id}/Revise', path));
        onOpen(revised.order.id);
        return revised;
      }
      if (action === 'Cancel') return unwrap(api.POST('/api/v1/Purchase_Order/{id}/Cancel', { ...path, headers: ifMatch(x.rowVersion) }));
      return unwrap(api.POST('/api/v1/Purchase_Order/{id}/Close', { ...path, headers: ifMatch(x.rowVersion) }));
    },
    { invalidate: [['purchaseOrder'], ['workflowTask'], ['budget']] },
  );

  const report = async () => {
    try {
      await downloadFile(`/api/v1/Purchase_Order/Report?Purchase_Order_ID=${orderId}&Format=csv`, `don-mua-${o?.number ?? ''}.csv`);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  const received = o && ['Approved', 'Partially_Received'].includes(o.status);

  return (
    <Drawer open={orderId !== null} onClose={onClose} width={1140} destroyOnHidden title={o ? `${vi.pur.orders} ${o.number} v${o.versionNumber}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {o && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space size="large" wrap>
            <StatusTag status={o.status} />
            <WorkflowProgressButton resourceType="Purchase_Order" resourceId={o.id} />
            <span>{suppliers.name(o.supplierId)}</span>
            <Statistic title={vi.pur.totalAmount} value={formatAmount(d.totalAmount, o.currencyCode)} />
            <Statistic title={vi.pur.receivedAmount} value={formatAmount(d.receivedAmount, o.currencyCode)} />
            <Statistic title={vi.pur.invoicedAmount} value={formatAmount(d.invoicedAmount, o.currencyCode)} />
          </Space>
          <Space wrap>
            {o.status === 'Draft' && can(P.purchaseOrder.manage) && <Button size="small" onClick={() => setEditing(true)}>{vi.common.edit}</Button>}
            {o.status === 'Draft' && can(P.purchaseOrder.submit) && (
              <SubmitButton resourceType="Purchase_Order" hint={vi.pur.budgetHint} onConfirm={() => act.mutate({ x: o, action: 'Submit' })} />
            )}
            {o.status === 'Approved' && can(P.purchaseOrder.manage) && (
              <ConfirmButton title={`${vi.pur.revise}?`} onConfirm={() => act.mutate({ x: o, action: 'Revise' })}>{vi.pur.revise}</ConfirmButton>
            )}
            {['Draft', 'Approved'].includes(o.status) && can(P.purchaseOrder.manage) && (
              <ConfirmButton title={`${vi.shared.cancel}?`} danger onConfirm={() => act.mutate({ x: o, action: 'Cancel' })}>{vi.shared.cancel}</ConfirmButton>
            )}
            {['Approved', 'Partially_Received', 'Received'].includes(o.status) && can(P.purchaseOrder.manage) && (
              <ConfirmButton title={`${vi.pur.close}?`} onConfirm={() => act.mutate({ x: o, action: 'Close' })}>{vi.pur.close}</ConfirmButton>
            )}
            {can(P.purchaseOrder.report) && <Button size="small" icon={<DownloadOutlined />} onClick={() => void report()}>{vi.shared.downloadCsv}</Button>}
            {can(P.purchaseOrder.report) && <ReportFileButtons path="/api/v1/Purchase_Order/Report" params={{ Purchase_Order_ID: orderId }} name={`don-mua-${o?.number ?? ''}`} />}
          </Space>
          <Tabs
            destroyOnHidden
            items={[
              { key: 'lines', label: vi.pur.lines, children: <LinesTable rows={d.lines} currency={o.currencyCode} /> },
              { key: 'receipts', label: vi.pur.receipts, children: <ReceiptsTab order={o} lines={d.lines} canPost={!!received} /> },
              { key: 'acceptances', label: vi.pur.acceptances, children: <AcceptancesTab order={o} lines={d.lines} canPost={!!received} /> },
              { key: 'invoices', label: vi.pur.invoices, children: <InvoicesTab order={o} /> },
            ]}
          />
          <OrderFormModal open={editing} detail={d} onClose={() => setEditing(false)} />
        </Space>
      )}
    </Drawer>
  );
}

function LinesTable({ rows, currency }: { rows: LineStatus[]; currency: string }) {
  const items = useItemOptions();
  return (
    <Table<LineStatus>
      rowKey={(l) => l.line.id}
      size="small"
      dataSource={rows}
      pagination={false}
      columns={[
        { title: vi.pur.description, render: (_, l) => l.line.description },
        { title: vi.inv.item, render: (_, l) => items.name(l.line.itemId) },
        { title: vi.pur.quantity, align: 'right', width: 90, render: (_, l) => l.line.quantity },
        { title: vi.pur.unitPrice, align: 'right', width: 130, render: (_, l) => money(l.line.unitPrice) },
        { title: vi.pur.value, align: 'right', width: 150, render: (_, l) => formatAmount(l.value, currency) },
        { title: vi.pur.accepted, align: 'right', width: 90, dataIndex: 'acceptedQuantity' },
        { title: vi.pur.rejected, align: 'right', width: 90, dataIndex: 'rejectedQuantity' },
        { title: vi.pur.acceptedAmount, align: 'right', width: 140, render: (_, l) => money(l.acceptedServiceAmount) },
        { title: vi.pur.complete, width: 70, render: (_, l) => (l.complete ? '✓' : '') },
      ]}
    />
  );
}

interface ReceiptLine {
  purchaseOrderLineId: string;
  label: string;
  acceptedQuantity: number;
  rejectedQuantity: number;
  lotNumber?: string;
  expiryDate?: Dayjs | null;
}

/** API-PUR-08: nhận hàng theo dòng (409 vượt số còn lại); dòng có vật tư tự nhập kho INV. */
function ReceiptsTab({ order, lines, canPost }: { order: Order; lines: LineStatus[]; canPost: boolean }) {
  const { can } = useAuth();
  const warehouses = useWarehouseOptions();
  const [posting, setPosting] = useState(false);
  const key = ['purchaseOrder', 'receipts', order.id];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Purchase_Order/{id}/Goods_Receipts', { params: { path: { id: order.id } } })) });
  const cancel = useApiMutation(
    (r: Schemas['GoodsReceiptDto']) => unwrap(api.POST('/api/v1/Goods_Receipt/{id}/Cancel', { params: { path: { id: r.id } }, headers: ifMatch(r.rowVersion) })),
    { invalidate: [key, ['purchaseOrder', 'detail', order.id]] },
  );
  const open = lines.filter((l) => !l.complete);
  const lineLabel = (id: string) => lines.find((l) => l.line.id === id)?.line.description ?? shortId(id);
  return (
    <>
      {canPost && can(P.goodsReceipt.manage) && open.length > 0 && (
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setPosting(true)}>{vi.pur.newReceipt}</Button>
      )}
      <Table
        rowKey={(r) => r.receipt.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={false}
        expandable={{
          expandedRowRender: (r) => (
            <Table rowKey="id" size="small" dataSource={r.lines} pagination={false}
              columns={[
                { title: vi.pur.description, dataIndex: 'purchaseOrderLineId', render: lineLabel },
                { title: vi.pur.accepted, dataIndex: 'acceptedQuantity', align: 'right' },
                { title: vi.pur.rejected, dataIndex: 'rejectedQuantity', align: 'right' },
              ]} />
          ),
        }}
        columns={[
          { title: vi.pur.receivedAt, render: (_, r) => formatDateTime(r.receipt.receivedAt) },
          { title: vi.inv.movements, render: (_, r) => shortId(r.receipt.stockMovementId) },
          { title: vi.common.status, width: 130, render: (_, r) => <StatusTag status={r.receipt.status} /> },
          {
            title: '',
            width: 90,
            render: (_, r) => r.receipt.status === 'Posted' && can(P.goodsReceipt.manage) && (
              <ConfirmButton title={`${vi.shared.cancel}?`} danger onConfirm={() => cancel.mutate(r.receipt)}>{vi.shared.cancel}</ConfirmButton>
            ),
          },
        ]}
      />
      <FormModal<{ receivedAt: Dayjs; warehouseId: string | null; lines: ReceiptLine[] }>
        open={posting}
        width={980}
        title={vi.pur.newReceipt}
        initialValues={{
          receivedAt: dayjs(),
          lines: open.map((l) => ({
            purchaseOrderLineId: l.line.id,
            label: `${l.line.description} (${l.line.quantity - l.acceptedQuantity} còn lại)`,
            acceptedQuantity: Math.max(0, l.line.quantity - l.acceptedQuantity),
            rejectedQuantity: 0,
          })),
        }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Goods_Receipt', {
            body: {
              purchaseOrderId: order.id,
              receivedAt: toIsoOffset(v.receivedAt) ?? '',
              warehouseId: v.warehouseId ?? null,
              lines: v.lines
                .filter((l) => (l.acceptedQuantity ?? 0) > 0 || (l.rejectedQuantity ?? 0) > 0)
                .map((l) => ({
                  purchaseOrderLineId: l.purchaseOrderLineId, acceptedQuantity: l.acceptedQuantity ?? 0, rejectedQuantity: l.rejectedQuantity ?? 0,
                  lotNumber: l.lotNumber || null, expiryDate: toDateOnly(l.expiryDate),
                })),
            },
          }))
        }
        invalidate={[key, ['purchaseOrder'], ['stock']]}
        onClose={() => setPosting(false)}
      >
        <Space wrap>
          <Form.Item name="receivedAt" label={vi.pur.receivedAt} rules={required}><DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" /></Form.Item>
          <Form.Item name="warehouseId" label={vi.pur.warehouse}><Select allowClear showSearch filterOption={filterOption} options={warehouses.options} style={{ width: 260 }} /></Form.Item>
        </Space>
        <Form.List name="lines">
          {(fields) =>
            fields.map((field) => (
              <Space key={field.key} align="start" wrap>
                <Form.Item name={[field.name, 'purchaseOrderLineId']} hidden><Input /></Form.Item>
                <Form.Item name={[field.name, 'label']}><Input disabled style={{ width: 260 }} /></Form.Item>
                <Form.Item name={[field.name, 'acceptedQuantity']}><InputNumber placeholder={vi.pur.accepted} min={0} style={{ width: 100 }} /></Form.Item>
                <Form.Item name={[field.name, 'rejectedQuantity']}><InputNumber placeholder={vi.pur.rejected} min={0} style={{ width: 100 }} /></Form.Item>
                <Form.Item name={[field.name, 'lotNumber']}><Input placeholder={vi.pur.lotNumber} style={{ width: 130 }} /></Form.Item>
                <Form.Item name={[field.name, 'expiryDate']}><DatePicker placeholder={vi.pur.expiryDate} format="DD/MM/YYYY" /></Form.Item>
              </Space>
            ))
          }
        </Form.List>
      </FormModal>
    </>
  );
}

/** FR-PUR-005: nghiệm thu dịch vụ theo kết quả, kèm tài liệu. */
function AcceptancesTab({ order, lines, canPost }: { order: Order; lines: LineStatus[]; canPost: boolean }) {
  const { can } = useAuth();
  const [creating, setCreating] = useState(false);
  const key = ['purchaseOrder', 'acceptances', order.id];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Purchase_Order/{id}/Service_Acceptances', { params: { path: { id: order.id } } })) });
  const cancel = useApiMutation(
    (a: Schemas['ServiceAcceptanceDto']) => unwrap(api.POST('/api/v1/Service_Acceptance/{id}/Cancel', { params: { path: { id: a.id } }, headers: ifMatch(a.rowVersion) })),
    { invalidate: [key, ['purchaseOrder', 'detail', order.id]] },
  );
  const lineLabel = (id: string) => lines.find((l) => l.line.id === id)?.line.description ?? shortId(id);
  return (
    <>
      {canPost && can(P.goodsReceipt.manage) && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>{vi.pur.newAcceptance}</Button>}
      <Table
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={false}
        columns={[
          { title: vi.pur.description, dataIndex: 'purchaseOrderLineId', render: lineLabel },
          { title: vi.pur.acceptedAmount, dataIndex: 'acceptedAmount', align: 'right', render: (n: number) => formatAmount(n, order.currencyCode) },
          { title: vi.shared.document, dataIndex: 'documentId', render: shortId },
          { title: vi.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          {
            title: '',
            width: 90,
            render: (_, a) => a.status === 'Accepted' && can(P.goodsReceipt.manage) && (
              <ConfirmButton title={`${vi.shared.cancel}?`} danger onConfirm={() => cancel.mutate(a)}>{vi.shared.cancel}</ConfirmButton>
            ),
          },
        ]}
      />
      <FormModal<Schemas['AcceptServiceRequest']>
        open={creating}
        title={vi.pur.newAcceptance}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Service_Acceptance', { body: v }))}
        invalidate={[key, ['purchaseOrder', 'detail', order.id]]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="purchaseOrderLineId" label={vi.pur.description} rules={required}>
          <Select options={lines.filter((l) => !l.complete).map((l) => ({ value: l.line.id, label: `${l.line.description} · ${formatAmount(l.value - l.acceptedServiceAmount)}` }))} />
        </Form.Item>
        <Form.Item name="acceptedAmount" label={vi.pur.acceptedAmount} rules={required}><InputNumber min={0} style={{ width: 220 }} /></Form.Item>
        <Form.Item name="documentId" label={vi.shared.document} rules={required}><DocumentSelect /></Form.Item>
      </FormModal>
    </>
  );
}

/** FR-PUR-006: hóa đơn NCC, đối chiếu 3 chiều (đạt → đề nghị chi FIN; ngoài dung sai → giữ, trình ngoại lệ). */
function InvoicesTab({ order }: { order: Order }) {
  const { can } = useAuth();
  const submitLabel = useSubmitLabel('Supplier_Invoice'); // ADR-0010: tắt duyệt → "Xác nhận"
  const [creating, setCreating] = useState(false);
  const [excepting, setExcepting] = useState<Invoice | null>(null);
  const key = ['purchaseOrder', 'invoices', order.id];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Purchase_Order/{id}/Supplier_Invoices', { params: { path: { id: order.id } } })) });
  const act = useApiMutation(
    async ({ x, action }: { x: Invoice; action: 'Match' | 'Cancel' }): Promise<unknown> =>
      action === 'Match'
        ? unwrap(api.POST('/api/v1/Supplier_Invoice/{id}/Match', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) }))
        : unwrap(api.POST('/api/v1/Supplier_Invoice/{id}/Cancel', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [key, ['purchaseOrder', 'detail', order.id], ['financeRequest']] },
  );
  return (
    <>
      <Alert type="info" showIcon message={vi.pur.matchHint} style={{ marginBottom: 12 }} />
      {can(P.supplierInvoice.manage) && !['Draft', 'Cancelled', 'Superseded'].includes(order.status) && (
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>{vi.pur.newInvoice}</Button>
      )}
      <Table<Invoice>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={false}
        expandable={{ expandedRowRender: (i) => <InvoiceDetail id={i.id} currency={i.currencyCode} /> }}
        columns={[
          { title: vi.pur.number, dataIndex: 'number' },
          { title: vi.pur.issuedDate, dataIndex: 'issuedDate', width: 120, render: formatDate },
          { title: vi.fin.amount, dataIndex: 'amount', align: 'right', render: (n: number, i) => formatAmount(n, i.currencyCode) },
          { title: vi.common.status, dataIndex: 'status', width: 160, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions,
            width: 280,
            render: (_, i) => can(P.supplierInvoice.manage) && (
              <Space wrap>
                {i.status === 'Received' && <ConfirmButton title={`${vi.pur.match}?`} onConfirm={() => act.mutate({ x: i, action: 'Match' })}>{vi.pur.match}</ConfirmButton>}
                {i.status === 'On_Hold' && can(P.supplierInvoice.submit) && <Button size="small" onClick={() => setExcepting(i)}>{vi.pur.exception}</Button>}
                {['Received', 'On_Hold', 'Matched'].includes(i.status) && (
                  <ConfirmButton title={`${vi.shared.cancel}?`} danger onConfirm={() => act.mutate({ x: i, action: 'Cancel' })}>{vi.shared.cancel}</ConfirmButton>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<{ number: string; issuedDate: Dayjs; amount: number; currencyCode: string }>
        open={creating}
        title={vi.pur.newInvoice}
        initialValues={{ issuedDate: dayjs(), currencyCode: order.currencyCode }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Supplier_Invoice', {
            body: { purchaseOrderId: order.id, number: v.number, issuedDate: toDateOnly(v.issuedDate) ?? '', amount: v.amount, currencyCode: v.currencyCode },
          }))
        }
        invalidate={[key]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="number" label={vi.pur.number} rules={required}><Input /></Form.Item>
        <Space>
          <Form.Item name="issuedDate" label={vi.pur.issuedDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          <Form.Item name="amount" label={vi.fin.amount} rules={required}><InputNumber min={0} style={{ width: 200 }} /></Form.Item>
          <Form.Item name="currencyCode" label={vi.fin.currency} rules={required}><Input maxLength={3} style={{ width: 80 }} /></Form.Item>
        </Space>
      </FormModal>
      <ReasonModal
        open={excepting !== null}
        danger={false}
        okText={submitLabel.label}
        title={`${vi.pur.exception} · ${excepting?.number ?? ''}`}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Supplier_Invoice/{id}/Submit', { params: { path: { id: excepting!.id } }, body: { reason } }))}
        invalidate={[key, ['workflowTask'], ['workflowProgress']]}
        onClose={() => setExcepting(null)}
      />
    </>
  );
}

function InvoiceDetail({ id, currency }: { id: string; currency: string }) {
  const q = useQuery({ queryKey: ['supplierInvoice', id], queryFn: () => unwrap(api.GET('/api/v1/Supplier_Invoice/{id}', { params: { path: { id } } })) });
  const d = q.data;
  if (!d) return null;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Descriptions size="small" column={3}>
        <Descriptions.Item label={vi.pur.receivedAmount}>{formatAmount(d.receivedAmount, currency)}</Descriptions.Item>
        <Descriptions.Item label={vi.pur.invoicedBefore}>{formatAmount(d.invoicedBefore, currency)}</Descriptions.Item>
        <Descriptions.Item label={vi.pur.tolerance}>{formatAmount(d.tolerance, currency)}</Descriptions.Item>
      </Descriptions>
      {d.payables.length > 0 && (
        <Table rowKey="financeRequestId" size="small" title={() => vi.pur.payables} dataSource={d.payables} pagination={false}
          columns={[
            { title: vi.fin.requests, dataIndex: 'financeRequestId', render: shortId },
            { title: vi.fin.amount, dataIndex: 'amount', align: 'right', render: (n: number) => formatAmount(n, currency) },
            { title: vi.fin.paid, dataIndex: 'paidAmount', align: 'right', render: (n: number) => formatAmount(n, currency) },
            { title: vi.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
          ]} />
      )}
    </Space>
  );
}
const orderValues = (x: OrderDetail): Partial<OrderValues> => ({
  number: x.order.number, currencyCode: x.order.currencyCode, contractDocumentId: x.order.contractDocumentId,
  lines: x.lines.map((l) => ({ description: l.line.description, quantity: l.line.quantity, unitPrice: l.line.unitPrice, budgetLineId: l.line.budgetLineId ?? '', itemId: l.line.itemId })),
});

