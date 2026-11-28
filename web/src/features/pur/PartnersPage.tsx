import { ReloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Button, Card, Form, Input, Select, Space, Table, Tabs } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { FormModal } from '@/shared/FormModal';
import { ConfirmButton, ExportButton, ListToolbar } from '@/shared/PageParts';
import { DocumentSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { ClientTable } from '@/shared/ClientTable';

type Partner = Schemas['PartnerDto'];
type Values = Schemas['SavePartnerRequest'];
type SupplierView = Schemas['SupplierViewDto'];
const required = [{ required: true, message: vi.common.required }];

/** Đối tác dùng chung (GĐ 1 – PUR) và vai trò nhà cung cấp, đánh giá FR-PUR-007. */
export function PartnersPage() {
  return (
    <Card title={vi.pur.partners}>
      <Tabs items={[
        { key: 'partners', label: vi.pur.partners, children: <PartnersTab /> },
        { key: 'suppliers', label: vi.pur.suppliers, children: <SuppliersTab /> },
      ]} />
    </Card>
  );
}

function PartnersTab() {
  const { can } = useAuth();
  const canManage = can(P.partner.manage);
  const list = useListState();
  const [status, setStatus] = useState<'Active' | 'Inactive'>();
  const [editing, setEditing] = useState<Partner | null | undefined>(undefined);
  const q = useQuery({
    queryKey: ['partner', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Partner', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });
  const toggle = useApiMutation(
    (p: Partner) =>
      p.status === 'Active'
        ? unwrap(api.POST('/api/v1/Partner/{id}/Deactivate', { params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion) }))
        : unwrap(api.POST('/api/v1/Partner/{id}/Activate', { params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion) })),
    { invalidate: [['partner']] },
  );
  const suppliers = useQuery({ queryKey: ['supplier', 'list', undefined], queryFn: () => unwrap(api.GET('/api/v1/Supplier', { params: { query: {} } })), enabled: can(P.supplier.read) });
  const supplierPartnerIds = new Set((suppliers.data ?? []).map((s) => s.supplier.partnerId));
  const makeSupplier = useApiMutation((p: Partner) => unwrap(api.POST('/api/v1/Supplier', { body: { partnerId: p.id } })), { invalidate: [['supplier']] });

  return (
    <>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Partner" exportParams={{ ...list.query, Status: status }}
        onCreate={canManage ? () => setEditing(null) : undefined}
        filters={<Select allowClear placeholder={vi.common.status} style={{ width: 160 }} options={statusOptions(['Active', 'Inactive'])} value={status}
          onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <Table<Partner>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 130 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.pur.partnerType, dataIndex: 'type', width: 130 },
          { title: vi.pur.taxNumber, dataIndex: 'taxNumber', width: 140 },
          { title: vi.pur.email, dataIndex: 'email' },
          { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions,
            width: 330,
            render: (_, p) => canManage && (
              <Space wrap>
                <Button size="small" onClick={() => setEditing(p)}>{vi.common.edit}</Button>
                <ConfirmButton title={`${p.status === 'Active' ? vi.common.deactivate : vi.common.activate} ${p.code}?`} danger={p.status === 'Active'} onConfirm={() => toggle.mutate(p)}>
                  {p.status === 'Active' ? vi.common.deactivate : vi.common.activate}
                </ConfirmButton>
                {can(P.supplier.manage) && p.status === 'Active' && !supplierPartnerIds.has(p.id) && (
                  <ConfirmButton title={`${vi.pur.makeSupplier}?`} onConfirm={() => makeSupplier.mutate(p)}>{vi.pur.makeSupplier}</ConfirmButton>
                )}
              </Space>
            ),
          },
        ], q.data)}
      />
      <EntityFormModal<Partner, Values>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.pur.partners.toLowerCase()}`}
        entity={editing}
        toValues={(p) => ({ code: p.code, name: p.name, type: p.type, taxNumber: p.taxNumber, email: p.email })}
        create={(v) => unwrap(api.POST('/api/v1/Partner', { body: { ...v, taxNumber: v.taxNumber || null, email: v.email || null } }))}
        update={(p, v, rv) => unwrap(api.PATCH('/api/v1/Partner/{id}', { params: { path: { id: p.id } }, body: { ...v, taxNumber: v.taxNumber || null, email: v.email || null }, headers: ifMatch(rv) }))}
        reload={(id) => unwrap(api.GET('/api/v1/Partner/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'name', label: vi.common.name },
          { name: 'type', label: vi.pur.partnerType },
          { name: 'taxNumber', label: vi.pur.taxNumber },
          { name: 'email', label: vi.pur.email },
        ]}
        invalidate={[['partner']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Form.Item name="code" label={vi.common.code} rules={required}><Input disabled={!!editing} /></Form.Item>
            <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
            <Form.Item name="type" label={vi.pur.partnerType} rules={required} extra={vi.shared.configuredHint}><Input /></Form.Item>
            <Form.Item name="taxNumber" label={vi.pur.taxNumber}><Input /></Form.Item>
            <Form.Item name="email" label={vi.pur.email} rules={[{ type: 'email' }]}><Input /></Form.Item>
          </>
        )}
      </EntityFormModal>
    </>
  );
}

function SuppliersTab() {
  const { can } = useAuth();
  const canManage = can(P.supplier.manage);
  const [status, setStatus] = useState<'Active' | 'Inactive'>();
  const [evaluating, setEvaluating] = useState<SupplierView | null>(null);
  const q = useQuery({
    queryKey: ['supplier', 'list', status],
    queryFn: () => unwrap(api.GET('/api/v1/Supplier', { params: { query: status ? { Status: status } : {} } })),
  });
  const toggle = useApiMutation(
    (s: SupplierView) =>
      s.supplier.status === 'Active'
        ? unwrap(api.POST('/api/v1/Supplier/{id}/Deactivate', { params: { path: { id: s.supplier.id } }, headers: ifMatch(s.supplier.rowVersion) }))
        : unwrap(api.POST('/api/v1/Supplier/{id}/Activate', { params: { path: { id: s.supplier.id } }, headers: ifMatch(s.supplier.rowVersion) })),
    { invalidate: [['supplier']] },
  );
  return (
    <>
      <Space style={{ marginBottom: 12 }}>
        <Select allowClear placeholder={vi.common.status} style={{ width: 160 }} options={statusOptions(['Active', 'Inactive'])} value={status} onChange={setStatus} />
        <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{vi.common.reload}</Button>
        <ExportButton type="Supplier" params={{ Status: status }} />
      </Space>
      <ClientTable<SupplierView>
        rowKey={(s) => s.supplier.id}
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={20}
        columns={[
          { title: vi.common.code, dataIndex: 'partnerCode', width: 130 },
          { title: vi.common.name, dataIndex: 'partnerName' },
          { title: vi.pur.rating, render: (_, s) => s.supplier.rating },
          { title: vi.common.status, width: 140, render: (_, s) => <StatusTag status={s.supplier.status} /> },
          {
            title: vi.common.actions,
            width: 240,
            render: (_, s) => canManage && (
              <Space>
                <Button size="small" onClick={() => setEvaluating(s)}>{vi.pur.evaluate}</Button>
                <ConfirmButton title={`${s.supplier.status === 'Active' ? vi.common.deactivate : vi.common.activate}?`} danger={s.supplier.status === 'Active'} onConfirm={() => toggle.mutate(s)}>
                  {s.supplier.status === 'Active' ? vi.common.deactivate : vi.common.activate}
                </ConfirmButton>
              </Space>
            ),
          },
        ]}
      />
      <FormModal<Schemas['EvaluateSupplierRequest']>
        open={evaluating !== null}
        title={`${vi.pur.evaluate} · ${evaluating?.partnerName ?? ''}`}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Supplier/{id}/Evaluate', { params: { path: { id: evaluating!.supplier.id } }, body: v, headers: ifMatch(evaluating!.supplier.rowVersion) }))
        }
        invalidate={[['supplier']]}
        onClose={() => setEvaluating(null)}
      >
        <Form.Item name="rating" label={vi.pur.rating} rules={required}><Input /></Form.Item>
        <Form.Item name="period" label={vi.pur.period} rules={required} extra={vi.labels.viDu2026}><Input /></Form.Item>
        <Form.Item name="evidenceDocumentId" label={vi.pur.evidence} rules={required}><DocumentSelect /></Form.Item>
      </FormModal>
    </>
  );
}
