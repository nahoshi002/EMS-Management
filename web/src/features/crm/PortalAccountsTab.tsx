import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Form, Input, Select, Space, Tag } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { filterOption } from '@/shared/lookups';
import { formatDateTime } from '@/shared/dates';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Account = Schemas['PortalAccountViewDto'];

/**
 * Cổng EXT (chốt 2026-11-14): cấp tài khoản cổng (loại Partner, IAM tạo trước) cho người liên hệ của khách hàng Active; một tài khoản/một người liên hệ
 * chỉ một liên kết đang dùng; thu hồi có lý do, giữ lịch sử.
 */
export function PortalAccountsTab({ customerId, contacts, active }: { customerId: string; contacts: Schemas['ContactDto'][]; active: boolean }) {
  const [granting, setGranting] = useState(false);
  const [revoking, setRevoking] = useState<Account | null>(null);
  const q = useQuery({
    queryKey: ['customer', 'portalAccounts', customerId],
    queryFn: () => unwrap(api.GET('/api/v1/Customer/{id}/Portal_Account', { params: { path: { id: customerId } } })),
  });

  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {active && <Button size="small" type="primary" onClick={() => setGranting(true)}>{tx.portal.grant}</Button>}
      <ClientTable<Account>
        rowKey={(r) => r.account.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: tx.portal.contact, render: (_, r) => <>{r.contactName}{r.contactEmail ? ` · ${r.contactEmail}` : ''}</> },
          { title: tx.portal.loginName, render: (_, r) => <>{r.loginName}{!r.userActive && <Tag style={{ marginLeft: 8 }}>{tx.portal.userLocked}</Tag>}</> },
          {
            title: tx.common.status,
            render: (_, r) => <Tag color={r.account.status === 'Active' ? 'green' : 'default'}>{tx.portal.accountStatuses[r.account.status] ?? r.account.status}</Tag>,
          },
          { title: tx.shared.reason, render: (_, r) => r.account.note ?? '' },
          { title: tx.common.createdAt, render: (_, r) => formatDateTime(r.account.createdAt) },
          {
            title: '',
            render: (_, r) => r.account.status === 'Active' && <Button size="small" danger onClick={() => setRevoking(r)}>{tx.portal.revoke}</Button>,
          },
        ]}
      />
      <FormModal<Schemas['GrantPortalAccountRequest']> open={granting} title={tx.portal.grant}
        extra={<Alert type="info" showIcon message={tx.portal.grantHint} style={{ marginBottom: 16 }} />}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Contact_Portal_Account', { body: { contactId: v.contactId, loginName: v.loginName.trim() } }))}
        invalidate={[['customer', 'portalAccounts']]} onClose={() => setGranting(false)}>
        <Form.Item name="contactId" label={tx.portal.contact} rules={required}>
          <Select showSearch filterOption={filterOption} options={contacts.filter((c) => c.status === 'Active').map((c) => ({ value: c.id, label: c.email ? `${c.name} · ${c.email}` : c.name }))} />
        </Form.Item>
        <Form.Item name="loginName" label={tx.portal.loginName} rules={required}><Input autoComplete="off" /></Form.Item>
      </FormModal>
      <ReasonModal open={revoking !== null} title={tx.portal.revoke}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Contact_Portal_Account/{id}/Revoke', {
          params: { path: { id: revoking!.account.id } }, body: { reason }, headers: ifMatch(revoking!.account.rowVersion),
        }))}
        invalidate={[['customer', 'portalAccounts']]} onClose={() => setRevoking(null)} />
    </Space>
  );
}
