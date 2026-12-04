import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Checkbox, Descriptions, Drawer, Form, Input, Select, Space, Tabs } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useCustomerOptions, useEmployeeOptions, useUserOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { CareTasksTab, InteractionsTab, OpportunitiesTab } from './CustomerTabs';
import { PortalAccountsTab } from './PortalAccountsTab';
import { ContactCareDrawer, CustomerMessagesTab } from './CareChannels';
import { WorkflowProgressLine } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Contact = Schemas['ContactDto'];
type Modal = 'edit' | 'activate' | 'deactivate' | 'merge' | null;
const customerValues = (x: Schemas['CustomerDetailDto']) => ({ ownerEmployeeId: x.ownerEmployeeId ?? undefined, segment: x.customer.segment });

/** UI-CRM-01, FR-CRM-001..004: hồ sơ khách hàng, người liên hệ, tương tác, cơ hội, lịch chăm sóc, hợp đồng/công nợ. */
export function CustomerDrawer({ customerId, onClose }: { customerId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const users = useUserOptions();
  const customers = useCustomerOptions();
  const employees = useEmployeeOptions();
  const [modal, setModal] = useState<Modal>(null);
  const q = useQuery({
    queryKey: ['customer', 'detail', customerId],
    queryFn: () => unwrap(api.GET('/api/v1/Customer/{id}', { params: { path: { id: customerId! } } })),
    enabled: customerId !== null,
  });
  const d = q.data;
  const c = d?.customer;
  const tag = c ? ifMatch(c.rowVersion) : undefined;
  const submit = useApiMutation(
    () => unwrap(api.POST('/api/v1/Customer/{id}/Submit', { params: { path: { id: c!.id } }, headers: tag })),
    { invalidate: [['customer'], ['approval']], success: tx.common.submitted },
  );
  const update = can(P.customer.update);
  const close = () => setModal(null);
  const reasonCall = (path: '/api/v1/Customer/{id}/Activate' | '/api/v1/Customer/{id}/Deactivate') => (reason: string) =>
    unwrap(api.POST(path, { params: { path: { id: c!.id } }, body: { reason }, headers: tag }));

  return (
    <Drawer open={customerId !== null} onClose={onClose} width={1000} destroyOnHidden title={d ? `${d.partner.code} · ${d.partner.name}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {c && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={tx.common.status}><StatusTag status={c.status} /></Descriptions.Item>
            <Descriptions.Item label={tx.crm.owner}>{d.ownerName ?? users.name(c.ownerUserId)}</Descriptions.Item>
            <Descriptions.Item label={tx.crm.segment}>{c.segment}</Descriptions.Item>
            <Descriptions.Item label={tx.pur.taxNumber}>{d.partner.taxNumber}</Descriptions.Item>
            <Descriptions.Item label={tx.pur.email}>{d.partner.email}</Descriptions.Item>
            <Descriptions.Item label={tx.crm.opportunities}>{d.openOpportunities} · {tx.crm.careTasks}: {d.openCareTasks}</Descriptions.Item>
          </Descriptions>
          <WorkflowProgressLine resourceType="Customer" resourceId={c.id} />
          <Space wrap>
            {update && c.status !== 'Merged' && <Button size="small" onClick={() => setModal('edit')}>{tx.common.edit}</Button>}
            {can(P.customer.submit) && c.status === 'Draft' && <SubmitButton resourceType="Customer" onConfirm={() => submit.mutate()} />}
            {update && c.status === 'Active' && <Button size="small" danger onClick={() => setModal('deactivate')}>{tx.common.deactivate}</Button>}
            {update && c.status === 'Inactive' && <Button size="small" onClick={() => setModal('activate')}>{tx.common.activate}</Button>}
            {can(P.customer.merge) && c.status === 'Active' && <Button size="small" onClick={() => setModal('merge')}>{tx.crm.merge}</Button>}
          </Space>
          <Tabs items={[
            { key: 'contacts', label: `${tx.crm.contacts} (${d.contacts.length})`, children: <ContactsTab customerId={c.id} contacts={d.contacts} /> },
            { key: 'interactions', label: tx.crm.interactions, children: <InteractionsTab customerId={c.id} contacts={d.contacts} /> },
            { key: 'opportunities', label: tx.crm.opportunities, children: <OpportunitiesTab customerId={c.id} /> },
            { key: 'care', label: tx.crm.careTasks, children: <CareTasksTab customerId={c.id} /> },
            { key: 'messages', label: tx.crm.care.messages, children: <CustomerMessagesTab customerId={c.id} contacts={d.contacts} /> },
            ...(can(P.portalAccount.manage)
              ? [{ key: 'portal', label: tx.portal.accounts, children: <PortalAccountsTab customerId={c.id} contacts={d.contacts} active={c.status === 'Active'} /> }]
              : []),
            {
              key: 'contracts', label: tx.crm.contracts, children: (
                <ClientTable rowKey="documentId" size="small" dataSource={d.contracts} columns={[
                  { title: tx.common.code, dataIndex: 'code', width: 140 },
                  { title: tx.common.name, dataIndex: 'name' },
                  { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
                  { title: tx.labels.hieuLuc, render: (_, r) => `${formatDate(r.currentEffectiveFrom)} – ${formatDate(r.currentEffectiveTo)}` },
                ]} />
              ),
            },
            {
              key: 'receivables', label: tx.crm.receivables, children: d.receivables === null
                ? <Alert type="info" showIcon message={tx.labels.khongCoQuyenXemCongNo} />
                : (
                  <ClientTable rowKey="debtId" size="small" dataSource={d.receivables} columns={[
                    { title: tx.labels.nguon, dataIndex: 'sourceType', width: 140 },
                    { title: tx.labels.soTien, render: (_, r) => formatAmount(r.amount, r.currencyCode) },
                    { title: tx.labels.conLai, render: (_, r) => formatAmount(r.balance, r.currencyCode) },
                    { title: tx.crm.dueAt, dataIndex: 'dueDate', width: 120, render: formatDate },
                    { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
                  ]} />
                ),
            },
          ]} />
          <FormModal<Schemas['UpdateCustomerRequest']> open={modal === 'edit'} title={tx.common.edit}
            initialValues={customerValues(d)}
            versioned={{
              rowVersion: c.rowVersion,
              reload: async () => {
                const x = await unwrap(api.GET('/api/v1/Customer/{id}', { params: { path: { id: c.id } } }));
                return { values: customerValues(x), rowVersion: x.customer.rowVersion };
              },
              compare: [
                { name: 'ownerEmployeeId', label: tx.crm.owner, format: (v) => employees.name(v as string | null) || '—' },
                { name: 'segment', label: tx.crm.segment },
              ],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Customer/{id}', { params: { path: { id: c.id } }, body: { ownerEmployeeId: v.ownerEmployeeId, segment: v.segment || null }, headers: ifMatch(rv ?? c.rowVersion) }))}
            invalidate={[['customer']]} onClose={close}>
            <Form.Item name="ownerEmployeeId" label={tx.crm.owner} rules={required} extra={tx.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
            <Form.Item name="segment" label={tx.crm.segment}><Input /></Form.Item>
          </FormModal>
          <ReasonModal open={modal === 'deactivate'} title={tx.common.deactivate} onSubmit={reasonCall('/api/v1/Customer/{id}/Deactivate')} invalidate={[['customer']]} onClose={close} />
          <ReasonModal open={modal === 'activate'} title={tx.common.activate} onSubmit={reasonCall('/api/v1/Customer/{id}/Activate')} invalidate={[['customer']]} onClose={close} />
          <FormModal<Schemas['MergeCustomerRequest']> open={modal === 'merge'} title={tx.crm.merge}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Customer/{id}/Merge', { params: { path: { id: c.id } }, body: v, headers: tag }))}
            invalidate={[['customer']]} onClose={close}>
            <Form.Item name="mergedCustomerId" label={tx.crm.mergedCustomer} rules={required}>
              <Select showSearch filterOption={filterOption} options={customers.options.filter((o) => o.value !== c.id)} />
            </Form.Item>
            <Form.Item name="reason" label={tx.shared.reason} rules={required}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}

function ContactsTab({ customerId, contacts }: { customerId: string; contacts: Contact[] }) {
  const { can } = useAuth();
  const [editing, setEditing] = useState<Contact | 'new' | null>(null);
  const [careOf, setCareOf] = useState<Contact | null>(null);
  const toggle = useApiMutation(
    (ct: Contact) => ct.status === 'Active'
      ? unwrap(api.POST('/api/v1/Contact/{id}/Deactivate', { params: { path: { id: ct.id } }, headers: ifMatch(ct.rowVersion) }))
      : unwrap(api.POST('/api/v1/Contact/{id}/Activate', { params: { path: { id: ct.id } }, headers: ifMatch(ct.rowVersion) })),
    { invalidate: [['customer']] },
  );
  const manage = can(P.contact.manage);
  const current = editing !== 'new' ? editing : null;
  return (
    <>
      {manage && <Button size="small" style={{ marginBottom: 8 }} onClick={() => setEditing('new')}>{tx.crm.addContact}</Button>}
      <ClientTable<Contact> rowKey="id" size="small" dataSource={contacts} columns={[
        { title: tx.common.name, dataIndex: 'name' },
        { title: tx.pur.email, dataIndex: 'email' },
        { title: tx.crm.phone, dataIndex: 'phone', width: 140 },
        { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
        {
          title: '', width: 260, render: (_, ct) => (
            <Space>
              <Button size="small" onClick={() => setCareOf(ct)}>{tx.crm.care.title}</Button>
              {manage && <Button size="small" onClick={() => setEditing(ct)}>{tx.common.edit}</Button>}
              {manage && <ConfirmButton title="?" onConfirm={() => toggle.mutate(ct)}>{ct.status === 'Active' ? tx.common.deactivate : tx.common.activate}</ConfirmButton>}
            </Space>
          ),
        },
      ]} />
      <FormModal<Schemas['SaveContactRequest']> open={editing !== null} title={current ? tx.common.edit : tx.crm.addContact}
        initialValues={current ? { name: current.name, email: current.email, phone: current.phone, confirmDuplicate: false } : { confirmDuplicate: false }}
        versioned={current ? {
          rowVersion: current.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Customer/{id}', { params: { path: { id: customerId } } }))).contacts.find((y) => y.id === current.id);
            if (!x) throw new Error(tx.common.notFound);
            return { values: { name: x.name, email: x.email, phone: x.phone, confirmDuplicate: false }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: tx.common.name },
            { name: 'email', label: tx.pur.email },
            { name: 'phone', label: tx.crm.phone },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const body = { name: v.name, email: v.email || null, phone: v.phone || null, confirmDuplicate: v.confirmDuplicate ?? false };
          return current
            ? unwrap(api.PATCH('/api/v1/Contact/{id}', { params: { path: { id: current.id } }, body, headers: ifMatch(rv ?? current.rowVersion) }))
            : unwrap(api.POST('/api/v1/Customer/{id}/Contact', { params: { path: { id: customerId } }, body }));
        }}
        invalidate={[['customer']]} onClose={() => setEditing(null)}>
        <Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="email" label={tx.pur.email} rules={[{ type: 'email' }]}><Input /></Form.Item>
        <Form.Item name="phone" label={tx.crm.phone}><Input /></Form.Item>
        <Form.Item name="confirmDuplicate" valuePropName="checked"><Checkbox>{tx.crm.confirmDuplicate}</Checkbox></Form.Item>
      </FormModal>
      <ContactCareDrawer contact={careOf} onClose={() => setCareOf(null)} />
    </>
  );
}
