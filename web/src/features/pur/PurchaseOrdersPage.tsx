import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Select, Space, Statistic, Table, Tabs, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, formatDateTime, toDateOnly, toIsoOffset } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useDocumentTitles, useEquipmentTypeOptions, useItemOptions, useSupplierOptions, useWarehouseOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, ReportFileButtons, useOpenParamEffect } from '@/shared/PageParts';
import { DocumentSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { BudgetLineSelect } from '@/features/fin/BudgetLineSelect';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { useSubmitLabel } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Order = Schemas['PurchaseOrderDto'];
type OrderDetail = Schemas['PurchaseOrderDetailDto'];
type LineStatus = Schemas['PurchaseOrderLineStatusDto'];
type Invoice = Schemas['SupplierInvoiceDto'];
type OrderStatus = 'Draft' | 'Approved' | 'Partially_Received' | 'Received' | 'Closed' | 'Cancelled' | 'Superseded';
const STATUSES: OrderStatus[] = ['Draft', 'Approved', 'Partially_Received', 'Received', 'Closed', 'Cancelled', 'Superseded'];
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
  useOpenParamEffect((id) => setViewing(id));

  const q = useQuery({
    queryKey: ['purchaseOrder', 'list', list.query, status, awaitingReceipt],
    queryFn: () => unwrap(api.GET('/api/v1/Purchase_Order', { params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(awaitingReceipt ? { Awaiting_Receipt: true } : {}) } } })),
  });

  return (
    <Card title={tx.pur.orders}>
      <Alert type="info" showIcon style={{ marginBottom: 12 }} message={tx.labels.lapDonMuaTuBaoGia} />
      <ViewFilterTag view={awaitingReceipt ? 'Awaiting_Receipt' : undefined} onClear={() => { setAwaitingReceipt(false); url.clear('Awaiting_Receipt'); list.resetPage(); }} />
<ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Purchase_Order" exportParams={{ ...list.query, Status: status, Awaiting_Receipt: awaitingReceipt || undefined }}
        filters={<Select allowClear placeholder={tx.common.status} style={{ width: 180 }} options={statusOptions(STATUSES)} value={status}
          onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <Table<Order>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.pur.number, dataIndex: 'number', width: 140 },
          { title: tx.time.version, dataIndex: 'versionNumber', width: 90 },
          { title: tx.pur.supplier, dataIndex: 'supplierId', render: (id: string) => suppliers.name(id) },
          { title: tx.fin.currency, dataIndex: 'currencyCode', width: 80 },
          { title: tx.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          { title: tx.common.updatedAt, width: 150, render: (_, o) => formatDateTime(o.updatedAt ?? o.createdAt) },
          { title: '', width: 90, render: (_, o) => <Button size="small" onClick={() => setViewing(o.id)}>{tx.common.detail}</Button> },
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
  const docTitle = useDocumentTitles(); // tên văn bản thay cho GUID ở màn so sánh (2026-12-10)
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
      title={o ? `${tx.common.edit} ${o.number} v${o.versionNumber}` : `${tx.common.create} ${tx.pur.orders.toLowerCase()} · ${fromRequest ? suppliers.name(fromRequest.quotation.supplierId) : ''}`}
      initialValues={initial}
      versioned={o ? {
        rowVersion: o.rowVersion,
        reload: async () => {
          const x = await unwrap(api.GET('/api/v1/Purchase_Order/{id}', { params: { path: { id: o.id } } }));
          return { values: orderValues(x), rowVersion: x.order.rowVersion };
        },
        compare: [
          { name: 'contractDocumentId', label: tx.pur.contract, format: docTitle },
          { name: 'lines', label: tx.pur.lines },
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
        <Form.Item name="number" label={tx.pur.number} rules={required}><Input disabled={!!o} /></Form.Item>
        <Form.Item name="currencyCode" label={tx.fin.currency} rules={required}><Input maxLength={3} style={{ width: 80 }} disabled={!!o} /></Form.Item>
        <Form.Item name="contractDocumentId" label={tx.pur.contract} style={{ width: 420 }}><DocumentSelect context="PUR.OrderContract" /></Form.Item>
      </Space>
      <Typography.Text strong>{tx.pur.lines}</Typography.Text>
      <Form.List name="lines">
        {(fields, { add, remove }) => (
          <>
            {fields.map((field) => (
              <Space key={field.key} align="start" wrap>
                <Form.Item name={[field.name, 'description']} rules={required}><Input placeholder={tx.pur.description} style={{ width: 200 }} /></Form.Item>
                <Form.Item name={[field.name, 'itemId']}><Select allowClear showSearch filterOption={filterOption} placeholder={tx.pur.item} options={items.options} style={{ width: 180 }} /></Form.Item>
                <Form.Item name={[field.name, 'quantity']} rules={required}><InputNumber placeholder={tx.pur.quantity} min={0} style={{ width: 90 }} /></Form.Item>
                <Form.Item name={[field.name, 'unitPrice']} rules={required}><InputNumber placeholder={tx.pur.unitPrice} min={0} style={{ width: 130 }} /></Form.Item>
                <Form.Item name={[field.name, 'budgetLineId']} rules={required} style={{ width: 330 }}><BudgetLineSelect /></Form.Item>
                <Button danger onClick={() => remove(field.name)} disabled={fields.length === 1}>−</Button>
              </Space>
            ))}
            <Button onClick={() => add({ description: '', quantity: 1, unitPrice: 0, budgetLineId: '', itemId: null })}>{tx.fin.addLine}</Button>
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
    <Drawer open={orderId !== null} onClose={onClose} width={1140} destroyOnHidden title={o ? `${tx.pur.orders} ${o.number} v${o.versionNumber}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {o && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space size="large" wrap>
            <StatusTag status={o.status} />
            <WorkflowProgressButton resourceType="Purchase_Order" resourceId={o.id} />
            <span>{suppliers.name(o.supplierId)}</span>
            <Statistic title={tx.pur.totalAmount} value={formatAmount(d.totalAmount, o.currencyCode)} />
            <Statistic title={tx.pur.receivedAmount} value={formatAmount(d.receivedAmount, o.currencyCode)} />
            <Statistic title={tx.pur.invoicedAmount} value={formatAmount(d.invoicedAmount, o.currencyCode)} />
          </Space>
          <Space wrap>
            {o.status === 'Draft' && can(P.purchaseOrder.manage) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
            {o.status === 'Draft' && can(P.purchaseOrder.submit) && (
              <SubmitButton resourceType="Purchase_Order" hint={tx.pur.budgetHint} onConfirm={() => act.mutate({ x: o, action: 'Submit' })} />
            )}
            {o.status === 'Approved' && can(P.purchaseOrder.manage) && (
              <ConfirmButton title={`${tx.pur.revise}?`} onConfirm={() => act.mutate({ x: o, action: 'Revise' })}>{tx.pur.revise}</ConfirmButton>
            )}
            {['Draft', 'Approved'].includes(o.status) && can(P.purchaseOrder.manage) && (
              <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => act.mutate({ x: o, action: 'Cancel' })}>{tx.shared.cancel}</ConfirmButton>
            )}
            {['Approved', 'Partially_Received', 'Received'].includes(o.status) && can(P.purchaseOrder.manage) && (
              <ConfirmButton title={`${tx.pur.close}?`} onConfirm={() => act.mutate({ x: o, action: 'Close' })}>{tx.pur.close}</ConfirmButton>
            )}
            {can(P.purchaseOrder.report) && <Button size="small" icon={<DownloadOutlined />} onClick={() => void report()}>{tx.shared.downloadCsv}</Button>}
            {can(P.purchaseOrder.report) && <ReportFileButtons path="/api/v1/Purchase_Order/Report" params={{ Purchase_Order_ID: orderId }} name={`don-mua-${o?.number ?? ''}`} />}
          </Space>
          <Tabs
            destroyOnHidden
            items={[
              { key: 'lines', label: tx.pur.lines, children: <LinesTable rows={d.lines} currency={o.currencyCode} /> },
              { key: 'receipts', label: tx.pur.receipts, children: <ReceiptsTab order={o} lines={d.lines} canPost={!!received} /> },
              { key: 'acceptances', label: tx.pur.acceptances, children: <AcceptancesTab order={o} lines={d.lines} canPost={!!received} /> },
              { key: 'invoices', label: tx.pur.invoices, children: <InvoicesTab order={o} /> },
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
    <ClientTable<LineStatus>
      rowKey={(l) => l.line.id}
      size="small"
      dataSource={rows}
      columns={[
        { title: tx.pur.description, render: (_, l) => l.line.description },
        { title: tx.inv.item, render: (_, l) => items.name(l.line.itemId) },
        { title: tx.pur.quantity, align: 'right', width: 90, render: (_, l) => l.line.quantity },
        { title: tx.pur.unitPrice, align: 'right', width: 130, render: (_, l) => money(l.line.unitPrice) },
        { title: tx.pur.value, align: 'right', width: 150, render: (_, l) => formatAmount(l.value, currency) },
        { title: tx.pur.accepted, align: 'right', width: 90, dataIndex: 'acceptedQuantity' },
        { title: tx.pur.rejected, align: 'right', width: 90, dataIndex: 'rejectedQuantity' },
        { title: tx.pur.acceptedAmount, align: 'right', width: 140, render: (_, l) => money(l.acceptedServiceAmount) },
        { title: tx.pur.complete, width: 70, render: (_, l) => (l.complete ? '✓' : '') },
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
  /** C8: hàng nhận là thiết bị → chọn nhóm thiết bị, hệ thống tự lập hồ sơ thiết bị nháp liên kết phiếu nhận. */
  equipmentTypeId?: string | null;
}

/** API-PUR-08: nhận hàng theo dòng (409 vượt số còn lại); dòng có vật tư tự nhập kho INV. */
function ReceiptsTab({ order, lines, canPost }: { order: Order; lines: LineStatus[]; canPost: boolean }) {
  const { can } = useAuth();
  const warehouses = useWarehouseOptions();
  const equipmentTypes = useEquipmentTypeOptions();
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
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setPosting(true)}>{tx.pur.newReceipt}</Button>
      )}
      <ClientTable
        rowKey={(r) => r.receipt.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        expandable={{
          expandedRowRender: (r) => (
            <Table rowKey="id" size="small" dataSource={r.lines} pagination={false}
              columns={[
                { title: tx.pur.description, dataIndex: 'purchaseOrderLineId', render: lineLabel },
                { title: tx.pur.accepted, dataIndex: 'acceptedQuantity', align: 'right' },
                { title: tx.pur.rejected, dataIndex: 'rejectedQuantity', align: 'right' },
              ]} />
          ),
        }}
        columns={[
          { title: tx.pur.receivedAt, render: (_, r) => formatDateTime(r.receipt.receivedAt) },
          { title: tx.inv.movements, render: (_, r) => shortId(r.receipt.stockMovementId) },
          { title: tx.common.status, width: 130, render: (_, r) => <StatusTag status={r.receipt.status} /> },
          {
            title: '',
            width: 90,
            render: (_, r) => r.receipt.status === 'Posted' && can(P.goodsReceipt.manage) && (
              <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => cancel.mutate(r.receipt)}>{tx.shared.cancel}</ConfirmButton>
            ),
          },
        ]}
      />
      <FormModal<{ receivedAt: Dayjs; warehouseId: string | null; lines: ReceiptLine[] }>
        open={posting}
        width={980}
        title={tx.pur.newReceipt}
        extra={can(P.equipmentType.read) ? <Alert type="info" showIcon message={tx.inv.equipmentTypeHint} style={{ marginBottom: 12 }} /> : undefined}
        initialValues={{
          receivedAt: dayjs(),
          lines: open.map((l) => ({
            purchaseOrderLineId: l.line.id,
            label: tx.misc.remaining(l.line.description, l.line.quantity - l.acceptedQuantity),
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
                  lotNumber: l.lotNumber || null, expiryDate: toDateOnly(l.expiryDate), equipmentTypeId: l.equipmentTypeId ?? null,
                })),
            },
          }))
        }
        invalidate={[key, ['purchaseOrder'], ['stock']]}
        onClose={() => setPosting(false)}
      >
        <Space wrap>
          <Form.Item name="receivedAt" label={tx.pur.receivedAt} rules={required}><DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" /></Form.Item>
          <Form.Item name="warehouseId" label={tx.pur.warehouse}><Select allowClear showSearch filterOption={filterOption} options={warehouses.options} style={{ width: 260 }} /></Form.Item>
        </Space>
        <Form.List name="lines">
          {(fields) =>
            fields.map((field) => (
              <Space key={field.key} align="start" wrap>
                <Form.Item name={[field.name, 'purchaseOrderLineId']} hidden><Input /></Form.Item>
                <Form.Item name={[field.name, 'label']}><Input disabled style={{ width: 260 }} /></Form.Item>
                <Form.Item name={[field.name, 'acceptedQuantity']}><InputNumber placeholder={tx.pur.accepted} min={0} style={{ width: 100 }} /></Form.Item>
                <Form.Item name={[field.name, 'rejectedQuantity']}><InputNumber placeholder={tx.pur.rejected} min={0} style={{ width: 100 }} /></Form.Item>
                <Form.Item name={[field.name, 'lotNumber']}><Input placeholder={tx.pur.lotNumber} style={{ width: 130 }} /></Form.Item>
                <Form.Item name={[field.name, 'expiryDate']}><DatePicker placeholder={tx.pur.expiryDate} format="DD/MM/YYYY" /></Form.Item>
                {can(P.equipmentType.read) && (
                  <Form.Item name={[field.name, 'equipmentTypeId']}>
                    <Select allowClear showSearch filterOption={filterOption} placeholder={tx.inv.equipmentType} options={equipmentTypes.options} style={{ width: 240 }} />
                  </Form.Item>
                )}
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
      {canPost && can(P.goodsReceipt.manage) && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>{tx.pur.newAcceptance}</Button>}
      <ClientTable
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: tx.pur.description, dataIndex: 'purchaseOrderLineId', render: lineLabel },
          { title: tx.pur.acceptedAmount, dataIndex: 'acceptedAmount', align: 'right', render: (n: number) => formatAmount(n, order.currencyCode) },
          { title: tx.shared.document, dataIndex: 'documentId', render: shortId },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          {
            title: '',
            width: 90,
            render: (_, a) => a.status === 'Accepted' && can(P.goodsReceipt.manage) && (
              <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => cancel.mutate(a)}>{tx.shared.cancel}</ConfirmButton>
            ),
          },
        ]}
      />
      <FormModal<Schemas['AcceptServiceRequest']>
        open={creating}
        title={tx.pur.newAcceptance}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Service_Acceptance', { body: v }))}
        invalidate={[key, ['purchaseOrder', 'detail', order.id]]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="purchaseOrderLineId" label={tx.pur.description} rules={required}>
          <Select options={lines.filter((l) => !l.complete).map((l) => ({ value: l.line.id, label: `${l.line.description} · ${formatAmount(l.value - l.acceptedServiceAmount)}` }))} />
        </Form.Item>
        <Form.Item name="acceptedAmount" label={tx.pur.acceptedAmount} rules={required}><InputNumber min={0} style={{ width: 220 }} /></Form.Item>
        <Form.Item name="documentId" label={tx.shared.document} rules={required}><DocumentSelect context="PUR.OrderAcceptance" /></Form.Item>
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
      <Alert type="info" showIcon message={tx.pur.matchHint} style={{ marginBottom: 12 }} />
      {can(P.supplierInvoice.manage) && !['Draft', 'Cancelled', 'Superseded'].includes(order.status) && (
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setCreating(true)}>{tx.pur.newInvoice}</Button>
      )}
      <ClientTable<Invoice>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        expandable={{ expandedRowRender: (i) => <InvoiceDetail id={i.id} currency={i.currencyCode} /> }}
        columns={[
          { title: tx.pur.number, dataIndex: 'number' },
          { title: tx.pur.issuedDate, dataIndex: 'issuedDate', width: 120, render: formatDate },
          { title: tx.fin.amount, dataIndex: 'amount', align: 'right', render: (n: number, i) => formatAmount(n, i.currencyCode) },
          { title: tx.common.status, dataIndex: 'status', width: 160, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.common.actions,
            width: 280,
            render: (_, i) => can(P.supplierInvoice.manage) && (
              <Space wrap>
                {i.status === 'Received' && <ConfirmButton title={`${tx.pur.match}?`} onConfirm={() => act.mutate({ x: i, action: 'Match' })}>{tx.pur.match}</ConfirmButton>}
                {i.status === 'On_Hold' && can(P.supplierInvoice.submit) && <Button size="small" onClick={() => setExcepting(i)}>{tx.pur.exception}</Button>}
                {['Received', 'On_Hold', 'Matched'].includes(i.status) && (
                  <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => act.mutate({ x: i, action: 'Cancel' })}>{tx.shared.cancel}</ConfirmButton>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<{ number: string; issuedDate: Dayjs; amount: number; currencyCode: string }>
        open={creating}
        title={tx.pur.newInvoice}
        initialValues={{ issuedDate: dayjs(), currencyCode: order.currencyCode }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Supplier_Invoice', {
            body: { purchaseOrderId: order.id, number: v.number, issuedDate: toDateOnly(v.issuedDate) ?? '', amount: v.amount, currencyCode: v.currencyCode },
          }))
        }
        invalidate={[key]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="number" label={tx.pur.number} rules={required}><Input /></Form.Item>
        <Space>
          <Form.Item name="issuedDate" label={tx.pur.issuedDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          <Form.Item name="amount" label={tx.fin.amount} rules={required}><InputNumber min={0} style={{ width: 200 }} /></Form.Item>
          <Form.Item name="currencyCode" label={tx.fin.currency} rules={required}><Input maxLength={3} style={{ width: 80 }} /></Form.Item>
        </Space>
      </FormModal>
      <ReasonModal
        open={excepting !== null}
        danger={false}
        okText={submitLabel.label}
        title={`${tx.pur.exception} · ${excepting?.number ?? ''}`}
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
        <Descriptions.Item label={tx.pur.receivedAmount}>{formatAmount(d.receivedAmount, currency)}</Descriptions.Item>
        <Descriptions.Item label={tx.pur.invoicedBefore}>{formatAmount(d.invoicedBefore, currency)}</Descriptions.Item>
        <Descriptions.Item label={tx.pur.tolerance}>{formatAmount(d.tolerance, currency)}</Descriptions.Item>
      </Descriptions>
      {d.payables.length > 0 && (
        <ClientTable rowKey="financeRequestId" size="small" title={() => tx.pur.payables} dataSource={d.payables}
          columns={[
            { title: tx.fin.requests, dataIndex: 'financeRequestId', render: shortId },
            { title: tx.fin.amount, dataIndex: 'amount', align: 'right', render: (n: number) => formatAmount(n, currency) },
            { title: tx.fin.paid, dataIndex: 'paidAmount', align: 'right', render: (n: number) => formatAmount(n, currency) },
            { title: tx.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
          ]} />
      )}
    </Space>
  );
}
const orderValues = (x: OrderDetail): Partial<OrderValues> => ({
  number: x.order.number, currencyCode: x.order.currencyCode, contractDocumentId: x.order.contractDocumentId,
  lines: x.lines.map((l) => ({ description: l.line.description, quantity: l.line.quantity, unitPrice: l.line.unitPrice, budgetLineId: l.line.budgetLineId ?? '', itemId: l.line.itemId })),
});

