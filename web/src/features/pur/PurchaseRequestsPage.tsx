import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Select, Space, Table, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { ResourceSelect } from '@/shared/ResourceSelect';
import { filterOption, useDepartmentOptions, useSupplierOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, useOpenParamEffect } from '@/shared/PageParts';
import { DocumentSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { BudgetLineSelect } from '@/features/fin/BudgetLineSelect';
import { OrderFormModal } from './PurchaseOrdersPage';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { WorkflowProgressLine } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type PurchaseRequest = Schemas['PurchaseRequestDto'];
type RequestDetail = Schemas['PurchaseRequestDetailDto'];
type Quotation = Schemas['SupplierQuotationDto'];
type RequestStatus = 'Draft' | 'Approved' | 'Rejected' | 'Cancelled' | 'Closed';

interface RequestValues {
  departmentId: string;
  projectId: string | null;
  number: string;
  reason: string;
  lines: { id?: string | null; description: string; quantity: number; estimatedAmount: number; budgetLineId: string }[];
}

/** UI-PUR-01, API-PUR-07, FR-PUR-002/003: nhu cầu mua (dự toán, nguồn ngân sách), báo giá, chọn báo giá. */
export function PurchaseRequestsPage() {
  const { can } = useAuth();
  const list = useListState();
  const departments = useDepartmentOptions();
  const [status, setStatus] = useState<RequestStatus>();
  const url = useUrlFilters();
  const [awaitingOrder, setAwaitingOrder] = useState(() => url.flag('Awaiting_Order'));
  const [departmentId, setDepartmentId] = useState<string>();
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  useOpenParamEffect((id) => setViewing(id));

  const q = useQuery({
    queryKey: ['purchaseRequest', 'list', list.query, status, departmentId, awaitingOrder],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Purchase_Request', {
        params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(awaitingOrder ? { Awaiting_Order: true } : {}), ...(departmentId ? { Department_ID: departmentId } : {}) } },
      })),
  });

  return (
    <Card title={tx.pur.requests}>
      <ViewFilterTag view={awaitingOrder ? 'Awaiting_Order' : undefined} onClear={() => { setAwaitingOrder(false); url.clear('Awaiting_Order'); list.resetPage(); }} />
<ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Purchase_Request" exportParams={{ ...list.query, Status: status, Department_ID: departmentId, Awaiting_Order: awaitingOrder || undefined }}
        onCreate={can(P.purchaseRequest.create) ? () => setCreating(true) : undefined}
        filters={
          <>
            <Select allowClear placeholder={tx.common.status} style={{ width: 160 }} options={statusOptions(['Draft', 'Approved', 'Rejected', 'Cancelled', 'Closed'])}
              value={status} onChange={(v) => { setStatus(v); list.resetPage(); }} />
            <Select allowClear showSearch filterOption={filterOption} placeholder={tx.pur.department} style={{ width: 220 }} options={departments.options}
              value={departmentId} onChange={(v) => { setDepartmentId(v); list.resetPage(); }} />
          </>
        }
      />
      <Table<PurchaseRequest>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.pur.number, dataIndex: 'number', width: 140 },
          { title: tx.pur.department, dataIndex: 'departmentId', render: (id: string) => departments.name(id) },
          { title: tx.pur.reason, dataIndex: 'reason', ellipsis: true },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          { title: tx.common.createdAt, dataIndex: 'createdAt', width: 150, render: formatDateTime },
          { title: '', width: 90, render: (_, r) => <Button size="small" onClick={() => setViewing(r.id)}>{tx.common.detail}</Button> },
        ], q.data)}
      />
      <RequestFormModal open={creating} onClose={() => setCreating(false)} onSaved={setViewing} />
      <RequestDrawer requestId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

const purchaseRequestValues = (x: RequestDetail): Partial<RequestValues> => ({
  departmentId: x.request.departmentId, number: x.request.number, reason: x.request.reason,
  lines: x.lines.map((l) => ({ id: l.id, description: l.description, quantity: l.quantity, estimatedAmount: l.estimatedAmount, budgetLineId: l.budgetLineId ?? '' })),
});

function RequestFormModal({ open, detail, onClose, onSaved }: { open: boolean; detail?: RequestDetail; onClose: () => void; onSaved?: (id: string) => void }) {
  const departments = useDepartmentOptions();
  const r = detail?.request;
  return (
    <FormModal<RequestValues>
      open={open}
      width={980}
      title={r ? `${tx.common.edit} ${r.number}` : `${tx.common.create} ${tx.pur.requests.toLowerCase()}`}
      initialValues={
        r && detail
          ? purchaseRequestValues(detail)
          : { lines: [{ description: '', quantity: 1, estimatedAmount: 0, budgetLineId: '' }] }
      }
      versioned={r ? {
        rowVersion: r.rowVersion,
        reload: async () => {
          const x = await unwrap(api.GET('/api/v1/Purchase_Request/{id}', { params: { path: { id: r.id } } }));
          return { values: purchaseRequestValues(x), rowVersion: x.request.rowVersion };
        },
        compare: [
          { name: 'departmentId', label: tx.pur.department, format: (v) => departments.name(v as string | null) || '—' },
          { name: 'reason', label: tx.pur.reason },
          { name: 'lines', label: tx.pur.lines },
        ],
      } : undefined}
      onSubmit={async (v, rv) => {
        const lines = v.lines.map((l) => ({ id: l.id ?? null, description: l.description, quantity: l.quantity, estimatedAmount: l.estimatedAmount, budgetLineId: l.budgetLineId }));
        const saved = r
          ? await unwrap(api.PATCH('/api/v1/Purchase_Request/{id}', { params: { path: { id: r.id } }, body: { departmentId: v.departmentId, reason: v.reason, lines }, headers: ifMatch(rv ?? r.rowVersion) }))
          : await unwrap(api.POST('/api/v1/Purchase_Request', { body: { departmentId: v.departmentId, projectId: v.projectId || null, number: v.number, reason: v.reason, lines } }));
        onSaved?.(saved.request.id);
      }}
      invalidate={[['purchaseRequest']]}
      onClose={onClose}
    >
      <Space wrap>
        <Form.Item name="number" label={tx.pur.number} rules={required}><Input disabled={!!r} /></Form.Item>
        <Form.Item name="departmentId" label={tx.pur.department} rules={required}>
          <Select showSearch filterOption={filterOption} options={departments.options} style={{ width: 260 }} />
        </Form.Item>
        {!r && <Form.Item name="projectId" label={tx.fin.project}><ResourceSelect type="Project" /></Form.Item>}
      </Space>
      <Form.Item name="reason" label={tx.pur.reason} rules={required}><Input.TextArea rows={2} /></Form.Item>
      <Typography.Text strong>{tx.pur.lines}</Typography.Text>
      <Form.List name="lines">
        {(fields, { add, remove }) => (
          <>
            {fields.map((field) => (
              <Space key={field.key} align="start" wrap>
                <Form.Item name={[field.name, 'id']} hidden><Input /></Form.Item>
                <Form.Item name={[field.name, 'description']} rules={required}><Input placeholder={tx.pur.description} style={{ width: 240 }} /></Form.Item>
                <Form.Item name={[field.name, 'quantity']} rules={required}><InputNumber placeholder={tx.pur.quantity} min={0} style={{ width: 100 }} /></Form.Item>
                <Form.Item name={[field.name, 'estimatedAmount']} rules={required}><InputNumber placeholder={tx.pur.estimated} min={0} style={{ width: 150 }} /></Form.Item>
                <Form.Item name={[field.name, 'budgetLineId']} rules={required} style={{ width: 360 }}><BudgetLineSelect /></Form.Item>
                <Button danger onClick={() => remove(field.name)} disabled={fields.length === 1}>−</Button>
              </Space>
            ))}
            <Button onClick={() => add({ description: '', quantity: 1, estimatedAmount: 0, budgetLineId: '' })}>{tx.fin.addLine}</Button>
          </>
        )}
      </Form.List>
    </FormModal>
  );
}

function RequestDrawer({ requestId, onClose }: { requestId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const departments = useDepartmentOptions();
  const suppliers = useSupplierOptions();
  const [editing, setEditing] = useState(false);
  const [quoting, setQuoting] = useState(false);
  const [selecting, setSelecting] = useState<Quotation | null>(null);
  const [ordering, setOrdering] = useState<Quotation | null>(null);
  const key = ['purchaseRequest', 'detail', requestId];
  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Purchase_Request/{id}', { params: { path: { id: requestId! } } })),
    enabled: requestId !== null,
  });
  const d = q.data;
  const r = d?.request;

  const act = useApiMutation(
    async ({ x, action }: { x: PurchaseRequest; action: 'Submit' | 'Cancel' | 'Close' }): Promise<unknown> => {
      if (action === 'Submit') return unwrap(api.POST('/api/v1/Purchase_Request/{id}/Submit', { params: { path: { id: x.id } } }));
      if (action === 'Cancel') return unwrap(api.POST('/api/v1/Purchase_Request/{id}/Cancel', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) }));
      return unwrap(api.POST('/api/v1/Purchase_Request/{id}/Close', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) }));
    },
    { invalidate: [['purchaseRequest'], ['workflowTask'], ['workflowProgress']] },
  );

  return (
    <Drawer open={requestId !== null} onClose={onClose} width={1040} destroyOnHidden title={r ? `${tx.pur.requests} ${r.number}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={tx.common.status}><StatusTag status={r.status} /></Descriptions.Item>
            <Descriptions.Item label={tx.pur.department}>{departments.name(r.departmentId)}</Descriptions.Item>
            <Descriptions.Item label={tx.pur.estimatedTotal}>{formatAmount(d.estimatedTotal)}</Descriptions.Item>
            <Descriptions.Item label={tx.pur.reason} span={3}>{r.reason}</Descriptions.Item>
          </Descriptions>
          <WorkflowProgressLine resourceType="Purchase_Request" resourceId={r.id} />
          <Space wrap>
            {r.status === 'Draft' && can(P.purchaseRequest.create) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
            {r.status === 'Draft' && can(P.purchaseRequest.submit) && (
              <SubmitButton resourceType="Purchase_Request" onConfirm={() => act.mutate({ x: r, action: 'Submit' })} />
            )}
            {['Draft', 'Approved'].includes(r.status) && can(P.purchaseRequest.create) && (
              <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => act.mutate({ x: r, action: 'Cancel' })}>{tx.shared.cancel}</ConfirmButton>
            )}
            {r.status === 'Approved' && can(P.purchaseRequest.create) && (
              <ConfirmButton title={`${tx.pur.close}?`} onConfirm={() => act.mutate({ x: r, action: 'Close' })}>{tx.pur.close}</ConfirmButton>
            )}
          </Space>
          <ClientTable
            rowKey="id"
            size="small"
            title={() => tx.pur.lines}
            dataSource={d.lines}
            columns={[
              { title: tx.pur.description, dataIndex: 'description' },
              { title: tx.pur.quantity, dataIndex: 'quantity', width: 100, align: 'right' },
              { title: tx.pur.estimated, dataIndex: 'estimatedAmount', width: 160, align: 'right', render: (n: number) => formatAmount(n) },
            ]}
          />
          <Space>
            <Typography.Text strong>{tx.pur.quotations}</Typography.Text>
            <Typography.Text type="secondary">{tx.pur.requiredQuotations(d.requiredQuotations)}</Typography.Text>
            {r.status === 'Approved' && can(P.quotation.manage) && <Button size="small" type="primary" onClick={() => setQuoting(true)}>{tx.pur.addQuotation}</Button>}
          </Space>
          <ClientTable<Quotation>
            rowKey="id"
            size="small"
            dataSource={d.quotations}
            columns={[
              { title: tx.pur.supplier, dataIndex: 'supplierId', render: (id: string) => suppliers.name(id) },
              { title: tx.fin.amount, dataIndex: 'amount', align: 'right', render: (n: number, x) => formatAmount(n, x.currencyCode) },
              { title: tx.pur.validTo, dataIndex: 'validTo', width: 110, render: formatDate },
              { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
              {
                title: '',
                width: 200,
                render: (_, x) => (
                  <Space>
                    {x.status === 'Received' && r.status === 'Approved' && can(P.quotation.manage) && (
                      <Button size="small" onClick={() => setSelecting(x)}>{tx.pur.select}</Button>
                    )}
                    {x.status === 'Selected' && can(P.purchaseOrder.manage) && (
                      <Button size="small" type="primary" onClick={() => setOrdering(x)}>{tx.common.create} {tx.pur.orders.toLowerCase()}</Button>
                    )}
                  </Space>
                ),
              },
            ]}
          />
          <RequestFormModal open={editing} detail={d} onClose={() => setEditing(false)} />
          <FormModal<{ supplierId: string; amount: number; currencyCode: string; validTo: Dayjs | null; documentId: string | null }>
            open={quoting}
            title={tx.pur.addQuotation}
            initialValues={{ currencyCode: 'VND' }}
            onSubmit={(v) =>
              unwrap(api.POST('/api/v1/Supplier_Quotation', {
                body: { purchaseRequestId: r.id, supplierId: v.supplierId, amount: v.amount, currencyCode: v.currencyCode, validTo: toDateOnly(v.validTo), documentId: v.documentId ?? null },
              }))
            }
            invalidate={[key]}
            onClose={() => setQuoting(false)}
          >
            <Form.Item name="supplierId" label={tx.pur.supplier} rules={required}><Select showSearch filterOption={filterOption} options={suppliers.options} /></Form.Item>
            <Space>
              <Form.Item name="amount" label={tx.fin.amount} rules={required}><InputNumber min={0} style={{ width: 220 }} /></Form.Item>
              <Form.Item name="currencyCode" label={tx.fin.currency} rules={required}><Input maxLength={3} style={{ width: 80 }} /></Form.Item>
              <Form.Item name="validTo" label={tx.pur.validTo}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            </Space>
            <Form.Item name="documentId" label={tx.shared.document}><DocumentSelect context="PUR.Quotation" /></Form.Item>
          </FormModal>
          <ReasonModal
            open={selecting !== null}
            danger={false}
            title={`${tx.pur.select} · ${selecting ? suppliers.name(selecting.supplierId) : ''}`}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Supplier_Quotation/{id}/Select', { params: { path: { id: selecting!.id } }, body: { reason } }))}
            invalidate={[key]}
            onClose={() => setSelecting(null)}
          />
          {ordering && (
            <OrderFormModal
              open
              fromRequest={{ request: d, quotation: ordering }}
              onClose={() => setOrdering(null)}
            />
          )}
        </Space>
      )}
    </Drawer>
  );
}
