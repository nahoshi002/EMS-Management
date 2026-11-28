import { useQuery } from '@tanstack/react-query';
import { SendOutlined } from '@ant-design/icons';
import { Alert, Button, Card, Checkbox, Form, Input, InputNumber, Modal, Select, Space, Switch, Tag, Tooltip, Typography } from 'antd';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { useApiMutation } from '@/shared/useApiMutation';

const t = vi.sys.settings;
type Item = Schemas['SettingItemDto'];
type Group = Schemas['SettingGroupDto'];
type Change = Schemas['SettingChange'];

const SOURCE_COLORS: Record<string, string> = { Screen: 'blue', Environment: 'purple', Default: 'default', None: 'orange' };

/**
 * Quản trị → Cấu hình hệ thống (quyết định 2026-11-23): tham số tích hợp sửa trên màn hình, áp dụng ngay, ưu tiên hơn biến môi trường. Khóa bí mật không bao
 * giờ hiện lại – để trống = giữ nguyên.
 */
export function SettingsPage() {
  const { can } = useAuth();
  const manage = can(P.setting.manage);
  const q = useQuery({ queryKey: ['systemSetting'], queryFn: () => unwrap(api.GET('/api/v1/System_Setting')) });
  return (
    <Space direction="vertical" style={{ width: '100%' }} size="middle">
      <Card title={t.title}>
        <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>{t.hint}</Typography.Paragraph>
        <Space wrap>
          {Object.entries(t.sources).map(([k, label]) => <Tag key={k} color={SOURCE_COLORS[k]}>{label}</Tag>)}
        </Space>
        {q.data && !q.data.masterKeyConfigured && <Alert style={{ marginTop: 12 }} type="warning" showIcon message={t.noMasterKey} />}
        {q.error && <Alert style={{ marginTop: 12 }} type="error" showIcon message={errorMessage(q.error)} />}
      </Card>
      {q.data?.groups.map((g) => <GroupCard key={g.group} group={g} manage={manage} canSecret={q.data.masterKeyConfigured} />)}
    </Space>
  );
}

function GroupCard({ group, manage, canSecret }: { group: Group; manage: boolean; canSecret: boolean }) {
  const [form] = Form.useForm<Record<string, unknown>>();
  const [resets, setResets] = useState<string[]>([]);
  const initial = Object.fromEntries(group.items.map((i) => [field(i.key), initialValue(i)]));
  const save = useApiMutation((changes: Change[]) => unwrap(api.PUT('/api/v1/System_Setting', { body: { changes } })),
    { invalidate: [['systemSetting']], success: t.saved, onSuccess: () => setResets([]) });
  const submit = (values: Record<string, unknown>) => {
    const changes: Change[] = [];
    for (const item of group.items) {
      if (resets.includes(item.key)) {
        changes.push({ key: item.key, value: null, reset: true });
        continue;
      }
      const raw = values[field(item.key)];
      const value = raw === undefined || raw === null ? '' : String(raw);
      if (item.kind === 'Secret') {
        if (value) changes.push({ key: item.key, value, reset: false });
      } else if (value !== String(initialValue(item) ?? '')) {
        changes.push({ key: item.key, value, reset: false });
      }
    }
    if (changes.length) save.mutate(changes);
  };
  return (
    <Card title={group.group} extra={<Typography.Text type="secondary">{group.description}</Typography.Text>}>
      <Form form={form} layout="vertical" initialValues={initial} disabled={!manage} onFinish={submit} key={JSON.stringify(initial)}>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(320px, 1fr))', columnGap: 24 }}>
          {group.items.map((item) => (
            <Form.Item key={item.key} name={field(item.key)} valuePropName={item.kind === 'Boolean' ? 'checked' : 'value'}
              label={<Space size={4}>{item.label}<SourceTag item={item} /></Space>}
              extra={<>
                {item.description && <div>{item.description}</div>}
                <Typography.Text type="secondary" style={{ fontSize: 12 }} copyable={{ text: item.environmentName }}>{t.env}: {item.environmentName}</Typography.Text>
                {manage && item.source === 'Screen' && (
                  <div><Checkbox checked={resets.includes(item.key)} onChange={(e) => setResets((r) => e.target.checked ? [...r, item.key] : r.filter((k) => k !== item.key))}>
                    {t.reset}
                  </Checkbox></div>
                )}
              </>}>
              {editor(item, canSecret)}
            </Form.Item>
          ))}
        </div>
        {manage && (
          <Space>
            <Button type="primary" htmlType="submit" loading={save.isPending}>{vi.common.save}</Button>
            {TEST_CHANNELS[group.group] && <DeliveryTestButton channels={TEST_CHANNELS[group.group]} />}
          </Space>
        )}
      </Form>
    </Card>
  );
}

/** Nhóm cấu hình có nút "Gửi thử" → kênh gửi (tên nhóm theo SettingCatalog phía máy chủ). */
const TEST_CHANNELS: Record<string, string[]> = { 'Email (SMTP)': ['Email'], SMS: ['Sms'], 'Zalo OA': ['Zalo', 'Zalo_Template'] };

/** Gửi thử cấu hình đã lưu (bàn giao 2026-11-28): nội dung cố định, máy chủ chỉ xếp hàng – Worker gửi như mọi tin. */
function DeliveryTestButton({ channels }: { channels: string[] }) {
  const [open, setOpen] = useState(false);
  const [form] = Form.useForm<{ channel: string; address: string; zaloTemplateId?: string }>();
  const channel = Form.useWatch('channel', form) ?? channels[0];
  const templates = useQuery({
    queryKey: ['zaloTemplate', 'list'],
    queryFn: () => unwrap(api.GET('/api/v1/Zalo_Template')),
    enabled: open && channel === 'Zalo_Template',
  });
  const send = useApiMutation((body: { channel: string; address: string; zaloTemplateId?: string }) =>
    unwrap(api.POST('/api/v1/Delivery_Test', { body: { channel: body.channel, address: body.address.trim(), zaloTemplateId: body.zaloTemplateId ?? null } })),
  { success: t.test.queued, onSuccess: () => setOpen(false) });
  return (
    <>
      <Button icon={<SendOutlined />} onClick={() => { form.resetFields(); setOpen(true); }}>{t.test.button}</Button>
      <Modal open={open} title={t.test.title} okText={t.test.button} cancelText={vi.common.cancel} confirmLoading={send.isPending}
        onCancel={() => setOpen(false)} onOk={() => form.submit()} destroyOnHidden>
        <Typography.Paragraph type="secondary">{t.test.hint}</Typography.Paragraph>
        <Form form={form} layout="vertical" initialValues={{ channel: channels[0] }} onFinish={(v) => send.mutate({ ...v, channel: v.channel ?? channels[0] })}>
          {channels.length > 1 && (
            <Form.Item name="channel" label={t.test.channel}>
              <Select options={channels.map((c) => ({ value: c, label: t.test.channels[c] ?? c }))} />
            </Form.Item>
          )}
          <Form.Item name="address" label={t.test.address[channel] ?? t.test.address.Email} rules={[{ required: true, whitespace: true, message: vi.common.required }]}>
            <Input autoComplete="off" />
          </Form.Item>
          {channel === 'Zalo_Template' && (
            <Form.Item name="zaloTemplateId" label={t.test.template} rules={[{ required: true, message: vi.common.required }]}>
              <Select loading={templates.isFetching} options={(templates.data ?? []).filter((x) => x.usable).map((x) => ({ value: x.id, label: x.name }))} />
            </Form.Item>
          )}
        </Form>
      </Modal>
    </>
  );
}

function SourceTag({ item }: { item: Item }) {
  const label = item.kind === 'Secret' && item.isSet ? `${t.sources[item.source as keyof typeof t.sources] ?? item.source} · ${t.secretSet}` : t.sources[item.source as keyof typeof t.sources] ?? item.source;
  return <Tooltip title={item.default ? `${t.default}: ${item.default}` : undefined}><Tag color={SOURCE_COLORS[item.source]} style={{ marginInlineEnd: 0 }}>{label}</Tag></Tooltip>;
}

function editor(item: Item, canSecret: boolean) {
  switch (item.kind) {
    case 'Secret':
      return <Input.Password autoComplete="new-password" disabled={!canSecret} placeholder={item.isSet ? t.secretKeep : t.secretEmpty} visibilityToggle={false} />;
    case 'Number':
      return <InputNumber min={item.min ?? undefined} max={item.max ?? undefined} style={{ width: '100%' }} />;
    case 'Boolean':
      return <Switch />;
    case 'Select':
      return <Select options={(item.options ?? []).map((o) => ({ value: o, label: t.modes[o as keyof typeof t.modes] ?? o }))} />;
    default:
      return <Input placeholder={item.default ?? undefined} />;
  }
}

/** Tên trường form (Form của antd hiểu dấu chấm là lồng nhau – thay bằng gạch). */
const field = (key: string) => key.replace(/[:.]/g, '_');

function initialValue(item: Item): string | number | boolean | undefined {
  if (item.kind === 'Secret') return undefined;
  const v = item.value ?? undefined;
  if (v === undefined) return undefined;
  if (item.kind === 'Boolean') return v === 'true';
  if (item.kind === 'Number') return Number(v);
  return v;
}
