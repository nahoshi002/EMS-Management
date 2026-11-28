import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, DatePicker, Drawer, Form, Input, InputNumber, Select, Space, Table, Tabs, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useDepartmentOptions, useItemOptions, useWarehouseOptions } from '@/shared/lookups';
import { ConfirmButton, ExportButton, ListToolbar } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { useUrlFilters } from '@/shared/urlFilters';

type Item = Schemas['ItemDto'];
type ItemValues = Schemas['SaveItemRequest'];
type Warehouse = Schemas['WarehouseDto'];
type Lot = Schemas['StockLotDto'];
const required = [{ required: true, message: vi.common.required }];
const trackingOptions = Object.entries(vi.inv.trackingTypes).map(([value, label]) => ({ value, label }));

/** FR-INV-001/004: vật tư, đơn vị cơ sở, cách theo dõi, quy đổi đơn vị, lô/sê-ri và chất lượng lô. */
export function ItemsPage() {
  const { can } = useAuth();
  const canManage = can(P.item.manage);
  const list = useListState();
  const [status, setStatus] = useState<'Active' | 'Inactive'>();
  const [editing, setEditing] = useState<Item | null | undefined>(undefined);
  const [viewing, setViewing] = useState<string | null>(null);
  const q = useQuery({
    queryKey: ['item', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Item', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });
  const toggle = useApiMutation(
    (i: Item) =>
      i.status === 'Active'
        ? unwrap(api.POST('/api/v1/Item/{id}/Deactivate', { params: { path: { id: i.id } }, headers: ifMatch(i.rowVersion) }))
        : unwrap(api.POST('/api/v1/Item/{id}/Activate', { params: { path: { id: i.id } }, headers: ifMatch(i.rowVersion) })),
    { invalidate: [['item']] },
  );
  return (
    <Card title={vi.inv.items}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Item" exportParams={{ ...list.query, Status: status }}
        onCreate={canManage ? () => setEditing(null) : undefined}
        filters={<Select allowClear placeholder={vi.common.status} style={{ width: 160 }} options={statusOptions(['Active', 'Inactive'])} value={status}
          onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <Table<Item>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 140 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.inv.baseUnit, dataIndex: 'baseUnit', width: 110 },
          { title: vi.inv.tracking, dataIndex: 'trackingType', width: 110, render: (t: string) => vi.inv.trackingTypes[t] ?? t },
          { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions,
            width: 260,
            render: (_, i) => (
              <Space>
                <Button size="small" onClick={() => setViewing(i.id)}>{vi.common.detail}</Button>
                {canManage && <Button size="small" onClick={() => setEditing(i)}>{vi.common.edit}</Button>}
                {canManage && (
                  <ConfirmButton title={`${i.status === 'Active' ? vi.common.deactivate : vi.common.activate} ${i.code}?`} danger={i.status === 'Active'} onConfirm={() => toggle.mutate(i)}>
                    {i.status === 'Active' ? vi.common.deactivate : vi.common.activate}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ], q.data)}
      />
      <EntityFormModal<Item, ItemValues>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.inv.items.toLowerCase()}`}
        entity={editing}
        defaults={{ trackingType: 'Quantity' }}
        toValues={(i) => ({ code: i.code, name: i.name, baseUnit: i.baseUnit, trackingType: i.trackingType })}
        create={(v) => unwrap(api.POST('/api/v1/Item', { body: v }))}
        update={(i, v, rv) => unwrap(api.PATCH('/api/v1/Item/{id}', { params: { path: { id: i.id } }, body: v, headers: ifMatch(rv) }))}
        reload={async (id) => (await unwrap(api.GET('/api/v1/Item/{id}', { params: { path: { id } } }))).item}
        compare={[
          { name: 'name', label: vi.common.name },
          { name: 'baseUnit', label: vi.inv.baseUnit },
          { name: 'trackingType', label: vi.inv.tracking },
        ]}
        invalidate={[['item']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            {editing && <Alert type="info" showIcon message={vi.inv.inUseHint} style={{ marginBottom: 12 }} />}
            <Form.Item name="code" label={vi.common.code} rules={required}><Input disabled={!!editing} /></Form.Item>
            <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
            <Space>
              <Form.Item name="baseUnit" label={vi.inv.baseUnit} rules={required}><Input style={{ width: 140 }} /></Form.Item>
              <Form.Item name="trackingType" label={vi.inv.tracking} rules={required}><Select options={trackingOptions} style={{ width: 160 }} /></Form.Item>
            </Space>
          </>
        )}
      </EntityFormModal>
      <ItemDrawer itemId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function ItemDrawer({ itemId, onClose }: { itemId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const [adding, setAdding] = useState(false);
  const [ending, setEnding] = useState<Schemas['ItemUnitConversionDto'] | null>(null);
  const [qualityOf, setQualityOf] = useState<Lot | null>(null);
  const key = ['item', 'detail', itemId];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Item/{id}', { params: { path: { id: itemId! } } })), enabled: itemId !== null });
  const lots = useQuery({ queryKey: ['item', 'lots', itemId], queryFn: () => unwrap(api.GET('/api/v1/Item/{id}/Stock_Lot', { params: { path: { id: itemId! } } })), enabled: itemId !== null });
  const d = q.data;
  return (
    <Drawer open={itemId !== null} onClose={onClose} width={900} destroyOnHidden title={d ? `${d.item.code} · ${d.item.name}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {d && (
        <Tabs
          items={[
            {
              key: 'conv',
              label: vi.inv.conversions,
              children: (
                <>
                  {can(P.item.manage) && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setAdding(true)}>{vi.inv.addConversion}</Button>}
                  <Table rowKey="id" size="small" dataSource={d.conversions} pagination={false}
                    columns={[
                      { title: vi.inv.unit, dataIndex: 'unit' },
                      { title: vi.inv.factor, dataIndex: 'factor', render: (n: number) => `1 = ${formatAmount(n)} ${d.item.baseUnit}` },
                      { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 120, render: formatDate },
                      { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', width: 120, render: formatDate },
                      { title: '', width: 110, render: (_, c) => can(P.item.manage) && !c.effectiveTo && <Button size="small" onClick={() => setEnding(c)}>{vi.inv.endConversion}</Button> },
                    ]} />
                </>
              ),
            },
            {
              key: 'lots',
              label: vi.inv.lots,
              children: (
                <Table<Lot> rowKey="id" size="small" loading={lots.isFetching} dataSource={lots.data ?? []} pagination={false}
                  columns={[
                    { title: vi.pur.lotNumber, dataIndex: 'number' },
                    { title: vi.inv.expiry, dataIndex: 'expiryDate', width: 120, render: formatDate },
                    { title: vi.inv.quality, dataIndex: 'qualityStatus', width: 130, render: (s: string) => <StatusTag status={s} /> },
                    { title: '', width: 130, render: (_, l) => can(P.stockLot.quality) && <Button size="small" onClick={() => setQualityOf(l)}>{vi.inv.setQuality}</Button> },
                  ]} />
              ),
            },
          ]}
        />
      )}
      {d && (
        <>
          <FormModal<{ unit: string; factor: number; effectiveFrom: Dayjs }>
            open={adding}
            title={vi.inv.addConversion}
            initialValues={{ effectiveFrom: dayjs() }}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Item/{id}/Unit_Conversion', { params: { path: { id: d.item.id } }, body: { unit: v.unit, factor: v.factor, effectiveFrom: toDateOnly(v.effectiveFrom) ?? '' } }))}
            invalidate={[key]}
            onClose={() => setAdding(false)}
          >
            <Space>
              <Form.Item name="unit" label={vi.inv.unit} rules={required}><Input style={{ width: 120 }} /></Form.Item>
              <Form.Item name="factor" label={vi.inv.factor} rules={required}><InputNumber min={0.000001} style={{ width: 160 }} /></Form.Item>
              <Form.Item name="effectiveFrom" label={vi.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            </Space>
          </FormModal>
          <FormModal<{ lastDay: Dayjs }>
            open={ending !== null}
            title={`${vi.inv.endConversion} ${ending?.unit ?? ''}`}
            initialValues={{ lastDay: dayjs() }}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Item_Unit_Conversion/{id}/End', { params: { path: { id: ending!.id } }, body: { lastDay: toDateOnly(v.lastDay) ?? '' }, headers: ifMatch(ending!.rowVersion) }))}
            invalidate={[key]}
            onClose={() => setEnding(null)}
          >
            <Form.Item name="lastDay" label={vi.inv.lastDay} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          </FormModal>
          <FormModal<{ qualityStatus: string; reason: string }>
            open={qualityOf !== null}
            title={`${vi.inv.setQuality} · ${qualityOf?.number ?? ''}`}
            initialValues={{ qualityStatus: qualityOf?.qualityStatus }}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Stock_Lot/{id}/Quality', { params: { path: { id: qualityOf!.id } }, body: v, headers: ifMatch(qualityOf!.rowVersion) }))}
            invalidate={[['item', 'lots', itemId], ['stock']]}
            onClose={() => setQualityOf(null)}
          >
            <Form.Item name="qualityStatus" label={vi.inv.quality} rules={required}><Select options={statusOptions(['Available', 'Quarantine', 'Rejected'])} /></Form.Item>
            <Form.Item name="reason" label={vi.shared.reason} rules={[{ required: true, whitespace: true, message: vi.common.required }]}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
        </>
      )}
    </Drawer>
  );
}

/** FR-INV-002: kho thuộc đơn vị quản lý; ngừng dùng khi hết tồn và giữ chỗ. */
export function WarehousesPage() {
  const { can } = useAuth();
  const canManage = can(P.warehouse.manage);
  const list = useListState();
  const departments = useDepartmentOptions();
  const [editing, setEditing] = useState<Warehouse | null | undefined>(undefined);
  const q = useQuery({ queryKey: ['warehouse', 'list', list.query], queryFn: () => unwrap(api.GET('/api/v1/Warehouse', { params: { query: list.query } })) });
  const toggle = useApiMutation(
    (w: Warehouse) =>
      w.status === 'Active'
        ? unwrap(api.POST('/api/v1/Warehouse/{id}/Deactivate', { params: { path: { id: w.id } }, headers: ifMatch(w.rowVersion) }))
        : unwrap(api.POST('/api/v1/Warehouse/{id}/Activate', { params: { path: { id: w.id } }, headers: ifMatch(w.rowVersion) })),
    { invalidate: [['warehouse']] },
  );
  return (
    <Card title={vi.inv.warehouses}>
      <ListToolbar list={list} fields={q.data?.fields} onSearch={list.setSearch} onReload={() => void q.refetch()} exportType="Warehouse" exportParams={list.query}
        onCreate={canManage ? () => setEditing(null) : undefined} />
      <Table<Warehouse>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 140 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.inv.department, dataIndex: 'departmentId', render: (id: string) => departments.name(id) },
          { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          {
            title: '',
            width: 220,
            render: (_, w) => canManage && (
              <Space>
                <Button size="small" onClick={() => setEditing(w)}>{vi.common.edit}</Button>
                <ConfirmButton title={`${w.status === 'Active' ? vi.common.deactivate : vi.common.activate} ${w.code}?`} danger={w.status === 'Active'} onConfirm={() => toggle.mutate(w)}>
                  {w.status === 'Active' ? vi.common.deactivate : vi.common.activate}
                </ConfirmButton>
              </Space>
            ),
          },
        ], q.data)}
      />
      <EntityFormModal<Warehouse, Schemas['SaveWarehouseRequest']>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.inv.warehouses.toLowerCase()}`}
        entity={editing}
        toValues={(w) => ({ departmentId: w.departmentId, code: w.code, name: w.name })}
        create={(v) => unwrap(api.POST('/api/v1/Warehouse', { body: v }))}
        update={(w, v, rv) => unwrap(api.PATCH('/api/v1/Warehouse/{id}', { params: { path: { id: w.id } }, body: v, headers: ifMatch(rv) }))}
        reload={(id) => unwrap(api.GET('/api/v1/Warehouse/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'name', label: vi.common.name },
          { name: 'departmentId', label: vi.inv.department, format: (v) => departments.name(v as string) },
        ]}
        invalidate={[['warehouse']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Form.Item name="code" label={vi.common.code} rules={required}><Input disabled={!!editing} /></Form.Item>
            <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
            <Form.Item name="departmentId" label={vi.inv.department} rules={required}><Select showSearch filterOption={filterOption} options={departments.options} /></Form.Item>
          </>
        )}
      </EntityFormModal>
    </Card>
  );
}

/** FR-INV-005/007: tồn vật lý, giữ chỗ, không dùng được, khả dụng; cảnh báo và ngưỡng. */
export function StockPage() {
  const { can } = useAuth();
  const warehouses = useWarehouseOptions();
  const items = useItemOptions();
  const [warehouseId, setWarehouseId] = useState<string>();
  const [itemId, setItemId] = useState<string>();
  const [refDate, setRefDate] = useState<Dayjs>(dayjs());
  const [setting, setSetting] = useState(false);
  const url = useUrlFilters();
  // Thẻ trang chủ INV.Stock_Alerts đếm cảnh báo của mọi kho → mở tab cảnh báo với "Tất cả kho".
  const [allAlerts, setAllAlerts] = useState(() => url.get('tab') === 'alerts');
  const balance = useQuery({
    queryKey: ['stock', 'balance', warehouseId, itemId],
    queryFn: () => unwrap(api.GET('/api/v1/Stock_Balance', { params: { query: { Warehouse_ID: warehouseId!, ...(itemId ? { Item_ID: itemId } : {}) } } })),
    enabled: !!warehouseId,
  });
  // Tồn kho xem theo từng kho (API yêu cầu Warehouse_ID) – mặc định kho đầu tiên trong phạm vi.
  useEffect(() => {
    if (!warehouseId && warehouses.options.length > 0) setWarehouseId(warehouses.options[0].value);
  }, [warehouseId, warehouses.options]);
  const alerts = useQuery({
    queryKey: ['stock', 'alerts', allAlerts ? null : warehouseId, toDateOnly(refDate)],
    queryFn: () => unwrap(api.GET('/api/v1/Stock_Balance/Alerts', {
      params: { query: { Reference_Date: toDateOnly(refDate) ?? '', ...(allAlerts ? {} : { Warehouse_ID: warehouseId! }) } },
    })),
    enabled: allAlerts || !!warehouseId,
  });
  const settings = useQuery({
    queryKey: ['stock', 'settings', warehouseId, itemId],
    queryFn: () => unwrap(api.GET('/api/v1/Item_Warehouse_Setting', { params: { query: { Warehouse_ID: warehouseId!, ...(itemId ? { Item_ID: itemId } : {}) } } })),
    enabled: !!warehouseId,
  });
  const q = (n: number) => formatAmount(n);
  return (
    <Card title={vi.inv.stock}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Select showSearch filterOption={filterOption} placeholder={vi.inv.warehouse} style={{ width: 240 }} options={warehouses.options} value={warehouseId} onChange={setWarehouseId} />
          <Select allowClear showSearch filterOption={filterOption} placeholder={vi.inv.item} style={{ width: 260 }} options={items.options} value={itemId} onChange={setItemId} />
        </div>
        <div className="ems-toolbar-actions">
          {warehouseId && <ExportButton type="Stock_Balance" params={{ Warehouse_ID: warehouseId, Item_ID: itemId }} />}
        </div>
      </div>
      <Tabs
        defaultActiveKey={url.get('tab') ?? 'balance'}
        items={[
          {
            key: 'balance',
            label: vi.inv.stock,
            children: (
              <Table
                rowKey={(r) => `${r.warehouseId}-${r.itemId}`}
                size="small"
                loading={balance.isFetching}
                dataSource={balance.data ?? []}
                pagination={{ pageSize: 50, hideOnSinglePage: true }}
                expandable={{
                  rowExpandable: (r) => r.lots.length > 0,
                  expandedRowRender: (r) => (
                    <Table rowKey={(l) => l.stockLotId ?? 'none'} size="small" dataSource={r.lots} pagination={false}
                      columns={[
                        { title: vi.pur.lotNumber, dataIndex: 'lotNumber' },
                        { title: vi.inv.expiry, dataIndex: 'expiryDate', render: formatDate },
                        { title: vi.inv.quality, dataIndex: 'qualityStatus', render: (s: string | null) => <StatusTag status={s} /> },
                        { title: vi.inv.physical, dataIndex: 'physicalQuantity', align: 'right', render: q },
                        { title: vi.inv.reserved, dataIndex: 'reservedQuantity', align: 'right', render: q },
                        { title: vi.inv.issueOrder, dataIndex: 'issueOrder', align: 'right' },
                        { title: '', dataIndex: 'usable', render: (u: boolean) => (u ? '' : <Tag color="red">{vi.inv.unusable}</Tag>) },
                      ]} />
                  ),
                }}
                columns={[
                  { title: vi.inv.warehouse, dataIndex: 'warehouseId', render: (id: string) => warehouses.name(id) },
                  { title: vi.inv.item, dataIndex: 'itemCode' },
                  { title: vi.inv.baseUnit, dataIndex: 'baseUnit', width: 90 },
                  { title: vi.inv.physical, dataIndex: 'physicalQuantity', align: 'right', render: q },
                  { title: vi.inv.unusable, dataIndex: 'unusableQuantity', align: 'right', render: q },
                  { title: vi.inv.reserved, dataIndex: 'reservedQuantity', align: 'right', render: q },
                  { title: vi.inv.available, dataIndex: 'availableQuantity', align: 'right', render: (n: number) => <strong>{q(n)}</strong> },
                ]}
              />
            ),
          },
          {
            key: 'alerts',
            label: `${vi.inv.alerts} (${alerts.data?.alerts.length ?? 0})`,
            children: (
              <>
                {!warehouseId && !allAlerts && <Alert type="info" showIcon message={vi.inv.warehouse + ': ' + vi.common.required} style={{ marginBottom: 12 }} />}
                <Space style={{ marginBottom: 12 }}>
                  <Checkbox checked={allAlerts} onChange={(e) => setAllAlerts(e.target.checked)}>{vi.inv.allWarehouses}</Checkbox>
                  {vi.inv.referenceDate}<DatePicker format="DD/MM/YYYY" value={refDate} allowClear={false} onChange={(d) => d && setRefDate(d)} /></Space>
                <Table rowKey={(a, i) => `${a.kind}-${a.itemId}-${a.stockLotId ?? ''}-${i}`} size="small" loading={alerts.isFetching} dataSource={alerts.data?.alerts ?? []} pagination={{ pageSize: 50, hideOnSinglePage: true }}
                  columns={[
                    { title: vi.shared.type, dataIndex: 'kind', width: 140, render: (k: string) => <Tag color="orange">{vi.home.dashboard.points[k] ?? k}</Tag> },
                    { title: vi.inv.warehouse, dataIndex: 'warehouseId', render: (id: string) => warehouses.name(id) },
                    { title: vi.inv.item, dataIndex: 'itemCode' },
                    { title: vi.pur.lotNumber, dataIndex: 'lotNumber' },
                    { title: vi.inv.quantity, dataIndex: 'quantity', align: 'right', render: q },
                    { title: vi.shared.note, dataIndex: 'detail' },
                  ]} />
              </>
            ),
          },
          {
            key: 'settings',
            label: vi.inv.settings,
            children: (
              <>
                {can(P.item.manage) && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setSetting(true)}>{vi.inv.settings}</Button>}
                <Table rowKey="id" size="small" loading={settings.isFetching} dataSource={settings.data ?? []} pagination={false}
                  columns={[
                    { title: vi.inv.warehouse, dataIndex: 'warehouseId', render: (id: string) => warehouses.name(id) },
                    { title: vi.inv.item, dataIndex: 'itemId', render: (id: string) => items.name(id) },
                    { title: vi.inv.minQuantity, dataIndex: 'minQuantity', align: 'right' },
                    { title: vi.inv.nearExpiryDays, dataIndex: 'nearExpiryDays', align: 'right' },
                    { title: vi.inv.slowMovingDays, dataIndex: 'slowMovingDays', align: 'right' },
                  ]} />
              </>
            ),
          },
        ]}
      />
      <FormModal<Schemas['SaveItemWarehouseSettingRequest']>
        open={setting}
        title={vi.inv.settings}
        initialValues={{ warehouseId, itemId }}
        extra={<Alert type="info" showIcon message={vi.inv.settingsHint} style={{ marginBottom: 12 }} />}
        onSubmit={(v) =>
          unwrap(api.PUT('/api/v1/Item_Warehouse_Setting', {
            body: { itemId: v.itemId, warehouseId: v.warehouseId, minQuantity: v.minQuantity ?? null, nearExpiryDays: v.nearExpiryDays ?? null, slowMovingDays: v.slowMovingDays ?? null },
          }))
        }
        invalidate={[['stock']]}
        onClose={() => setSetting(false)}
      >
        <Form.Item name="warehouseId" label={vi.inv.warehouse} rules={required}><Select showSearch filterOption={filterOption} options={warehouses.options} /></Form.Item>
        <Form.Item name="itemId" label={vi.inv.item} rules={required}><Select showSearch filterOption={filterOption} options={items.options} /></Form.Item>
        <Space>
          <Form.Item name="minQuantity" label={vi.inv.minQuantity}><InputNumber min={0} /></Form.Item>
          <Form.Item name="nearExpiryDays" label={vi.inv.nearExpiryDays}><InputNumber min={0} precision={0} /></Form.Item>
          <Form.Item name="slowMovingDays" label={vi.inv.slowMovingDays}><InputNumber min={0} precision={0} /></Form.Item>
        </Space>
      </FormModal>
    </Card>
  );
}

