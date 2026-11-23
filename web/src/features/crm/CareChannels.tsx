import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, Popconfirm, Radio, Select, Space, Switch, Table, Tag, Typography } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime, fromDateOnly, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useUrlFilters } from '@/shared/urlFilters';

const c = vi.crm.care;
const required = [{ required: true, message: vi.common.required }];
const CHANNELS = ['Email', 'Sms', 'Zalo'] as const;

/** Chăm sóc người liên hệ (chốt 2026-11-14): ngày sinh, Zalo user id, đồng ý nhận tin theo kênh (giữ lịch sử ghi nhận). */
export function ContactCareDrawer({ contact, onClose }: { contact: Schemas['ContactDto'] | null; onClose: () => void }) {
  const { can } = useAuth();
  const manage = can(P.contact.manage);
  const [consentFor, setConsentFor] = useState<{ channel: string; granted: boolean } | null>(null);
  const q = useQuery({
    queryKey: ['customer', 'care', contact?.id],
    queryFn: () => unwrap(api.GET('/api/v1/Contact/{id}/Care', { params: { path: { id: contact!.id } } })),
    enabled: contact !== null,
  });
  const d = q.data;
  return (
    <Drawer open={contact !== null} onClose={onClose} width={720} destroyOnHidden title={contact ? `${c.title} · ${contact.name}` : ''}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {d && contact && (
        <Space direction="vertical" style={{ width: '100%' }}>
          <Card size="small" title={c.detail}>
            <Form layout="inline" initialValues={{ birthDate: fromDateOnly(d.birthDate), zaloUserId: d.zaloUserId }} disabled={!manage}
              onFinish={async (v: { birthDate?: ReturnType<typeof fromDateOnly>; zaloUserId?: string }) => {
                await unwrap(api.PUT('/api/v1/Contact/{id}/Care_Detail', { params: { path: { id: contact.id } }, body: { birthDate: toDateOnly(v.birthDate), zaloUserId: v.zaloUserId || null } }));
                await q.refetch();
              }}>
              <Form.Item name="birthDate" label={c.birthDate}><DatePicker format="DD/MM/YYYY" /></Form.Item>
              <Form.Item name="zaloUserId" label={c.zalo}><Input style={{ width: 180 }} /></Form.Item>
              {manage && <Button htmlType="submit">{vi.common.save}</Button>}
            </Form>
          </Card>
          <Card size="small" title={c.consent} extra={<Typography.Text type="secondary">{c.consentHint}</Typography.Text>}>
            <Descriptions size="small" column={1} bordered>
              {CHANNELS.map((channel) => {
                const state = d.current.find((x) => x.channel === channel);
                const granted = state?.status === 'Granted';
                return (
                  <Descriptions.Item key={channel} label={c.channels[channel]}>
                    <Space>
                      <Switch checked={granted} disabled={!manage} onChange={(on) => setConsentFor({ channel, granted: on })} aria-label={`${c.consent} ${channel}`} />
                      {state ? <Typography.Text type="secondary">{state.source} · {formatDateTime(state.recordedAt)}</Typography.Text> : <Tag>{c.notAsked}</Tag>}
                    </Space>
                  </Descriptions.Item>
                );
              })}
            </Descriptions>
          </Card>
          <Table<Schemas['ConsentStateDto']> size="small" rowKey={(x) => `${x.channel}${x.recordedAt}`} pagination={false} title={() => c.history}
            dataSource={d.history}
            columns={[
              { title: c.channel, dataIndex: 'channel', render: (v: string) => c.channels[v] ?? v },
              { title: vi.common.status, dataIndex: 'status', render: (v: string) => <Tag color={v === 'Granted' ? 'green' : 'default'}>{c.statuses[v] ?? v}</Tag> },
              { title: c.source, dataIndex: 'source' },
              { title: c.recordedAt, dataIndex: 'recordedAt', render: (v: string) => formatDateTime(v) },
            ]} />
          <FormModal<{ source: string }> open={consentFor !== null}
            title={consentFor ? `${consentFor.granted ? c.grant : c.revoke} · ${c.channels[consentFor.channel]}` : ''}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Contact/{id}/Consent', { params: { path: { id: contact.id } }, body: { channel: consentFor!.channel, granted: consentFor!.granted, source: v.source } }))}
            invalidate={[['customer', 'care']]} onClose={() => setConsentFor(null)}>
            <Form.Item name="source" label={c.source} rules={required} extra={c.sourceHint}><Input /></Form.Item>
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}

/** Tin SMS / Zalo OA gửi tới người liên hệ của khách hàng + gửi tin chăm sóc (chỉ người đã đồng ý). */
export function CustomerMessagesTab({ customerId, contacts }: { customerId: string; contacts: Schemas['ContactDto'][] }) {
  const { can } = useAuth();
  const [sending, setSending] = useState(false);
  const [result, setResult] = useState<Schemas['CareMessageOutcomeDto'][] | null>(null);
  const q = useQuery({ queryKey: ['customer', 'messages', customerId], queryFn: () => unwrap(api.GET('/api/v1/Customer/{id}/Message', { params: { path: { id: customerId } } })) });
  const name = (id: string) => contacts.find((x) => x.id === id)?.name ?? id.slice(0, 8);
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {can(P.careMessage.send) && <Button size="small" type="primary" onClick={() => { setResult(null); setSending(true); }}>{c.send}</Button>}
      {result && (
        <Alert type="info" showIcon closable onClose={() => setResult(null)} message={c.result}
          description={result.map((r) => `${name(r.contactId)}: ${c.outcomes[r.outcome] ?? r.outcome}`).join(' · ')} />
      )}
      <Table<Schemas['CustomerMessageDto']> rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={{ pageSize: 10, hideOnSinglePage: true }}
        columns={[
          { title: c.channel, dataIndex: 'channel', render: (v: string) => c.channels[v] ?? v },
          { title: c.to, render: (_, m) => `${m.contactName ?? ''} (${m.address})` },
          { title: c.body, dataIndex: 'body', ellipsis: true },
          { title: vi.common.status, render: (_, m) => <><StatusTag status={m.status} />{m.lastError && <div style={{ color: '#cf1322', fontSize: 12 }}>{m.lastError}</div>}</> },
          { title: vi.common.createdAt, dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
        ]} />
      <FormModal<{ channel: string; contactIds: string[]; body: string }> open={sending} title={c.send} initialValues={{ channel: 'Sms' }}
        extra={<Alert type="info" showIcon message={c.sendHint} style={{ marginBottom: 16 }} />}
        onSubmit={async (v) => {
          const r = await unwrap(api.POST('/api/v1/Customer/{id}/Message', { params: { path: { id: customerId } }, body: v }));
          setResult(r);
          return r;
        }}
        invalidate={[['customer', 'messages']]} onClose={() => setSending(false)}>
        <Form.Item name="channel" label={c.channel}><Radio.Group options={[{ value: 'Sms', label: 'SMS' }, { value: 'Zalo', label: 'Zalo OA' }]} /></Form.Item>
        <Form.Item name="contactIds" label={c.to} rules={required}>
          <Select mode="multiple" options={contacts.filter((x) => x.status === 'Active').map((x) => ({ value: x.id, label: `${x.name}${x.phone ? ` · ${x.phone}` : ''}` }))} />
        </Form.Item>
        <Form.Item name="body" label={c.body} rules={required} extra={c.variables}><Input.TextArea rows={4} maxLength={1000} showCount /></Form.Item>
      </FormModal>
    </Space>
  );
}

/** EML: theo dõi tin SMS / Zalo OA (500 tin mới nhất), gửi lại tin thất bại. */
export function ChannelMessagesPage() {
  const { can } = useAuth();
  const url = useUrlFilters();
  const [status, setStatus] = useState<string | undefined>(() => url.get('Status'));
  const q = useQuery({
    queryKey: ['channelMessage', status],
    queryFn: () => unwrap(api.GET('/api/v1/Channel_Message', { params: { query: { Status: status as 'Queued' | 'Sent' | 'Failed' | 'Cancelled' | undefined } } })),
  });
  const retry = useApiMutation(
    (m: Schemas['ChannelMessageDto']) => unwrap(api.POST('/api/v1/Channel_Message/{id}/Retry', { params: { path: { id: m.id } }, headers: ifMatch(m.rowVersion) })),
    { invalidate: [['channelMessage']] },
  );
  return (
    <Space direction="vertical" style={{ width: '100%' }} size="middle">
    <ZaloOaCard />
    <Card title={c.monitor}>
      <Space direction="vertical" style={{ width: '100%' }}>
        <Select allowClear placeholder={vi.common.status} style={{ width: 200 }} value={status} onChange={setStatus}
          options={['Queued', 'Sent', 'Failed', 'Cancelled'].map((x) => ({ value: x, label: (vi.status as Record<string, string>)[x] ?? x }))} />
        <Table<Schemas['ChannelMessageDto']> rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={{ pageSize: 20 }}
          columns={[
            { title: c.channel, dataIndex: 'channel', render: (v: string) => c.channels[v] ?? v },
            { title: c.to, dataIndex: 'address' },
            { title: c.body, dataIndex: 'body', ellipsis: true },
            { title: c.source, render: (_, m) => m.sourceType },
            { title: vi.common.status, render: (_, m) => <><StatusTag status={m.status} />{m.lastError && <div style={{ color: '#cf1322', fontSize: 12 }}>{m.lastError}</div>}</> },
            { title: c.attempts, dataIndex: 'attemptCount' },
            { title: vi.common.createdAt, dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
            { title: '', render: (_, m) => m.status === 'Failed' && can(P.channelMessage.manage) && <Button size="small" onClick={() => retry.mutate(m)}>{c.retry}</Button> },
          ]} />
      </Space>
    </Card>
    </Space>
  );
}

const z = c.zaloOa;
const ZALO_COLORS: Record<string, string> = { Active: 'green', Reconnect_Required: 'red', Disconnected: 'default' };

/**
 * Kết nối Zalo OA (tài liệu Zalo OA OpenAPI, 2026-11-23): quản trị dán refresh token lấy từ Zalo API Explorer; EMS lưu token đã mã hóa và tự làm mới
 * (access token 25 giờ, refresh token 3 tháng, dùng một lần). Không bao giờ hiển thị token.
 */
export function ZaloOaCard() {
  const { can } = useAuth();
  const manage = can(P.zaloOa.manage);
  const [form] = Form.useForm<{ refreshToken: string; oaId?: string }>();
  const q = useQuery({ queryKey: ['zaloOa'], queryFn: () => unwrap(api.GET('/api/v1/Zalo_OA_Connection')) });
  const connect = useApiMutation(
    (v: { refreshToken: string; oaId?: string }) => unwrap(api.POST('/api/v1/Zalo_OA_Connection/Connect', { body: { refreshToken: v.refreshToken, oaId: v.oaId || null } })),
    { invalidate: [['zaloOa']], success: z.connected, onSuccess: () => form.resetFields() },
  );
  const disconnect = useApiMutation(() => unwrap(api.POST('/api/v1/Zalo_OA_Connection/Disconnect')), { invalidate: [['zaloOa']] });
  const s = q.data;
  return (
    <Card title={z.title} loading={q.isLoading}
      extra={s && <Tag color={ZALO_COLORS[s.status] ?? 'default'}>{z.statuses[s.status] ?? s.status}</Tag>}>
      {s && (
        <Space direction="vertical" style={{ width: '100%' }}>
          {!s.appConfigured && <Alert type="warning" showIcon message={z.notConfigured} />}
          {s.legacyStaticToken && <Alert type="info" showIcon message={z.legacy} />}
          {s.lastError && s.status !== 'Disconnected' && <Alert type="error" showIcon message={`${z.lastError}: ${s.lastError}`} />}
          {s.status !== 'Disconnected' && (
            <Descriptions size="small" column={{ xs: 1, md: 2 }}>
              <Descriptions.Item label={z.oaId}>{s.oaId ?? '—'}</Descriptions.Item>
              <Descriptions.Item label={z.lastRefreshed}>{s.lastRefreshedAt ? formatDateTime(s.lastRefreshedAt) : '—'}</Descriptions.Item>
              <Descriptions.Item label={z.accessExpires}>{s.accessTokenExpiresAt ? formatDateTime(s.accessTokenExpiresAt) : '—'}</Descriptions.Item>
              <Descriptions.Item label={z.refreshExpires}>{s.refreshTokenExpiresAt ? formatDateTime(s.refreshTokenExpiresAt) : '—'}</Descriptions.Item>
            </Descriptions>
          )}
          <Typography.Text type="secondary">{z.rules}</Typography.Text>
          {manage && s.appConfigured && (
            <>
              <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>{z.help}</Typography.Paragraph>
              <Form form={form} layout="inline" onFinish={(v) => connect.mutate(v, { onSettled: () => void q.refetch() })}>
                <Form.Item name="refreshToken" label={z.refreshToken} rules={[{ required: true, whitespace: true, message: vi.common.required }]}>
                  <Input.Password autoComplete="off" style={{ width: 320 }} visibilityToggle={false} />
                </Form.Item>
                <Form.Item name="oaId" label={z.oaId}><Input style={{ width: 200 }} /></Form.Item>
                <Button type="primary" htmlType="submit" loading={connect.isPending}>{s.status === 'Disconnected' ? z.connect : z.reconnect}</Button>
              </Form>
            </>
          )}
          {manage && s.status !== 'Disconnected' && (
            <Popconfirm title={z.disconnectConfirm} onConfirm={() => disconnect.mutate(undefined)}>
              <Button danger loading={disconnect.isPending}>{z.disconnect}</Button>
            </Popconfirm>
          )}
        </Space>
      )}
    </Card>
  );
}

