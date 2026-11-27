import { useQuery } from '@tanstack/react-query';
import { Alert, AutoComplete, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, Popconfirm, Radio, Select, Space, Switch, Table, Tag, Typography } from 'antd';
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
import { ExportButton } from '@/shared/PageParts';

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
              <Form.Item name="zaloUserId" label={c.zalo} tooltip={z.pickFollowerHint}><ZaloFollowerInput /></Form.Item>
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
      <FormModal<{ channel: string; contactIds: string[]; body?: string; zaloTemplateId?: string }> open={sending} title={c.send} initialValues={{ channel: 'Sms' }}
        extra={<Alert type="info" showIcon message={c.sendHint} style={{ marginBottom: 16 }} />}
        onSubmit={async (v) => {
          const body = { channel: v.channel, contactIds: v.contactIds, body: v.body ?? '', zaloTemplateId: v.channel === 'Zalo_Template' ? v.zaloTemplateId ?? null : null };
          const r = await unwrap(api.POST('/api/v1/Customer/{id}/Message', { params: { path: { id: customerId } }, body }));
          setResult(r);
          return r;
        }}
        invalidate={[['customer', 'messages']]} onClose={() => setSending(false)}>
        <Form.Item name="channel" label={c.channel}>
          <Radio.Group options={[{ value: 'Sms', label: 'SMS' }, { value: 'Zalo', label: 'Zalo OA' }, { value: 'Zalo_Template', label: c.channels.Zalo_Template }]} />
        </Form.Item>
        <Form.Item name="contactIds" label={c.to} rules={required}>
          <Select mode="multiple" options={contacts.filter((x) => x.status === 'Active').map((x) => ({ value: x.id, label: `${x.name}${x.phone ? ` · ${x.phone}` : ''}` }))} />
        </Form.Item>
        <Form.Item noStyle dependencies={['channel']}>
          {({ getFieldValue }) => getFieldValue('channel') === 'Zalo_Template' ? (
            <>
              <Form.Item name="zaloTemplateId" label={z.template} rules={required} extra={z.templateCost}><ZaloTemplateSelect /></Form.Item>
              <Form.Item name="body" label={c.body} extra={z.messageVariable}><Input.TextArea rows={3} maxLength={1000} showCount /></Form.Item>
            </>
          ) : (
            <Form.Item name="body" label={c.body} rules={required} extra={c.variables}><Input.TextArea rows={4} maxLength={1000} showCount /></Form.Item>
          )}
        </Form.Item>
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
    <ZaloTemplatesCard />
    <Card title={c.monitor}>
      <Space direction="vertical" style={{ width: '100%' }}>
        <Space wrap>
          <Select allowClear placeholder={vi.common.status} style={{ width: 200 }} value={status} onChange={setStatus}
            options={['Queued', 'Sent', 'Failed', 'Cancelled'].map((x) => ({ value: x, label: (vi.status as Record<string, string>)[x] ?? x }))} />
          <ExportButton type="Channel_Message" params={{ Status: status }} />
        </Space>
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
          <Descriptions size="small" column={{ xs: 1, md: 2 }} bordered title={z.config}>
            <Descriptions.Item label={z.configMode}><Tag>{s.mode}</Tag></Descriptions.Item>
            <Descriptions.Item label={z.configApp}><ConfigTag ok={s.appConfigured} /></Descriptions.Item>
            <Descriptions.Item label={z.configWebhook}><ConfigTag ok={s.webhookConfigured} /></Descriptions.Item>
            <Descriptions.Item label={z.configInfoImage}><ConfigTag ok={s.infoRequestConfigured} /></Descriptions.Item>
            <Descriptions.Item label={z.webhookUrl} span={2}>
              <Typography.Text copyable code>{`${window.location.origin}/api/v1/Public/Zalo/Webhook`}</Typography.Text>
            </Descriptions.Item>
          </Descriptions>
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


function ConfigTag({ ok }: { ok: boolean }) {
  return <Tag color={ok ? 'green' : 'default'}>{ok ? z.configured : z.notSet}</Tag>;
}

function useZaloTemplateOptions() {
  return useQuery({ queryKey: ['zaloTemplate', 'options'], queryFn: () => unwrap(api.GET('/api/v1/Zalo_Follower/Template_Options')), staleTime: 60_000 });
}

/** Chọn mẫu ZBS đã được Zalo duyệt và đã đặt cách điền (kèm đơn giá – tin tính phí). */
export function ZaloTemplateSelect({ value, onChange }: { value?: string; onChange?: (v: string) => void }) {
  const q = useZaloTemplateOptions();
  return (
    <Select value={value} onChange={onChange} loading={q.isFetching} showSearch optionFilterProp="label" style={{ width: '100%' }} notFoundContent={z.noTemplates}
      options={(q.data ?? []).map((t) => ({
        value: t.id,
        disabled: !t.usable,
        label: `${t.name}${t.price != null ? ` · ${t.price.toLocaleString('vi-VN')}đ/tin` : ''}${t.usable ? '' : ` (${z.notUsable})`}`,
      }))} />
  );
}

/** Ô Zalo user id: gõ tay hoặc chọn người dùng đã quan tâm OA (tìm theo tên/số đã chia sẻ). */
function ZaloFollowerInput({ value, onChange }: { value?: string; onChange?: (v: string) => void }) {
  const [search, setSearch] = useState('');
  const q = useQuery({
    queryKey: ['zaloFollower', 'pick', search],
    queryFn: () => unwrap(api.GET('/api/v1/Zalo_Follower', { params: { query: { Search: search || undefined } } })),
    staleTime: 30_000,
  });
  return (
    <AutoComplete value={value} onChange={onChange} onSearch={setSearch} style={{ width: 240 }} placeholder={z.pickFollower}
      options={(q.data ?? []).filter((f) => !f.contactId || f.userId === value).map((f) => ({
        value: f.userId,
        label: `${f.sharedName ?? f.userId}${f.sharedPhone ? ` · ${f.sharedPhone}` : ''} (${z.followerStatuses[f.status] ?? f.status})`,
      }))} />
  );
}

/** Mẫu tin ZBS (tính phí): đồng bộ từ Zalo, đặt cách điền tham số bằng biến EMS, chọn một mẫu dự phòng. */
export function ZaloTemplatesCard() {
  const { can } = useAuth();
  const manage = can(P.zaloOa.manage);
  const [editing, setEditing] = useState<Schemas['ZaloTemplateViewDto'] | null>(null);
  const q = useQuery({ queryKey: ['zaloTemplate', 'list'], queryFn: () => unwrap(api.GET('/api/v1/Zalo_Template')) });
  const sync = useApiMutation(() => unwrap(api.POST('/api/v1/Zalo_Template/Sync')), { invalidate: [['zaloTemplate']], success: z.synced });
  return (
    <Card title={z.templatesTitle} extra={manage && <Button onClick={() => sync.mutate(undefined)} loading={sync.isPending}>{z.sync}</Button>}>
      <Space direction="vertical" style={{ width: '100%' }}>
        <Alert type="info" showIcon message={z.templatesHint} />
        {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
        <Table<Schemas['ZaloTemplateViewDto']> rowKey="id" size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={{ pageSize: 10, hideOnSinglePage: true }}
          columns={[
            { title: z.templateName, render: (_, t) => <>{t.name}<div style={{ fontSize: 12, color: '#8c8c8c' }}>ID {t.zaloId}</div></> },
            { title: z.zaloStatus, render: (_, t) => (t.status === 'Removed' ? <Tag>{z.removed}</Tag> : <Tag color={t.zaloStatus === 'ENABLE' ? 'green' : 'orange'}>{t.zaloStatus ?? '—'}</Tag>) },
            { title: z.tag, dataIndex: 'tag', render: (v: string | null) => (v ? z.tags[v] ?? v : '—') },
            { title: z.price, dataIndex: 'price', render: (v: number | null) => (v != null ? `${v.toLocaleString('vi-VN')}đ` : '—') },
            { title: z.usable, render: (_, t) => <Tag color={t.usable ? 'green' : 'default'}>{t.usable ? vi.common.yes : vi.common.no}</Tag> },
            { title: z.fallback, render: (_, t) => (t.isFallback ? <Tag color="blue">{z.fallbackOn}</Tag> : null) },
            {
              title: '',
              render: (_, t) => (
                <Space>
                  {t.previewUrl && <Typography.Link href={t.previewUrl} target="_blank" rel="noreferrer">{z.preview}</Typography.Link>}
                  {manage && t.status === 'Active' && <Button size="small" onClick={() => setEditing(t)}>{z.mapping}</Button>}
                </Space>
              ),
            },
          ]} />
      </Space>
      <FormModal<{ mapping: Record<string, string>; isFallback: boolean }> open={editing !== null} width={640} title={editing ? `${z.mapping} · ${editing.name}` : ''}
        initialValues={editing ? { mapping: { ...editing.mapping }, isFallback: editing.isFallback } : undefined}
        extra={<Alert type="info" showIcon message={z.mappingHint} style={{ marginBottom: 16 }} />}
        onSubmit={(v) => unwrap(api.PUT('/api/v1/Zalo_Template/{id}/Mapping', {
          params: { path: { id: editing!.id } },
          headers: ifMatch(editing!.rowVersion),
          body: { mapping: Object.fromEntries(Object.entries(v.mapping ?? {}).filter(([, x]) => !!x)), isFallback: v.isFallback },
        }))}
        invalidate={[['zaloTemplate']]} onClose={() => setEditing(null)}>
        {editing?.params.map((p) => (
          <Form.Item key={p.name} name={['mapping', p.name]} label={`${p.name}${p.maxLength ? ` (≤ ${p.maxLength})` : ''}`} rules={p.required ? required : undefined}>
            <Input placeholder="{{Contact_Name}}" />
          </Form.Item>
        ))}
        <Form.Item name="isFallback" label={z.fallback} valuePropName="checked" extra={z.fallbackHint}><Switch /></Form.Item>
      </FormModal>
    </Card>
  );
}

/** CRM: người dùng Zalo quan tâm / tương tác với OA (webhook) – gắn người liên hệ, gửi mẫu xin chia sẻ thông tin. */
export function ZaloFollowersPage() {
  const { can } = useAuth();
  const manage = can(P.contact.manage);
  const [search, setSearch] = useState('');
  const [linking, setLinking] = useState<Schemas['ZaloFollowerDto'] | null>(null);
  const q = useQuery({
    queryKey: ['zaloFollower', 'list', search],
    queryFn: () => unwrap(api.GET('/api/v1/Zalo_Follower', { params: { query: { Search: search || undefined } } })),
  });
  const unlink = useApiMutation(
    (f: Schemas['ZaloFollowerDto']) => unwrap(api.POST('/api/v1/Zalo_Follower/{userId}/Link', { params: { path: { userId: f.userId } }, body: { contactId: null } })),
    { invalidate: [['zaloFollower']] },
  );
  const requestInfo = useApiMutation(
    (f: Schemas['ZaloFollowerDto']) => unwrap(api.POST('/api/v1/Zalo_Follower/{userId}/Request_Info', { params: { path: { userId: f.userId } } })),
    { success: z.infoRequested },
  );
  return (
    <Card title={z.followersTitle}>
      <Space direction="vertical" style={{ width: '100%' }}>
        <Alert type="info" showIcon message={z.followersHint} />
        {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
        <Space wrap>
          <Input.Search allowClear placeholder={z.followerSearch} style={{ width: 320 }} onSearch={setSearch} aria-label={vi.common.search} />
          <ExportButton type="Zalo_Follower" params={{ Search: search }} />
        </Space>
        <Table<Schemas['ZaloFollowerDto']> rowKey="userId" size="small" loading={q.isFetching} dataSource={q.data ?? []} pagination={{ pageSize: 20, hideOnSinglePage: true }}
          columns={[
            { title: z.follower, render: (_, f) => <>{f.sharedName ?? '—'}<div style={{ fontSize: 12, color: '#8c8c8c' }}>ID {f.userId}</div></> },
            { title: z.sharedPhone, dataIndex: 'sharedPhone', render: (v: string | null) => v ?? '—' },
            { title: vi.common.status, render: (_, f) => <Tag color={f.status === 'Following' ? 'green' : 'default'}>{z.followerStatuses[f.status] ?? f.status}</Tag> },
            { title: z.lastInteraction, render: (_, f) => <InteractionCell at={f.lastInteractionAt} /> },
            { title: z.linkedContact, render: (_, f) => (f.contactName ? <>{f.contactName}<div style={{ fontSize: 12 }}>{f.customerName}</div></> : '—') },
            {
              title: '',
              render: (_, f) => manage && (
                <Space wrap>
                  {f.contactId
                    ? <Popconfirm title={z.unlinkConfirm} onConfirm={() => unlink.mutate(f)}><Button size="small">{z.unlink}</Button></Popconfirm>
                    : <Button size="small" onClick={() => setLinking(f)}>{z.link}</Button>}
                  {f.status !== 'Unfollowed' && <Button size="small" onClick={() => requestInfo.mutate(f)} loading={requestInfo.isPending}>{z.requestInfo}</Button>}
                </Space>
              ),
            },
          ]} />
      </Space>
      <LinkFollowerModal follower={linking} onClose={() => setLinking(null)} />
    </Card>
  );
}

/** Tương tác gần nhất: còn trong 7 ngày → tin Tư vấn gửi được (xanh), quá 7 ngày → cần tin mẫu ZBS. */
function InteractionCell({ at }: { at: string | null }) {
  if (!at) return <>—</>;
  const within = Date.now() - new Date(at).getTime() < 7 * 24 * 3600 * 1000;
  return <>{formatDateTime(at)} <Tag color={within ? 'green' : 'orange'}>{within ? z.within7 : z.over7}</Tag></>;
}

function LinkFollowerModal({ follower, onClose }: { follower: Schemas['ZaloFollowerDto'] | null; onClose: () => void }) {
  const [customerSearch, setCustomerSearch] = useState('');
  const [customerId, setCustomerId] = useState<string>();
  const customers = useQuery({
    queryKey: ['customer', 'pick', customerSearch],
    queryFn: () => unwrap(api.GET('/api/v1/Customer', { params: { query: { Search: customerSearch || undefined, Page_Size: 20 } } })),
    enabled: follower !== null,
  });
  const detail = useQuery({
    queryKey: ['customer', 'detail', customerId],
    queryFn: () => unwrap(api.GET('/api/v1/Customer/{id}', { params: { path: { id: customerId! } } })),
    enabled: !!customerId,
  });
  return (
    <FormModal<{ contactId: string }> open={follower !== null} title={follower ? `${z.link} · ${follower.sharedName ?? follower.userId}` : ''}
      onSubmit={(v) => unwrap(api.POST('/api/v1/Zalo_Follower/{userId}/Link', { params: { path: { userId: follower!.userId } }, body: { contactId: v.contactId } }))}
      invalidate={[['zaloFollower'], ['customer', 'care']]} onClose={() => { setCustomerId(undefined); onClose(); }}>
      <Form.Item label={vi.crm.partner}>
        <Select showSearch filterOption={false} onSearch={setCustomerSearch} value={customerId} onChange={setCustomerId} loading={customers.isFetching}
          options={(customers.data?.items ?? []).map((r) => ({ value: r.customer.id, label: `${r.partnerCode} – ${r.partnerName}` }))} />
      </Form.Item>
      <Form.Item name="contactId" label={vi.crm.contacts} rules={required}>
        <Select disabled={!customerId} loading={detail.isFetching}
          options={(detail.data?.contacts ?? []).filter((x) => x.status === 'Active').map((x) => ({ value: x.id, label: `${x.name}${x.phone ? ` · ${x.phone}` : ''}` }))} />
      </Form.Item>
    </FormModal>
  );
}
