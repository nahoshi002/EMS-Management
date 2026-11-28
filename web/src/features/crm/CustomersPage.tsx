import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, Form, Input, Radio, Select, Table } from 'antd';
import { useEffect, useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { ApiError } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { FormModal } from '@/shared/FormModal';
import { filterOption, usePartnerOptions, useUserOptions } from '@/shared/lookups';
import { ListToolbar, useOpenParam } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { CustomerDrawer } from './CustomerDrawer';

type Row = Schemas['CustomerListItemDto'];
type Duplicate = Schemas['DuplicateCandidateDto'];
type CustomerStatus = 'Draft' | 'Active' | 'Inactive' | 'Merged';
const required = [{ required: true, message: vi.common.required }];

interface CreateValues {
  mode: 'existing' | 'new';
  partnerId?: string;
  code?: string;
  name?: string;
  type?: string;
  taxNumber?: string;
  email?: string;
  ownerEmployeeId: string;
  segment?: string;
  confirmDuplicate: boolean;
}

/** API-CRM-01/02, FR-CRM-001: khách hàng trên đối tác có sẵn hoặc mới; cảnh báo trùng (409 kèm danh sách). */
export function CustomersPage() {
  const { can, me } = useAuth();
  const list = useListState();
  const partners = usePartnerOptions();
  const users = useUserOptions();
  const [status, setStatus] = useState<CustomerStatus>();
  const url = useUrlFilters();
  const [createdFrom, setCreatedFrom] = useState(() => url.get('Created_From'));
  const [creating, setCreating] = useState(false);
  const [duplicates, setDuplicates] = useState<Duplicate[]>([]);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  useEffect(() => { if (openId) { setViewing(openId); clearOpen(); } /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [openId]);

  const q = useQuery({
    queryKey: ['customer', 'list', list.query, status, createdFrom],
    queryFn: () => unwrap(api.GET('/api/v1/Customer', {
      params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(createdFrom ? { Created_From: createdFrom } : {}) } },
    })),
  });

  return (
    <Card title={vi.crm.customers}>
      <ViewFilterTag view={createdFrom ? 'This_Month' : undefined} onClear={() => { setCreatedFrom(undefined); url.clear('Created_From'); list.resetPage(); }} />
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Customer" exportParams={{ ...list.query, Status: status, Created_From: createdFrom }}
        onCreate={can(P.customer.create) ? () => { setDuplicates([]); setCreating(true); } : undefined}
        filters={<Select allowClear placeholder={vi.common.status} style={{ width: 160 }} options={statusOptions(['Draft', 'Active', 'Inactive', 'Merged'])}
          value={status} onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <Table<Row> rowKey={(r) => r.customer.id} loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'partnerCode', width: 140 },
          { title: vi.crm.partner, dataIndex: 'partnerName' },
          { title: vi.crm.segment, width: 160, render: (_, r) => r.customer.segment },
          { title: vi.crm.owner, render: (_, r) => r.ownerName ?? users.name(r.customer.ownerUserId) },
          { title: vi.common.status, width: 140, render: (_, r) => <StatusTag status={r.customer.status} /> },
          { title: '', width: 90, render: (_, r) => <Button size="small" onClick={() => setViewing(r.customer.id)}>{vi.common.detail}</Button> },
        ], q.data)} />
      <FormModal<CreateValues>
        open={creating}
        width={720}
        title={`${vi.common.create} ${vi.crm.customers.toLowerCase()}`}
        initialValues={{ mode: 'existing', confirmDuplicate: false, type: 'Customer', ownerEmployeeId: me?.employeeId ?? undefined }}
        extra={duplicates.length > 0 ? (
          <Alert type="warning" showIcon style={{ marginBottom: 12 }} message={vi.crm.duplicateTitle}
            description={duplicates.map((d) => `${d.partnerCode} · ${d.partnerName} (${d.reason})`).join('; ')} />
        ) : undefined}
        onSubmit={async (v) => {
          try {
            const created = await unwrap(api.POST('/api/v1/Customer', {
              body: {
                partnerId: v.mode === 'existing' ? v.partnerId ?? null : null,
                newPartner: v.mode === 'new' ? { code: v.code ?? '', name: v.name ?? '', type: v.type ?? '', taxNumber: v.taxNumber || null, email: v.email || null } : null,
                ownerEmployeeId: v.ownerEmployeeId,
                segment: v.segment || null,
                confirmDuplicate: v.confirmDuplicate,
              },
            }));
            setViewing(created.customer.id);
          } catch (e) {
            // 409 kèm danh sách có thể trùng: hiện để người dùng kiểm tra, chọn "Vẫn tạo" nếu không trùng.
            if (e instanceof ApiError && Array.isArray(e.problem.duplicates)) setDuplicates(e.problem.duplicates as Duplicate[]);
            throw e;
          }
        }}
        invalidate={[['customer']]}
        onClose={() => setCreating(false)}
      >
        {(form) => <CreateFields form={form} partnerOptions={partners.options} showConfirm={duplicates.length > 0} />}
      </FormModal>
      <CustomerDrawer customerId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function CreateFields({ form, partnerOptions, showConfirm }: { form: Parameters<typeof Form.useWatch>[1]; partnerOptions: { value: string; label: string }[]; showConfirm: boolean }) {
  const mode = Form.useWatch('mode', form);
  return (
    <>
      <Form.Item name="mode"><Radio.Group options={[{ value: 'existing', label: vi.crm.existingPartner }, { value: 'new', label: vi.crm.newPartner }]} /></Form.Item>
      {mode === 'new' ? (
        <>
          <Form.Item name="code" label={vi.common.code} rules={required}><Input /></Form.Item>
          <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
          <Form.Item name="type" label={vi.pur.partnerType} rules={required}><Input /></Form.Item>
          <Form.Item name="taxNumber" label={vi.pur.taxNumber}><Input /></Form.Item>
          <Form.Item name="email" label={vi.pur.email} rules={[{ type: 'email' }]}><Input /></Form.Item>
        </>
      ) : (
        <Form.Item name="partnerId" label={vi.crm.partner} rules={required}><Select showSearch filterOption={filterOption} options={partnerOptions} /></Form.Item>
      )}
      <Form.Item name="ownerEmployeeId" label={vi.crm.owner} rules={required} extra={vi.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
      <Form.Item name="segment" label={vi.crm.segment}><Input /></Form.Item>
      {showConfirm && <Form.Item name="confirmDuplicate" valuePropName="checked"><Checkbox>{vi.crm.confirmDuplicate}</Checkbox></Form.Item>}
    </>
  );
}
