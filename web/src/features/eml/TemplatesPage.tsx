import { useQuery } from '@tanstack/react-query';
import { Button, Card, Drawer, Form, Input, Select, Space, Table, Tag } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { ConfirmButton, ListToolbar } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { HtmlPreview, textSnippet } from '@/shared/readable';
import { tx } from '@/i18n';

type Template = Schemas['EmailTemplateDto'];
type Version = Schemas['EmailTemplateVersionDto'];
type VersionValues = { subject: string; body: string; allowedVariables: string[] };


/** Biến cho phép lưu dạng chuỗi (JSON mảng hoặc phân tách dấu phẩy) → mảng. */
export function parseVariables(raw: string | null | undefined): string[] {
  if (!raw) return [];
  try {
    const parsed: unknown = JSON.parse(raw);
    if (Array.isArray(parsed)) return parsed.map(String);
  } catch {
    /* không phải JSON */
  }
  return raw.split(/[,;\s]+/).filter(Boolean);
}

/** API-EML-11/12: mẫu email có phiên bản; bản đã phát hành không sửa, phát hành bản mới thì bản cũ ngừng dùng. */
export function TemplatesPage() {
  const { can } = useAuth();
  const canManage = can(P.emailTemplate.manage);
  const list = useListState();
  const [status, setStatus] = useState<'Active' | 'Inactive'>();
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);

  const q = useQuery({
    queryKey: ['emailTemplate', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Email_Template', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });

  const toggle = useApiMutation(
    (t: Template) =>
      unwrap(api.POST('/api/v1/Email_Template/{id}/Status', {
        params: { path: { id: t.id } }, body: { status: t.status === 'Active' ? 'Inactive' : 'Active' }, headers: ifMatch(t.rowVersion),
      })),
    { invalidate: [['emailTemplate']] },
  );

  return (
    <Card title={tx.eml.templates}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Email_Template" exportParams={{ ...list.query, Status: status }}
        onCreate={canManage ? () => setCreating(true) : undefined}
        filters={
          <Select allowClear placeholder={tx.common.status} style={{ width: 160 }} options={statusOptions(['Active', 'Inactive'])} value={status}
            onChange={(v) => { setStatus(v); list.resetPage(); }} />
        }
      />
      <Table<Template>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.common.code, dataIndex: 'code', width: 180 },
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.eml.moduleCode, dataIndex: 'moduleCode', width: 110 },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.common.actions,
            width: 220,
            render: (_, t) => (
              <Space>
                <Button size="small" onClick={() => setViewing(t.id)}>{tx.eml.versions}</Button>
                {canManage && (
                  <ConfirmButton title={`${t.status === 'Active' ? tx.common.deactivate : tx.common.activate} ${t.code}?`}
                    danger={t.status === 'Active'} onConfirm={() => toggle.mutate(t)}>
                    {t.status === 'Active' ? tx.common.deactivate : tx.common.activate}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ], q.data)}
      />
      <FormModal<Schemas['CreateEmailTemplateRequest']>
        open={creating}
        title={`${tx.common.create} ${tx.eml.templates.toLowerCase()}`}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Email_Template', { body: v }))}
        invalidate={[['emailTemplate']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="code" label={tx.common.code} rules={[...required, { max: 100 }]}><Input /></Form.Item>
        <Form.Item name="name" label={tx.common.name} rules={[...required, { max: 255 }]}><Input /></Form.Item>
        <Form.Item name="moduleCode" label={tx.eml.moduleCode} rules={[...required, { max: 20 }]} extra={tx.labels.maPhanHeDungMauVi}>
          <Input />
        </Form.Item>
      </FormModal>
      <TemplateDrawer templateId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function TemplateDrawer({ templateId, onClose }: { templateId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const canManage = can(P.emailTemplate.manage);
  const [editing, setEditing] = useState<Version | null | undefined>(undefined);
  const key = ['emailTemplate', 'detail', templateId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Email_Template/{id}', { params: { path: { id: templateId! } } })),
    enabled: templateId !== null,
  });

  const activate = useApiMutation(
    (v: Version) => unwrap(api.POST('/api/v1/Email_Template_Version/{id}/Activate', { params: { path: { id: v.id } }, headers: ifMatch(v.rowVersion) })),
    { invalidate: [key] },
  );

  const t = q.data?.template;
  return (
    <Drawer open={templateId !== null} onClose={onClose} width={960} destroyOnHidden title={t ? `${t.code} · ${t.name}` : tx.common.loading}
      extra={canManage && <Button type="primary" onClick={() => setEditing(null)}>{tx.eml.newVersion}</Button>}>
      <ClientTable<Version>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={[...(q.data?.versions ?? [])].sort((a, b) => b.versionNumber - a.versionNumber)}
        expandable={{
          expandedRowRender: (v) => (
            <HtmlPreview html={v.body} />
          ),
        }}
        columns={[
          { title: tx.eqc.version, dataIndex: 'versionNumber', width: 90 },
          { title: tx.eml.subject, dataIndex: 'subject' },
          {
            title: tx.eml.allowedVariables,
            dataIndex: 'allowedVariables',
            render: (raw: string) => <Space size={4} wrap>{parseVariables(raw).map((x) => <Tag key={x}>{x}</Tag>)}</Space>,
          },
          { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
          { title: tx.common.updatedAt, width: 140, render: (_, v) => formatDateTime(v.updatedAt ?? v.createdAt) },
          {
            title: '',
            width: 180,
            render: (_, v) =>
              canManage && v.status === 'Draft' && (
                <Space>
                  <Button size="small" onClick={() => setEditing(v)}>{tx.common.edit}</Button>
                  <ConfirmButton title={`${tx.eml.activateVersion} v${v.versionNumber}?`} onConfirm={() => activate.mutate(v)}>
                    {tx.eml.activateVersion}
                  </ConfirmButton>
                </Space>
              ),
          },
        ]}
      />
      {templateId && (
        <FormModal<VersionValues>
          open={editing !== undefined}
          width={760}
          title={editing ? `${tx.common.edit} v${editing.versionNumber}` : tx.eml.newVersion}
          initialValues={editing ? { subject: editing.subject, body: editing.body, allowedVariables: parseVariables(editing.allowedVariables) } : { allowedVariables: [] }}
          versioned={editing ? {
            rowVersion: editing.rowVersion,
            reload: async () => {
              const x = (await unwrap(api.GET('/api/v1/Email_Template/{id}', { params: { path: { id: templateId } } }))).versions.find((y) => y.id === editing.id);
              if (!x) throw new Error(tx.common.notFound);
              return { values: { subject: x.subject, body: x.body, allowedVariables: parseVariables(x.allowedVariables) }, rowVersion: x.rowVersion };
            },
            compare: [
              { name: 'subject', label: tx.eml.subject },
              { name: 'body', label: tx.eml.body, format: (v) => textSnippet(v) },
              { name: 'allowedVariables', label: tx.eml.allowedVariables, format: (v) => (Array.isArray(v) && v.length ? v.join(', ') : '—') },
            ],
          } : undefined}
          onSubmit={(v, rv) => {
            const body = { emailTemplateId: templateId, subject: v.subject, body: v.body, allowedVariables: v.allowedVariables };
            return editing
              ? unwrap(api.PATCH('/api/v1/Email_Template_Version/{id}', { params: { path: { id: editing.id } }, body, headers: ifMatch(rv ?? editing.rowVersion) }))
              : unwrap(api.POST('/api/v1/Email_Template_Version', { body }));
          }}
          invalidate={[key]}
          onClose={() => setEditing(undefined)}
        >
          <Form.Item name="subject" label={tx.eml.subject} rules={required}><Input /></Form.Item>
          <Form.Item name="allowedVariables" label={tx.eml.allowedVariables} extra={tx.eml.variablesHint}>
            <Select mode="tags" tokenSeparators={[',', ' ']} open={false} />
          </Form.Item>
          <Form.Item name="body" label={tx.eml.body} rules={required}><Input.TextArea rows={12} /></Form.Item>
          <Form.Item noStyle shouldUpdate={(a, b) => a.body !== b.body}>
            {({ getFieldValue }) => (
              <Form.Item label={tx.readable.livePreview} extra={tx.readable.bodyHint}>
                <HtmlPreview html={getFieldValue('body')} minHeight={120} />
              </Form.Item>
            )}
          </Form.Item>
        </FormModal>
      )}
    </Drawer>
  );
}
