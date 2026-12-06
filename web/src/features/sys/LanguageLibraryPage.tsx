import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, Form, Input, Modal, Popconfirm, Segmented, Space, Table, Tag, Typography } from 'antd';
import { useMemo, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { tx, type Language } from '@/i18n';
import { vi as viDictionary } from '@/i18n/vi';
import { useApiMutation } from '@/shared/useApiMutation';
import appTexts from './appTexts.json';

/**
 * Thư viện ngôn ngữ (ADR-0013; chủ dự án 2026-11-29: chỉ người có quyền mới dịch và cấu hình; làm 2026-12-06) – quyền SYS.Language.Manage.
 * Bản gốc: máy chủ lấy từ API (en.json nhúng), web từ từ điển trong mã, app từ appTexts.json (sinh từ từ điển app, Jest kiểm đồng bộ).
 * Chỉ mục chữ sửa được – mục dạng hàm có tham số (vd "3 hồ sơ") không có trong danh sách web/app.
 */
type Source = 'server' | 'web' | 'app';

interface Row {
  key: string; // khóa bản sửa đầy đủ: server:… / web:… / app:…
  label: string; // khóa hiển thị (câu gốc hoặc đường dẫn)
  vietnamese: string;
  original: string; // bản gốc trong ngôn ngữ đang xem
  override?: Schemas['TranslationOverrideDto'];
}

const t = tx.languageLibrary;

function strings(node: unknown, prefix = ''): Record<string, string> {
  if (typeof node === 'string') return { [prefix]: node };
  if (node === null || typeof node !== 'object' || Array.isArray(node)) return {};
  return Object.assign({}, ...Object.entries(node as Record<string, unknown>).map(([k, v]) => strings(v, prefix ? `${prefix}.${k}` : k)));
}

export function LanguageLibraryPage() {
  const [language, setLanguage] = useState<Language>('en');
  const [source, setSource] = useState<Source>('server');
  const [search, setSearch] = useState('');
  const [onlyEdited, setOnlyEdited] = useState(false);
  const [editing, setEditing] = useState<Row | null>(null);
  const [form] = Form.useForm<{ value: string }>();

  const library = useQuery({
    queryKey: ['translation', language],
    queryFn: () => unwrap(api.GET('/api/v1/Translation', { params: { query: { Language: language } } })),
  });
  // Từ điển web gốc (không phải bản đang dùng đã áp bản sửa): tiếng Việt nạp sẵn, tiếng Anh tải khi cần.
  const webEnglish = useQuery({
    queryKey: ['translation', 'webEnglish'],
    queryFn: async () => strings((await import('@/i18n/en')).en),
    staleTime: Infinity,
    enabled: source === 'web' && language === 'en',
  });

  const rows = useMemo<Row[]>(() => {
    const overrides = new Map((library.data?.overrides ?? []).map((o) => [o.key, o]));
    let base: Row[] = [];
    if (source === 'server') {
      base = (library.data?.server ?? []).map((s) => ({ key: `server:${s.source}`, label: s.source, vietnamese: s.source, original: s.default }));
    } else if (source === 'web') {
      const viTexts = strings(viDictionary);
      const target = language === 'en' ? (webEnglish.data ?? {}) : viTexts;
      base = Object.keys(viTexts).sort().map((k) => ({ key: `web:${k}`, label: k, vietnamese: viTexts[k], original: target[k] ?? '' }));
    } else {
      const catalog = appTexts as Record<string, { vi: string; en: string }>;
      base = Object.keys(catalog).map((k) => ({ key: `app:${k}`, label: k, vietnamese: catalog[k].vi, original: catalog[k][language] }));
    }
    return base.map((r) => ({ ...r, override: overrides.get(r.key) }));
  }, [library.data, source, language, webEnglish.data]);

  const edited = rows.filter((r) => r.override?.value != null);
  const needle = search.trim().toLowerCase();
  const shown = (onlyEdited ? edited : rows).filter((r) =>
    !needle || [r.label, r.vietnamese, r.original, r.override?.value ?? ''].some((v) => v.toLowerCase().includes(needle)));

  const save = useApiMutation(
    ({ row, value }: { row: Row; value: string | null }) =>
      unwrap(api.PUT('/api/v1/Translation', {
        body: { language, key: row.key, value },
        headers: row.override ? ifMatch(row.override.rowVersion) : undefined,
      })),
    { invalidate: [['translation', language]], success: (d) => (d.value == null ? t.resetDone : t.saved), onSuccess: () => setEditing(null) },
  );

  const open = (row: Row) => {
    setEditing(row);
    form.setFieldsValue({ value: row.override?.value ?? row.original });
  };

  return (
    <Card title={t.title}>
      <Typography.Paragraph type="secondary">{t.hint}</Typography.Paragraph>
      <Space wrap style={{ marginBottom: 12 }}>
        <Segmented<Language> aria-label={t.language} value={language} onChange={setLanguage}
          options={[{ value: 'en', label: tx.language.en }, { value: 'vi', label: tx.language.vi }]} />
        <Segmented<Source> aria-label={t.source} value={source} onChange={setSource}
          options={(['server', 'web', 'app'] as const).map((value) => ({ value, label: t.sources[value] }))} />
        <Input.Search allowClear placeholder={t.search} aria-label={t.search} style={{ width: 320 }} onSearch={setSearch}
          onChange={(e) => !e.target.value && setSearch('')} />
        <Checkbox checked={onlyEdited} onChange={(e) => setOnlyEdited(e.target.checked)}>{t.onlyEdited}</Checkbox>
        <Typography.Text type="secondary">{t.total(shown.length, rows.length, edited.length)}</Typography.Text>
      </Space>
      {library.error && <Alert type="error" showIcon message={errorMessage(library.error)} style={{ marginBottom: 12 }} />}
      <Table<Row>
        rowKey="key"
        size="small"
        loading={library.isFetching || webEnglish.isFetching}
        dataSource={shown}
        pagination={{ pageSize: 50, showSizeChanger: true }}
        columns={[
          {
            title: t.key,
            dataIndex: 'label',
            width: '28%',
            render: (label: string) => <Typography.Text code={source !== 'server'} style={{ wordBreak: 'break-word' }}>{label}</Typography.Text>,
          },
          ...(source === 'server' || language === 'vi' ? [] : [{ title: t.vietnamese, dataIndex: 'vietnamese', width: '24%' }]),
          { title: t.default, dataIndex: 'original' },
          {
            title: t.current,
            render: (_, r) => r.override?.value != null
              ? <Space direction="vertical" size={0}><Tag color="blue">{t.edited}</Tag>{r.override.value}</Space>
              : <Typography.Text type="secondary">—</Typography.Text>,
          },
          {
            title: '',
            width: 160,
            render: (_, r) => (
              <Space>
                <Button size="small" onClick={() => open(r)}>{t.edit}</Button>
                {r.override?.value != null && (
                  <Popconfirm title={t.resetConfirm} onConfirm={() => save.mutate({ row: r, value: null })}>
                    <Button size="small" danger>{t.reset}</Button>
                  </Popconfirm>
                )}
              </Space>
            ),
          },
        ]}
      />
      <Modal
        open={editing !== null}
        title={t.editTitle}
        onCancel={() => setEditing(null)}
        onOk={() => form.submit()}
        okText={tx.common.save}
        confirmLoading={save.isPending}
        destroyOnHidden
      >
        {editing && (
          <Form form={form} layout="vertical" onFinish={(v) => save.mutate({ row: editing, value: v.value })}>
            <Typography.Paragraph><Typography.Text type="secondary">{t.key}: </Typography.Text>{editing.label}</Typography.Paragraph>
            <Typography.Paragraph><Typography.Text type="secondary">{t.default}: </Typography.Text>{editing.original}</Typography.Paragraph>
            {/\{\d+\}/.test(editing.original) && <Alert type="info" showIcon message={t.placeholders} style={{ marginBottom: 12 }} />}
            <Form.Item name="value" label={t.value} rules={[{ required: true, whitespace: true, message: t.valueRequired }]}>
              <Input.TextArea autoSize={{ minRows: 2, maxRows: 8 }} />
            </Form.Item>
          </Form>
        )}
      </Modal>
    </Card>
  );
}
