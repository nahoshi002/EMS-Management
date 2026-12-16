import { DownloadOutlined } from '@ant-design/icons';
import { useQueries, useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, AutoComplete, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Select, Space, Table, Tabs, Tag, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useMemo, useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, formatDateTime, toDateOnly, toIsoOffset } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useDepartmentOptions, useItemOptions, useWarehouseOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, ReportFileButtons, useOpenParamEffect } from '@/shared/PageParts';
import { DocumentSelect } from '@/shared/pickers';
import { ResourceSelect } from '@/shared/ResourceSelect';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { useSubmitLabel } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Movement = Schemas['StockMovementDto'];
type MovementDetail = Schemas['StockMovementDetailDto'];
type MovementType = 'Receipt' | 'Issue' | 'Return' | 'Transfer' | 'Adjustment' | 'Reversal';
type MovementStatus = 'Draft' | 'Posted' | 'Reversed' | 'Cancelled';
/** Loại chứng từ lập tay (Điều chỉnh do kiểm kê sinh, Đảo do thao tác đảo). */
const CREATABLE: MovementType[] = ['Receipt', 'Issue', 'Return', 'Transfer'];
const typeOptions = (types: MovementType[]) => types.map((t) => ({ value: t, label: tx.inv.types[t] }));

interface MovementLine {
  itemId: string;
  quantity: number;
  unit?: string;
  lotNumber?: string;
  /** Lô đang lưu của dòng nháp (sửa nháp không phải nhập lại số lô). */
  stockLotId?: string | null;
  /** Phiếu xuất: giữ chỗ được trừ (Stock_Reservation_ID). */
  sourceLineId?: string | null;
  expiryDate?: Dayjs | null;
  unitPrice?: number | null;
}

interface MovementValues {
  type: MovementType;
  warehouseId: string;
  destinationWarehouseId: string | null;
  number: string;
  occurredAt: Dayjs;
  lines: MovementLine[];
}

/** API-INV-01..06: chứng từ kho nháp → ghi sổ (cập nhật tồn cùng giao dịch), đảo bằng chứng từ đối ứng, báo cáo nhập xuất tồn. */
export function MovementsPage() {
  const { can } = useAuth();
  const { message } = App.useApp();
  const list = useListState();
  const warehouses = useWarehouseOptions();
  const [type, setType] = useState<MovementType>();
  const [status, setStatus] = useState<MovementStatus>();
  const [warehouseId, setWarehouseId] = useState<string>();
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs()]);

  const q = useQuery({
    queryKey: ['stockMovement', 'list', list.query, type, status, warehouseId],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Stock_Movement', {
        params: { query: { ...list.query, ...(type ? { Type: type } : {}), ...(status ? { Status: status } : {}), ...(warehouseId ? { Warehouse_ID: warehouseId } : {}) } },
      })),
  });

  const report = async (section?: 'Consumption') => {
    const params = new URLSearchParams({ From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '', Format: 'csv' });
    if (warehouseId) params.set('Warehouse_ID', warehouseId);
    if (section) params.set('Section', section);
    try {
      await downloadFile(`/api/v1/Stock_Movement/Report?${params.toString()}`, section ? 'tieu-hao.csv' : 'nhap-xuat-ton.csv');
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  return (
    <Card
      title={tx.inv.movements}
      extra={
        can(P.invReport.read) && (
          <Space wrap>
            <DatePicker.RangePicker size="small" format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
            <Button size="small" icon={<DownloadOutlined />} onClick={() => void report()}>{tx.inv.report}</Button>
            <Button size="small" icon={<DownloadOutlined />} onClick={() => void report('Consumption')}>{tx.inv.consumption}</Button>
            <ReportFileButtons path="/api/v1/Stock_Movement/Report" name="nhap-xuat-ton"
              params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]), Warehouse_ID: warehouseId }} />
          </Space>
        )
      }
    >
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Stock_Movement" exportParams={{ ...list.query, Type: type, Status: status, Warehouse_ID: warehouseId }}
        onCreate={can(P.stockMovement.create) ? () => setCreating(true) : undefined}
        filters={
          <>
            <Select allowClear placeholder={tx.inv.type} style={{ width: 150 }} options={typeOptions(['Receipt', 'Issue', 'Return', 'Transfer', 'Adjustment', 'Reversal'])}
              value={type} onChange={(v) => { setType(v); list.resetPage(); }} />
            <Select allowClear placeholder={tx.common.status} style={{ width: 150 }} options={statusOptions(['Draft', 'Posted', 'Reversed', 'Cancelled'])}
              value={status} onChange={(v) => { setStatus(v); list.resetPage(); }} />
            <Select allowClear showSearch filterOption={filterOption} placeholder={tx.inv.warehouse} style={{ width: 220 }} options={warehouses.options}
              value={warehouseId} onChange={(v) => { setWarehouseId(v); list.resetPage(); }} />
          </>
        }
      />
      <Table<Movement>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.inv.number, dataIndex: 'number', width: 140 },
          { title: tx.inv.type, dataIndex: 'type', width: 120, render: (t: string) => tx.inv.types[t] ?? t },
          { title: tx.inv.warehouse, dataIndex: 'warehouseId', render: (id: string) => warehouses.name(id) },
          { title: tx.inv.destination, dataIndex: 'destinationWarehouseId', render: (id: string | null) => warehouses.name(id) },
          { title: tx.inv.occurredAt, dataIndex: 'occurredAt', width: 150, render: formatDateTime },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, m) => <Button size="small" onClick={() => setViewing(m.id)}>{tx.common.detail}</Button> },
        ], q.data)}
      />
      <MovementFormModal open={creating} onClose={() => setCreating(false)} onSaved={setViewing} />
      <MovementDrawer movementId={viewing} onClose={() => setViewing(null)} onOpen={setViewing} />
    </Card>
  );
}

const movementValues = (x: MovementDetail): Partial<MovementValues> => ({
  type: x.movement.type as MovementType, warehouseId: x.movement.warehouseId, destinationWarehouseId: x.movement.destinationWarehouseId, number: x.movement.number,
  occurredAt: dayjs(x.movement.occurredAt),
  lines: x.lines.map((l) => ({ itemId: l.itemId, quantity: l.quantity, unitPrice: l.unitPrice, stockLotId: l.stockLotId, sourceLineId: l.sourceLineId })),
});

function MovementFormModal({ open, detail, onClose, onSaved }: { open: boolean; detail?: MovementDetail; onClose: () => void; onSaved?: (id: string) => void }) {
  const warehouses = useWarehouseOptions();
  const items = useItemOptions();
  const m = detail?.movement;
  return (
    <FormModal<MovementValues>
      open={open}
      width={1040}
      title={m ? `${tx.common.edit} ${m.number}` : `${tx.common.create} ${tx.inv.movements.toLowerCase()}`}
      initialValues={m && detail ? movementValues(detail) : { type: 'Receipt', occurredAt: dayjs(), lines: [{ quantity: 1 } as MovementLine] }}
      versioned={m ? {
        rowVersion: m.rowVersion,
        reload: async () => {
          const x = await unwrap(api.GET('/api/v1/Stock_Movement/{id}', { params: { path: { id: m.id } } }));
          return { values: movementValues(x), rowVersion: x.movement.rowVersion };
        },
        compare: [
          { name: 'warehouseId', label: tx.inv.warehouse, format: (v) => warehouses.name(v as string | null) || '—' },
          { name: 'destinationWarehouseId', label: tx.inv.destination, format: (v) => warehouses.name(v as string | null) || '—' },
          { name: 'occurredAt', label: tx.inv.occurredAt, format: (v) => (v ? (v as Dayjs).format('DD/MM/YYYY HH:mm') : '—') },
          { name: 'lines', label: tx.inv.lines },
        ],
      } : undefined}
      extra={<Alert type="info" showIcon message={tx.labels.soLuongNhapTheoDonVi} style={{ marginBottom: 12 }} />}
      onSubmit={async (v, rv) => {
        const lines = v.lines.map((l) => ({
          itemId: l.itemId, quantity: l.quantity, unit: l.unit || null,
          // Số lô gõ/chọn được ưu tiên (máy chủ tìm lô có sẵn theo số; phiếu nhận/hoàn trả tạo lô mới); không gõ thì giữ lô đang lưu.
          stockLotId: l.lotNumber?.trim() ? null : (l.stockLotId ?? null), lotNumber: l.lotNumber?.trim() || null,
          expiryDate: toDateOnly(l.expiryDate), unitPrice: l.unitPrice ?? null, sourceLineId: v.type === 'Issue' ? (l.sourceLineId ?? null) : null,
        }));
        const common = { warehouseId: v.warehouseId, destinationWarehouseId: v.type === 'Transfer' ? v.destinationWarehouseId : null, occurredAt: toIsoOffset(v.occurredAt) ?? '', lines };
        const saved = m
          ? await unwrap(api.PATCH('/api/v1/Stock_Movement/{id}', { params: { path: { id: m.id } }, body: common, headers: ifMatch(rv ?? m.rowVersion) }))
          : await unwrap(api.POST('/api/v1/Stock_Movement', { body: { ...common, type: v.type, number: v.number } }));
        onSaved?.(saved.movement.id);
      }}
      invalidate={[['stockMovement']]}
      onClose={onClose}
    >
      {(form) => (
        <>
          <Space wrap>
            <Form.Item name="type" label={tx.inv.type} rules={required}><Select options={typeOptions(CREATABLE)} style={{ width: 150 }} disabled={!!m} /></Form.Item>
            <Form.Item name="number" label={tx.inv.number} rules={required}><Input disabled={!!m} /></Form.Item>
            <Form.Item name="warehouseId" label={tx.inv.warehouse} rules={required}><Select showSearch filterOption={filterOption} options={warehouses.options} style={{ width: 220 }} /></Form.Item>
            <Form.Item noStyle shouldUpdate={(a: MovementValues, b: MovementValues) => a.type !== b.type}>
              {() =>
                form.getFieldValue('type') === 'Transfer' && (
                  <Form.Item name="destinationWarehouseId" label={tx.inv.destination} rules={required}>
                    <Select showSearch filterOption={filterOption} options={warehouses.options} style={{ width: 220 }} />
                  </Form.Item>
                )
              }
            </Form.Item>
            <Form.Item name="occurredAt" label={tx.inv.occurredAt} rules={required}><DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" /></Form.Item>
          </Space>
          <Typography.Text strong>{tx.inv.lines}</Typography.Text>
          <Form.List name="lines">
            {(fields, { add, remove }) => (
              <>
                {fields.map((field) => (
                  <Space key={field.key} align="start" wrap>
                    <Form.Item name={[field.name, 'itemId']} rules={required}><Select showSearch filterOption={filterOption} placeholder={tx.inv.item} options={items.options} style={{ width: 240 }} /></Form.Item>
                    <Form.Item name={[field.name, 'quantity']} rules={required}><InputNumber placeholder={tx.inv.quantity} min={0} style={{ width: 110 }} /></Form.Item>
                    <Form.Item name={[field.name, 'unit']}><Input placeholder={tx.inv.unit} style={{ width: 90 }} /></Form.Item>
                    <LineLotFields name={field.name} />
                    <Form.Item name={[field.name, 'expiryDate']}><DatePicker placeholder={tx.inv.expiry} format="DD/MM/YYYY" /></Form.Item>
                    <Form.Item name={[field.name, 'unitPrice']}><InputNumber placeholder={tx.inv.unitPrice} min={0} style={{ width: 130 }} /></Form.Item>
                    <Button danger onClick={() => remove(field.name)} disabled={fields.length === 1}>−</Button>
                  </Space>
                ))}
                <Button onClick={() => add({ quantity: 1 })}>{tx.fin.addLine}</Button>
              </>
            )}
          </Form.List>
        </>
      )}
    </FormModal>
  );
}

/** Lô của các vật tư (GET /Item/{id}/Stock_Lot, cần INV.Item.Read) – bảng id → số lô. */
function useLotNumbers(itemIds: string[]) {
  const { can } = useAuth();
  const results = useQueries({
    queries: [...new Set(itemIds)].map((id) => ({
      queryKey: ['item', 'lots', id],
      queryFn: () => unwrap(api.GET('/api/v1/Item/{id}/Stock_Lot', { params: { path: { id } } })),
      enabled: can(P.item.read),
      staleTime: 30_000,
    })),
  });
  return new Map(results.flatMap((r) => r.data ?? []).map((l) => [l.id, l.number]));
}

/**
 * ui-gaps #6: số lô gợi ý từ lô có sẵn của vật tư, vẫn gõ được số mới cho phiếu nhận/hoàn trả; phiếu xuất chọn được giữ chỗ còn mở cùng kho + vật tư để
 * trừ (FR-INV-005). Chọn giữ chỗ theo lô mà chưa có số lô → dùng lô của giữ chỗ.
 */
function LineLotFields({ name }: { name: number }) {
  const { can } = useAuth();
  const form = Form.useFormInstance<MovementValues>();
  const departments = useDepartmentOptions();
  const itemId = Form.useWatch(['lines', name, 'itemId'], form) as string | undefined;
  const stockLotId = Form.useWatch(['lines', name, 'stockLotId'], form) as string | null | undefined;
  const type = Form.useWatch('type', form) as MovementType | undefined;
  const warehouseId = Form.useWatch('warehouseId', form) as string | undefined;
  const lots = useQuery({
    queryKey: ['item', 'lots', itemId],
    queryFn: () => unwrap(api.GET('/api/v1/Item/{id}/Stock_Lot', { params: { path: { id: itemId! } } })),
    enabled: !!itemId && can(P.item.read),
    staleTime: 30_000,
  });
  const reservations = useQuery({
    queryKey: ['stockReservation', warehouseId, 'Open'],
    queryFn: () => unwrap(api.GET('/api/v1/Stock_Reservation', { params: { query: { Warehouse_ID: warehouseId!, Status: 'Open' } } })),
    enabled: type === 'Issue' && !!warehouseId && can(P.stockReservation.read),
  });
  const lotLabel = (l: Schemas['StockLotDto']) => `${l.number}${l.expiryDate ? ` · ${tx.inv.expiry} ${formatDate(l.expiryDate)}` : ''}`;
  const current = stockLotId ? lots.data?.find((l) => l.id === stockLotId) : undefined;
  const open = (reservations.data ?? []).filter((r) => r.reservation.itemId === itemId && r.openQuantity > 0);
  const source = (r: Schemas['StockReservationDto']) => (r.sourceType === 'Department' ? departments.name(r.sourceId) : `${r.sourceType} ${shortId(r.sourceId)}`);
  return (
    <>
      <Form.Item name={[name, 'stockLotId']} hidden><Input /></Form.Item>
      <Form.Item name={[name, 'lotNumber']}>
        <AutoComplete
          aria-label={tx.inv.lotNumber}
          placeholder={current ? current.number : tx.inv.lotNumber}
          options={(lots.data ?? []).map((l) => ({ value: l.number, label: lotLabel(l) }))}
          filterOption={(input, option) => String(option?.value ?? '').toLowerCase().includes(input.toLowerCase())}
          style={{ width: 190 }}
        />
      </Form.Item>
      {type === 'Issue' && open.length > 0 && (
        <Form.Item name={[name, 'sourceLineId']}>
          <Select
            allowClear
            aria-label={tx.inv.reservationLink}
            placeholder={tx.inv.reservationLink}
            style={{ width: 240 }}
            options={open.map((r) => ({ value: r.reservation.id, label: `${source(r.reservation)} · ${tx.inv.open} ${formatAmount(r.openQuantity)}` }))}
            onChange={(id?: string) => {
              const lot = open.find((r) => r.reservation.id === id)?.reservation.stockLotId;
              if (lot && !form.getFieldValue(['lines', name, 'lotNumber'])) form.setFieldValue(['lines', name, 'stockLotId'], lot);
            }}
          />
        </Form.Item>
      )}
    </>
  );
}

/** Giữ chỗ được trừ của phiếu xuất: "Đơn vị nhận · SL giữ" thay cho mã (lỗi UI 2026-11-22); mọi trạng thái vì giữ chỗ có thể đã đóng. */
function useReservationNames(warehouseId: string | undefined): Map<string, string> {
  const { can } = useAuth();
  const departments = useDepartmentOptions();
  const q = useQuery({
    queryKey: ['stockReservation', warehouseId, 'all'],
    queryFn: () => unwrap(api.GET('/api/v1/Stock_Reservation', { params: { query: { Warehouse_ID: warehouseId! } } })),
    enabled: !!warehouseId && can(P.stockReservation.read),
  });
  return useMemo(() => new Map((q.data ?? []).map(({ reservation: r }) => [r.id,
    `${r.sourceType === 'Department' ? departments.name(r.sourceId) : `${r.sourceType} ${shortId(r.sourceId)}`} · ${tx.inv.quantity} ${formatAmount(r.quantity)}`])),
  [q.data, departments]);
}

function MovementDrawer({ movementId, onClose, onOpen }: { movementId: string | null; onClose: () => void; onOpen: (id: string) => void }) {
  const { can } = useAuth();
  const warehouses = useWarehouseOptions();
  const items = useItemOptions();
  const [editing, setEditing] = useState(false);
  const [reversing, setReversing] = useState(false);
  const q = useQuery({
    queryKey: ['stockMovement', 'detail', movementId],
    queryFn: () => unwrap(api.GET('/api/v1/Stock_Movement/{id}', { params: { path: { id: movementId! } } })),
    enabled: movementId !== null,
  });
  const d = q.data;
  const m = d?.movement;
  const lotNumbers = useLotNumbers(d?.lines.filter((l) => l.stockLotId).map((l) => l.itemId) ?? []);
  const reservationNames = useReservationNames(m?.type === 'Issue' && d?.lines.some((l) => l.sourceLineId) ? m.warehouseId : undefined);
  const act = useApiMutation(
    async ({ x, action }: { x: Movement; action: 'Submit' | 'Cancel' }): Promise<unknown> =>
      action === 'Submit'
        ? unwrap(api.POST('/api/v1/Stock_Movement/{id}/Submit', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) }))
        : unwrap(api.POST('/api/v1/Stock_Movement/{id}/Cancel', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['stockMovement'], ['stock']] },
  );
  return (
    <Drawer open={movementId !== null} onClose={onClose} width={960} destroyOnHidden title={m ? `${tx.inv.types[m.type] ?? m.type} ${m.number}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {m && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={tx.common.status}><StatusTag status={m.status} /></Descriptions.Item>
            <Descriptions.Item label={tx.inv.warehouse}>{warehouses.name(m.warehouseId)}</Descriptions.Item>
            <Descriptions.Item label={tx.inv.destination}>{warehouses.name(m.destinationWarehouseId)}</Descriptions.Item>
            <Descriptions.Item label={tx.inv.occurredAt}>{formatDateTime(m.occurredAt)}</Descriptions.Item>
            <Descriptions.Item label={tx.inv.reverse} span={2}>{d.reversalId ? <a onClick={() => onOpen(d.reversalId!)}>{shortId(d.reversalId)}</a> : '—'}</Descriptions.Item>
          </Descriptions>
          {m.status === 'Draft' && <Alert type="info" showIcon message={tx.inv.postHint} />}
          <Space wrap>
            {m.status === 'Draft' && can(P.stockMovement.create) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
            {m.status === 'Draft' && can(P.stockMovement.submit) && (
              <ConfirmButton title={`${tx.inv.post}?`} onConfirm={() => act.mutate({ x: m, action: 'Submit' })}>{tx.inv.post}</ConfirmButton>
            )}
            {m.status === 'Draft' && can(P.stockMovement.create) && (
              <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => act.mutate({ x: m, action: 'Cancel' })}>{tx.shared.cancel}</ConfirmButton>
            )}
            {m.status === 'Posted' && can(P.stockMovement.reverse) && <Button size="small" danger onClick={() => setReversing(true)}>{tx.inv.reverse}</Button>}
          </Space>
          <ClientTable rowKey="id" size="small" dataSource={d.lines}
            columns={[
              { title: tx.inv.item, dataIndex: 'itemId', render: (id: string) => items.name(id) },
              { title: tx.inv.quantity, dataIndex: 'quantity', align: 'right', render: (n: number) => formatAmount(n) },
              { title: tx.inv.lot, dataIndex: 'stockLotId', render: (id: string | null) => (id ? (lotNumbers.get(id) ?? shortId(id)) : '') },
              ...(m.type === 'Issue' ? [{ title: tx.inv.reservationLink, dataIndex: 'sourceLineId', render: (id: string | null) => (id ? (reservationNames.get(id) ?? shortId(id)) : '') }] : []),
              { title: tx.inv.unitPrice, dataIndex: 'unitPrice', align: 'right', render: (n: number | null) => formatAmount(n) },
            ]} />
          <MovementFormModal open={editing} detail={d} onClose={() => setEditing(false)} />
          <ReasonModal
            open={reversing}
            title={tx.inv.reverse}
            extra={<Alert type="warning" showIcon message={tx.inv.reverseHint} style={{ marginBottom: 12 }} />}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Stock_Movement/{id}/Reverse', { params: { path: { id: m.id } }, body: { reason }, headers: ifMatch(m.rowVersion) }))}
            invalidate={[['stockMovement'], ['stock']]}
            onClose={() => setReversing(false)}
          />
        </Space>
      )}
    </Drawer>
  );
}

type ReservationStatus = 'Open' | 'Consumed' | 'Released';

/** FR-INV-005: giữ chỗ cho đơn vị nhận hoặc dự án; trả phần chưa xuất. */
export function ReservationsPage() {
  const { can } = useAuth();
  const warehouses = useWarehouseOptions();
  const items = useItemOptions();
  const departments = useDepartmentOptions();
  const [warehouseId, setWarehouseId] = useState<string>();
  const [status, setStatus] = useState<ReservationStatus>('Open');
  const [creating, setCreating] = useState(false);
  const q = useQuery({
    queryKey: ['stockReservation', warehouseId, status],
    queryFn: () => unwrap(api.GET('/api/v1/Stock_Reservation', { params: { query: { ...(warehouseId ? { Warehouse_ID: warehouseId } : {}), ...(status ? { Status: status } : {}) } } })),
  });
  const release = useApiMutation(
    (r: Schemas['StockReservationDto']) => unwrap(api.POST('/api/v1/Stock_Reservation/{id}/Release', { params: { path: { id: r.id } }, headers: ifMatch(r.rowVersion) })),
    { invalidate: [['stockReservation'], ['stock']] },
  );
  return (
    <Card title={tx.inv.reservations}>
      <ClientTable
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={can(P.stockReservation.manage) ? () => setCreating(true) : undefined} createLabel={tx.inv.reserve}
        exportType="Stock_Reservation" exportParams={{ Warehouse_ID: warehouseId, Status: status }}
        filters={(
          <>
            <Select allowClear showSearch filterOption={filterOption} placeholder={tx.inv.warehouse} style={{ width: 220 }} options={warehouses.options} value={warehouseId} onChange={setWarehouseId} />
            <Select allowClear placeholder={tx.common.status} style={{ width: 150 }} options={statusOptions(['Open', 'Consumed', 'Released'])} value={status} onChange={setStatus} />
          </>
        )}
        rowKey={(r) => r.reservation.id}
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={50}
        columns={[
          { title: tx.inv.warehouse, render: (_, r) => warehouses.name(r.reservation.warehouseId) },
          { title: tx.inv.item, render: (_, r) => items.name(r.reservation.itemId) },
          { title: tx.inv.quantity, align: 'right', render: (_, r) => formatAmount(r.reservation.quantity) },
          { title: tx.inv.consumed, dataIndex: 'consumedQuantity', align: 'right', render: (n: number) => formatAmount(n) },
          { title: tx.inv.open, dataIndex: 'openQuantity', align: 'right', render: (n: number) => <strong>{formatAmount(n)}</strong> },
          { title: tx.fin.source, render: (_, r) => `${r.reservation.sourceType === 'Department' ? departments.name(r.reservation.sourceId) : `${r.reservation.sourceType} ${shortId(r.reservation.sourceId)}`}` },
          { title: tx.common.status, width: 130, render: (_, r) => <StatusTag status={r.reservation.status} /> },
          {
            title: '',
            width: 150,
            render: (_, r) => r.reservation.status === 'Open' && can(P.stockReservation.manage) && (
              <ConfirmButton title={`${tx.inv.release}?`} onConfirm={() => release.mutate(r.reservation)}>{tx.inv.release}</ConfirmButton>
            ),
          },
        ]}
      />
      <FormModal<Schemas['CreateStockReservationRequest']>
        open={creating}
        title={tx.inv.reserve}
        initialValues={{ warehouseId }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Stock_Reservation', {
            body: { warehouseId: v.warehouseId, itemId: v.itemId, stockLotId: null, quantity: v.quantity, unit: v.unit || null, departmentId: v.departmentId ?? null, projectId: v.projectId || null },
          }))
        }
        invalidate={[['stockReservation'], ['stock']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="warehouseId" label={tx.inv.warehouse} rules={required}><Select showSearch filterOption={filterOption} options={warehouses.options} /></Form.Item>
        <Form.Item name="itemId" label={tx.inv.item} rules={required}><Select showSearch filterOption={filterOption} options={items.options} /></Form.Item>
        <Space>
          <Form.Item name="quantity" label={tx.inv.quantity} rules={required}><InputNumber min={0} /></Form.Item>
          <Form.Item name="unit" label={tx.inv.unit}><Input style={{ width: 100 }} /></Form.Item>
        </Space>
        <Form.Item name="departmentId" label={tx.inv.forDepartment}><Select allowClear showSearch filterOption={filterOption} options={departments.options} /></Form.Item>
        <Form.Item name="projectId" label={tx.inv.forProject}><ResourceSelect type="Project" /></Form.Item>
      </FormModal>
    </Card>
  );
}

type CountStatus = 'Counting' | 'Submitted' | 'Posted' | 'Cancelled' | 'Posting_Failed';
/** A9: đợt lỗi ghi điều chỉnh sửa được, trình lại hoặc hủy như đợt đang đếm. */
const EDITABLE: readonly string[] = ['Counting', 'Posting_Failed'];

/** C9: trình không chênh lệch → máy chủ đóng thẳng (200, không quy trình); có chênh lệch → 202 kèm quy trình duyệt. */
export function countSubmitMessage(result: Schemas['StockCountSubmissionDto']): string {
  return result.workflow === null ? tx.inv.closedNoVariance : tx.common.submitted;
}

/** WF09, FR-INV-006: đợt kiểm kê (chụp tồn), ghi số đếm và nguyên nhân, trình duyệt → chứng từ điều chỉnh. */
export function StockCountsPage() {
  const { can } = useAuth();
  const warehouses = useWarehouseOptions();
  const [warehouseId, setWarehouseId] = useState<string>();
  const [status, setStatus] = useState<CountStatus>();
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [tab, setTab] = useState('counts');
  useOpenParamEffect((id) => setViewing(id));

  const q = useQuery({
    queryKey: ['stockCount', warehouseId, status],
    queryFn: () => unwrap(api.GET('/api/v1/Stock_Count', { params: { query: { ...(warehouseId ? { Warehouse_ID: warehouseId } : {}), ...(status ? { Status: status } : {}) } } })),
  });
  const list = (
      <ClientTable
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={can(P.stockCount.manage) ? () => setCreating(true) : undefined} createLabel={tx.inv.newCount}
        exportType="Stock_Count" exportParams={{ Warehouse_ID: warehouseId, Status: status }}
        filters={(
          <>
            <Select allowClear showSearch filterOption={filterOption} placeholder={tx.inv.warehouse} style={{ width: 220 }} options={warehouses.options} value={warehouseId} onChange={setWarehouseId} />
            <Select allowClear placeholder={tx.common.status} style={{ width: 150 }} options={statusOptions(['Counting', 'Submitted', 'Posting_Failed', 'Posted', 'Cancelled'])} value={status} onChange={setStatus} />
          </>
        )}
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={20}
        columns={[
          { title: tx.inv.number, dataIndex: 'number', width: 140 },
          { title: tx.inv.warehouse, dataIndex: 'warehouseId', render: (id: string) => warehouses.name(id) },
          { title: tx.inv.countDate, dataIndex: 'countDate', width: 120, render: formatDate },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, c) => <Button size="small" onClick={() => setViewing(c.id)}>{tx.common.detail}</Button> },
        ]}
      />
  );
  return (
    <Card title={tx.inv.counts}>
      {can(P.invReport.read) ? (
        <Tabs activeKey={tab} onChange={setTab} destroyOnHidden items={[
          { key: 'counts', label: tx.inv.countList, children: list },
          { key: 'reconciliation', label: tx.inv.reconciliation, children: <CountReconciliation /> },
        ]} />
      ) : list}
      <FormModal<{ warehouseId: string; number: string; countDate: Dayjs }>
        open={creating}
        title={tx.inv.newCount}
        initialValues={{ warehouseId, countDate: dayjs() }}
        extra={<Alert type="warning" showIcon message={tx.inv.countHint} style={{ marginBottom: 12 }} />}
        onSubmit={async (v) => {
          const c = await unwrap(api.POST('/api/v1/Stock_Count', { body: { warehouseId: v.warehouseId, number: v.number, countDate: toDateOnly(v.countDate) ?? '' } }));
          setViewing(c.count.id);
        }}
        invalidate={[['stockCount']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="warehouseId" label={tx.inv.warehouse} rules={required}><Select showSearch filterOption={filterOption} options={warehouses.options} /></Form.Item>
        <Space>
          <Form.Item name="number" label={tx.inv.number} rules={required}><Input /></Form.Item>
          <Form.Item name="countDate" label={tx.inv.countDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        </Space>
      </FormModal>
      <CountDrawer countId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

interface CountLineValues {
  lineId: string | null;
  label: string;
  countedQuantity: number | null;
  reason?: string;
}

export function CountDrawer({ countId, onClose }: { countId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const submitLabel = useSubmitLabel('Stock_Count'); // ADR-0010: tắt duyệt → "Xác nhận"
  const warehouses = useWarehouseOptions();
  const [recording, setRecording] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const key = ['stockCount', 'detail', countId];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Stock_Count/{id}', { params: { path: { id: countId! } } })), enabled: countId !== null });
  const d = q.data;
  const c = d?.count;
  const cancel = useApiMutation((x: Schemas['StockCountDto']) => unwrap(api.POST('/api/v1/Stock_Count/{id}/Cancel', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['stockCount']] });
  return (
    <Drawer open={countId !== null} onClose={onClose} width={960} destroyOnHidden title={c ? `${tx.inv.counts} ${c.number} · ${warehouses.name(c.warehouseId)}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {c && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space wrap>
            <StatusTag status={c.status} />
            <WorkflowProgressButton resourceType="Stock_Count" resourceId={c.id} />
            <span>{tx.inv.countDate}: {formatDate(c.countDate)}</span>
            {d.adjustmentMovementId && <span>{tx.inv.movements}: {shortId(d.adjustmentMovementId)}</span>}
          </Space>
          {(d.postingErrors ?? []).length > 0 && (
            <Alert
              type={c.status === 'Posting_Failed' ? 'error' : 'warning'}
              showIcon
              message={tx.inv.postingErrors}
              description={(
                <>
                  {c.status === 'Posting_Failed' && <Typography.Paragraph>{tx.inv.postingFailedHint}</Typography.Paragraph>}
                  <ul style={{ margin: 0, paddingInlineStart: 20 }}>
                    {(d.postingErrors ?? []).map((e) => <li key={e.id}>{formatDateTime(e.createdAt)} · <Typography.Text code>{e.code}</Typography.Text> {e.message}</li>)}
                  </ul>
                </>
              )}
            />
          )}
          {EDITABLE.includes(c.status) && can(P.stockCount.manage) && (
            <Space>
              <Button size="small" type="primary" onClick={() => setRecording(true)}>{tx.inv.recordCount}</Button>
              {can(P.stockCount.submit) && <Button size="small" onClick={() => setSubmitting(true)}>{submitLabel.label}</Button>}
              <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => cancel.mutate(c)}>{tx.shared.cancel}</ConfirmButton>
            </Space>
          )}
          <ClientTable rowKey={(l) => l.line.id} size="small" dataSource={d.lines} pageSize={50}
            columns={[
              { title: tx.inv.item, dataIndex: 'itemCode' },
              { title: tx.pur.lotNumber, dataIndex: 'lotNumber' },
              { title: tx.inv.system, align: 'right', render: (_, l) => formatAmount(l.line.systemQuantity) },
              { title: tx.inv.counted, align: 'right', render: (_, l) => formatAmount(l.line.countedQuantity) },
              { title: tx.inv.difference, dataIndex: 'difference', align: 'right', render: (n: number | null) => (n ? <strong style={{ color: n < 0 ? 'var(--ems-danger)' : 'var(--ems-success)' }}>{formatAmount(n)}</strong> : formatAmount(n)) },
              { title: tx.shared.reason, render: (_, l) => l.line.reason },
            ]} />
          <FormModal<{ lines: CountLineValues[] }>
            open={recording}
            width={900}
            title={tx.inv.recordCount}
            initialValues={{ lines: d.lines.map((l) => ({ lineId: l.line.id, label: `${l.itemCode}${l.lotNumber ? ` · ${l.lotNumber}` : ''} (${formatAmount(l.line.systemQuantity)})`, countedQuantity: l.line.countedQuantity, reason: l.line.reason ?? undefined })) }}
            onSubmit={(v) =>
              unwrap(api.PATCH('/api/v1/Stock_Count/{id}', {
                params: { path: { id: c.id } },
                body: {
                  lines: v.lines.filter((l) => l.countedQuantity !== null && l.countedQuantity !== undefined).map((l) => ({
                    lineId: l.lineId, itemId: null, stockLotId: null, lotNumber: null, expiryDate: null, countedQuantity: l.countedQuantity!, reason: l.reason || null,
                  })),
                },
                headers: ifMatch(c.rowVersion),
              }))
            }
            invalidate={[key]}
            onClose={() => setRecording(false)}
          >
            <Form.List name="lines">
              {(fields) =>
                fields.map((field) => (
                  <Space key={field.key} align="start">
                    <Form.Item name={[field.name, 'lineId']} hidden><Input /></Form.Item>
                    <Form.Item name={[field.name, 'label']}><Input disabled style={{ width: 320 }} /></Form.Item>
                    <Form.Item name={[field.name, 'countedQuantity']}><InputNumber placeholder={tx.inv.counted} min={0} style={{ width: 130 }} /></Form.Item>
                    <Form.Item name={[field.name, 'reason']}><Input placeholder={tx.shared.reason} style={{ width: 300 }} /></Form.Item>
                  </Space>
                ))
              }
            </Form.List>
          </FormModal>
          <FormModal<{ resultDocumentId: string | null }>
            open={submitting}
            title={submitLabel.label}
            okText={submitLabel.label}
            onSubmit={async (v) => {
              const r = await unwrap(api.POST('/api/v1/Stock_Count/{id}/Submit', { params: { path: { id: c.id } }, body: { resultDocumentId: v.resultDocumentId ?? null } }));
              queryClient.setQueryData(key, r.count);
              return countSubmitMessage(r);
            }}
            invalidate={[['stockCount'], ['workflowTask'], ['workflowProgress']]}
            onClose={() => setSubmitting(false)}
          >
            <Form.Item name="resultDocumentId" label={tx.inv.resultDocument}><DocumentSelect context="INV.StockCount" /></Form.Item>
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}

type ReconciliationRow = Schemas['StockCountReconciliationRowDto'];

/** C9 (chốt 2026-12-12): đối chiếu giá trị chênh lệch kiểm kê đã ghi điều chỉnh trong kỳ cho Tài chính (quyền INV.Report.Read, theo phạm vi kho). */
function CountReconciliation() {
  const warehouses = useWarehouseOptions();
  const [range, setRange] = useState<[Dayjs, Dayjs]>(() => [dayjs().startOf('month'), dayjs().endOf('month')]);
  const [warehouseId, setWarehouseId] = useState<string>();
  const from = toDateOnly(range[0]) ?? '';
  const to = toDateOnly(range[1]) ?? '';
  const q = useQuery({
    queryKey: ['stockCount', 'reconciliation', from, to, warehouseId],
    queryFn: () => unwrap(api.GET('/api/v1/Stock_Count/Reconciliation', { params: { query: { From: from, To: to, ...(warehouseId ? { Warehouse_ID: warehouseId } : {}) } } })),
  });
  const r = q.data;
  const signed = (n: number | null | undefined) =>
    n ? <span style={{ color: n < 0 ? 'var(--ems-danger)' : 'var(--ems-success)' }}>{formatAmount(n)}</span> : formatAmount(n);
  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Alert type="info" showIcon message={tx.inv.reconciliationHint} />
      <Space wrap>
        <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
        <Select allowClear showSearch filterOption={filterOption} placeholder={tx.inv.warehouse} style={{ width: 220 }} options={warehouses.options} value={warehouseId} onChange={setWarehouseId} />
        <Button onClick={() => void q.refetch()}>{tx.common.reload}</Button>
      </Space>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && (
        <Descriptions size="small" bordered column={3}>
          <Descriptions.Item label={tx.inv.increaseValue}>{formatAmount(r.increaseValue)}</Descriptions.Item>
          <Descriptions.Item label={tx.inv.decreaseValue}>{formatAmount(r.decreaseValue)}</Descriptions.Item>
          <Descriptions.Item label={tx.inv.netValue}><strong>{signed(r.netValue)}</strong></Descriptions.Item>
        </Descriptions>
      )}
      <ClientTable<ReconciliationRow>
        rowKey="stockCountId"
        size="small"
        loading={q.isFetching}
        dataSource={r?.counts ?? []}
        pageSize={20}
        scroll={{ x: 1000 }}
        expandable={{
          expandedRowRender: (row) => (
            <Table<Schemas['StockCountVarianceLineDto']>
              rowKey={(l) => `${l.itemId}:${l.stockLotId ?? ''}`}
              size="small"
              pagination={false}
              dataSource={row.lines}
              columns={[
                { title: tx.inv.item, dataIndex: 'itemCode' },
                { title: tx.pur.lotNumber, dataIndex: 'lotNumber' },
                { title: tx.inv.quantity, dataIndex: 'quantity', align: 'right', render: (n: number, l) => <>{signed(n)} {l.baseUnit}</> },
                { title: tx.inv.unitPrice, dataIndex: 'unitPrice', align: 'right', render: (n: number | null) => (n === null ? <Tag color="orange">{tx.inv.unpriced}</Tag> : formatAmount(n)) },
                { title: tx.inv.value, dataIndex: 'value', align: 'right', render: signed },
              ]}
            />
          ),
        }}
        columns={[
          { title: tx.inv.number, dataIndex: 'number', width: 140 },
          { title: tx.inv.warehouse, dataIndex: 'warehouseCode', width: 120 },
          { title: tx.inv.countDate, dataIndex: 'countDate', width: 120, render: formatDate },
          { title: tx.inv.movement, dataIndex: 'movementNumber', width: 150 },
          { title: tx.inv.postedAt, dataIndex: 'postedAt', width: 150, render: formatDateTime },
          { title: tx.inv.increaseValue, dataIndex: 'increaseValue', align: 'right', render: (n: number) => formatAmount(n) },
          { title: tx.inv.decreaseValue, dataIndex: 'decreaseValue', align: 'right', render: (n: number) => formatAmount(n) },
          { title: tx.inv.netValue, dataIndex: 'netValue', align: 'right', render: signed },
          { title: '', dataIndex: 'hasUnpricedLines', width: 190, render: (b: boolean) => b && <Tag color="orange">{tx.inv.unpriced}</Tag> },
        ]}
      />
    </Space>
  );
}
