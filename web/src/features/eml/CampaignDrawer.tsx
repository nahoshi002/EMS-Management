import { PaperClipOutlined, PlusOutlined, SendOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, DatePicker, Descriptions, Drawer, Form, Input, List, Select, Space, Table, Tabs, Tag, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime, toIsoOffset } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useDepartmentOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton } from '@/shared/PageParts';
import { DocumentVersionSelect, EmployeeMultiSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { WorkflowProgressLine } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { HtmlPreview, textSnippet } from '@/shared/readable';
import { tx } from '@/i18n';

type Campaign = Schemas['EmailCampaignDto'];
type Recipient = Schemas['EmailRecipientDto'];
type Message = Schemas['EmailMessageDto'];
type Preview = Schemas['EmailPreviewDto'];
type MessageStatus = 'Queued' | 'Sending' | 'Retry_Scheduled' | 'Accepted_By_Provider' | 'Delivered' | 'Bounced' | 'Failed' | 'Unknown' | 'Cancelled';
type RecipientStatus = 'Included' | 'Removed' | 'Invalid_Address' | 'Duplicate' | 'Test';


/** Đếm theo trạng thái (object từ API) → các thẻ. */
function Counts({ value }: { value: unknown }) {
  if (!value || typeof value !== 'object') return null;
  return (
    <Space size={4} wrap>
      {Object.entries(value as Record<string, unknown>).map(([k, n]) => (
        <Tag key={k}>
          {tx.status[k] ?? k}: {String(n)}
        </Tag>
      ))}
    </Space>
  );
}

/** Biến {{TenBien}} trong tiêu đề + nội dung (cùng quy tắc tên với máy chủ, TemplateText). */
export function campaignVariables(...texts: (string | null | undefined)[]): string[] {
  const found = new Set<string>();
  for (const text of texts) for (const m of (text ?? '').matchAll(/\{\{\s*([A-Za-z][A-Za-z0-9_]{0,59})\s*\}\}/g)) found.add(m[1]);
  return [...found];
}

function parseValues(raw: string | null | undefined): Record<string, string> {
  if (!raw) return {};
  try {
    const parsed: unknown = JSON.parse(raw);
    return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? (parsed as Record<string, string>) : {};
  } catch {
    return {};
  }
}

/** Bỏ ô trống; không còn biến nào → null (máy chủ không ghi giá trị riêng). */
function cleanValues(values: Record<string, string | undefined> | undefined): Record<string, string> | null {
  const entries = Object.entries(values ?? {}).filter(([, v]) => v !== undefined && v !== null && String(v).trim() !== '');
  return entries.length ? Object.fromEntries(entries.map(([k, v]) => [k, String(v)])) : null;
}

/** Giá trị biến riêng: mỗi biến một ô (thay ô JSON – ui-gaps 2026-11-22). */
function VariableValueFields({ variables }: { variables: string[] }) {
  if (variables.length === 0) return <Typography.Text type="secondary">{tx.eml.noVariables}</Typography.Text>;
  return (
    <>
      {variables.map((name) => (
        <Form.Item key={name} name={['values', name]} label={`{{${name}}}`} style={{ marginBottom: 8 }}>
          <Input />
        </Form.Item>
      ))}
    </>
  );
}

export function CampaignDrawer({ campaignId, onClose }: { campaignId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const [editing, setEditing] = useState(false);
  const [scheduling, setScheduling] = useState(false);
  const key = ['campaign', 'detail', campaignId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Email_Campaign/{id}', { params: { path: { id: campaignId! } } })),
    enabled: campaignId !== null,
  });
  const c = q.data?.campaign;

  const act = useApiMutation(
    ({ x, action }: { x: Campaign; action: 'Approve' | 'Submit' | 'Cancel' }) => {
      const path = { params: { path: { id: x.id } } };
      if (action === 'Approve') return unwrap(api.POST('/api/v1/Email_Campaign/{id}/Approve', { ...path, headers: ifMatch(x.rowVersion) }));
      if (action === 'Submit') return unwrap(api.POST('/api/v1/Email_Campaign/{id}/Submit', path));
      return unwrap(api.POST('/api/v1/Email_Campaign/{id}/Cancel', { ...path, headers: ifMatch(x.rowVersion) }));
    },
    { invalidate: [['campaign'], ['workflowTask'], ['workflowProgress']] },
  );

  const editable = c && ['Draft', 'Frozen', 'Approved'].includes(c.status);

  return (
    <Drawer open={campaignId !== null} onClose={onClose} width={1040} destroyOnHidden title={c ? c.subject : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {c && q.data && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={tx.common.status}><StatusTag status={c.status} /></Descriptions.Item>
            <Descriptions.Item label={tx.eml.scheduleAt}>{formatDateTime(c.scheduledAt)}</Descriptions.Item>
            <Descriptions.Item label={tx.eml.recipients}><Counts value={q.data.recipients} /></Descriptions.Item>
            <Descriptions.Item label={tx.eml.messages}><Counts value={q.data.messages} /></Descriptions.Item>
          </Descriptions>
          <WorkflowProgressLine resourceType="Email_Campaign" resourceId={c.id} />
          <Space wrap>
            {editable && can(P.campaign.update) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
            {c.status === 'Draft' && can(P.campaign.approve) && (
              <ConfirmButton title={tx.eml.approveHint} onConfirm={() => act.mutate({ x: c, action: 'Approve' })}>{tx.eml.approve}</ConfirmButton>
            )}
            {c.status === 'Frozen' && can(P.campaign.submit) && (
              <SubmitButton resourceType="Email_Campaign" onConfirm={() => act.mutate({ x: c, action: 'Submit' })} />
            )}
            {c.status === 'Approved' && can(P.campaign.schedule) && (
              <Button size="small" type="primary" onClick={() => setScheduling(true)}>{tx.eml.schedule}</Button>
            )}
            {['Draft', 'Frozen', 'Approved', 'Scheduled'].includes(c.status) && can(P.campaign.cancel) && (
              <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => act.mutate({ x: c, action: 'Cancel' })}>{tx.shared.cancel}</ConfirmButton>
            )}
          </Space>
          {editable && c.status !== 'Draft' && <Alert type="info" showIcon message={tx.eml.approveHint} />}
          <Tabs
            items={[
              {
                key: 'content',
                label: tx.eml.content,
                children: (
                  <Space direction="vertical" style={{ width: '100%' }}>
                    <Typography.Text strong>{c.subject}</Typography.Text>
                    <HtmlPreview html={c.body} />
                  </Space>
                ),
              },
              { key: 'recipients', label: tx.eml.recipients, children: <RecipientsTab campaign={c} /> },
              { key: 'preview', label: tx.eml.preview, children: <PreviewTab campaign={c} /> },
              ...(can(P.emailMessage.read) ? [{ key: 'messages', label: tx.eml.messages, children: <MessagesTab campaign={c} /> }] : []),
            ]}
          />

          <FormModal<{ subject: string; body: string }>
            open={editing}
            width={760}
            title={tx.common.edit}
            initialValues={{ subject: c.subject, body: c.body }}
            extra={c.status !== 'Draft' ? <Alert type="warning" showIcon message={tx.eml.approveHint} style={{ marginBottom: 12 }} /> : undefined}
            versioned={{
              rowVersion: c.rowVersion,
              reload: async () => {
                const x = (await unwrap(api.GET('/api/v1/Email_Campaign/{id}', { params: { path: { id: c.id } } }))).campaign;
                return { values: { subject: x.subject, body: x.body }, rowVersion: x.rowVersion };
              },
              compare: [
                { name: 'subject', label: tx.eml.subject },
                { name: 'body', label: tx.eml.body, format: (v) => textSnippet(v) },
              ],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Email_Campaign/{id}', { params: { path: { id: c.id } }, body: v, headers: ifMatch(rv ?? c.rowVersion) }))}
            invalidate={[['campaign']]}
            onClose={() => setEditing(false)}
          >
            <Form.Item name="subject" label={tx.eml.subject} rules={required}><Input /></Form.Item>
            <Form.Item name="body" label={tx.eml.body} rules={required}><Input.TextArea rows={12} /></Form.Item>
            <Form.Item noStyle shouldUpdate={(a, b) => a.body !== b.body}>
            {({ getFieldValue }) => (
              <Form.Item label={tx.readable.livePreview} extra={tx.readable.bodyHint}>
                <HtmlPreview html={getFieldValue('body')} minHeight={120} />
              </Form.Item>
            )}
          </Form.Item>
          </FormModal>
          <FormModal<{ scheduledAt: Dayjs | null }>
            open={scheduling}
            title={tx.eml.schedule}
            onSubmit={(v) =>
              unwrap(api.POST('/api/v1/Email_Campaign/{id}/Schedule', {
                params: { path: { id: c.id } }, body: { scheduledAt: toIsoOffset(v.scheduledAt) }, headers: ifMatch(c.rowVersion),
              }))
            }
            invalidate={[['campaign']]}
            onClose={() => setScheduling(false)}
          >
            <Form.Item name="scheduledAt" label={tx.eml.scheduleAt}>
              <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} />
            </Form.Item>
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}

/** FR-EML-003/004/005: người nhận (nhân viên, đơn vị, địa chỉ ngoài), giá trị biến riêng, đính kèm. */
function RecipientsTab({ campaign }: { campaign: Campaign }) {
  const { can } = useAuth();
  const canUpdate = can(P.campaign.update) && campaign.status === 'Draft';
  const departments = useDepartmentOptions();
  const [status, setStatus] = useState<RecipientStatus>();
  const [adding, setAdding] = useState(false);
  const [valuesOf, setValuesOf] = useState<Recipient | null>(null);
  const variables = campaignVariables(campaign.subject, campaign.body);
  const [attaching, setAttaching] = useState(false);
  const [testing, setTesting] = useState(false);
  const key = ['campaign', 'recipients', campaign.id];

  const q = useQuery({
    queryKey: [...key, status],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Email_Campaign/{id}/Recipients', { params: { path: { id: campaign.id }, query: status ? { Status: status } : {} } })),
  });

  const remove = useApiMutation(
    (r: Recipient) => unwrap(api.POST('/api/v1/Email_Campaign/{id}/Recipients/{recipientId}/Remove', { params: { path: { id: campaign.id, recipientId: r.id } } })),
    { invalidate: [key, ['campaign', 'detail', campaign.id]] },
  );

  const recipientOptions = (q.data ?? []).filter((r) => r.status === 'Included').map((r) => ({ value: r.id, label: r.address }));

  return (
    <>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Select allowClear placeholder={tx.common.status} style={{ width: 180 }} value={status} onChange={setStatus}
            options={statusOptions(['Included', 'Removed', 'Invalid_Address', 'Duplicate', 'Test'])} />
        </div>
        <div className="ems-toolbar-actions">
          {can(P.campaign.testSend) && <Button icon={<SendOutlined />} onClick={() => setTesting(true)}>{tx.eml.testSend}</Button>}
          {canUpdate && <Button icon={<PaperClipOutlined />} onClick={() => setAttaching(true)}>{tx.eml.attachments}</Button>}
          {canUpdate && <Button type="primary" icon={<PlusOutlined />} onClick={() => setAdding(true)}>{tx.eml.addRecipients}</Button>}
        </div>
      </div>
      <ClientTable<Recipient>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={50}
        columns={[
          { title: tx.eml.address, dataIndex: 'address' },
          { title: tx.eml.employees, dataIndex: 'employeeId', render: (id: string | null) => <EmployeeName id={id} /> },
          {
            title: tx.eml.values, dataIndex: 'personalizationSnapshot', ellipsis: true,
            render: (raw: string | null) => Object.entries(parseValues(raw)).map(([k, v]) => `${k}: ${v}`).join(' · '),
          },
          { title: tx.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          {
            title: '',
            width: 170,
            render: (_, r) =>
              canUpdate && r.status === 'Included' && (
                <Space>
                  <Button size="small" onClick={() => setValuesOf(r)}>{tx.eml.values}</Button>
                  <ConfirmButton title={`${tx.eml.remove} ${r.address}?`} danger onConfirm={() => remove.mutate(r)}>{tx.eml.remove}</ConfirmButton>
                </Space>
              ),
          },
        ]}
      />

      <FormModal<{ employeeIds: string[]; departmentId: string | null; addresses: string; values?: Record<string, string> }>
        open={adding}
        width={680}
        title={tx.eml.addRecipients}
        onSubmit={async (v) => {
          const result = await unwrap(
            api.POST('/api/v1/Email_Campaign/{id}/Recipients', {
              params: { path: { id: campaign.id } },
              body: {
                employeeIds: v.employeeIds ?? [],
                departmentId: v.departmentId ?? null,
                addresses: (v.addresses ?? '').split(/[\r\n,;]+/).map((s) => s.trim()).filter(Boolean),
                values: cleanValues(v.values),
              },
            }),
          );
          return tx.eml.addResult(result.included, result.invalidAddress, result.duplicate);
        }}
        invalidate={[key, ['campaign', 'detail', campaign.id]]}
        onClose={() => setAdding(false)}
      >
        <Form.Item name="employeeIds" label={tx.eml.employees}>
          <EmployeeMultiSelect />
        </Form.Item>
        <Form.Item name="departmentId" label={tx.eml.departmentAll}>
          <Select allowClear showSearch filterOption={filterOption} options={departments.options} />
        </Form.Item>
        <Form.Item name="addresses" label={tx.eml.addresses}><Input.TextArea rows={3} /></Form.Item>
        <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>{tx.eml.values}: {tx.eml.valuesHint}</Typography.Paragraph>
        <VariableValueFields variables={variables} />
      </FormModal>

      <FormModal<{ values?: Record<string, string> }>
        open={valuesOf !== null}
        title={`${tx.eml.values} · ${valuesOf?.address ?? ''}`}
        initialValues={{ values: parseValues(valuesOf?.personalizationSnapshot) }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Email_Campaign/{id}/Recipients/{recipientId}/Values', {
            params: { path: { id: campaign.id, recipientId: valuesOf!.id } }, body: { values: cleanValues(v.values) ?? {} },
          }))
        }
        invalidate={[key]}
        onClose={() => setValuesOf(null)}
      >
        <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>{tx.eml.valuesHint}</Typography.Paragraph>
        <VariableValueFields variables={[...new Set([...variables, ...Object.keys(parseValues(valuesOf?.personalizationSnapshot))])]} />
      </FormModal>

      <FormModal<{ documentVersionId: string; recipientId: string | null }>
        open={attaching}
        title={tx.eml.attachments}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Email_Campaign/{id}/Attachments', {
            params: { path: { id: campaign.id } }, body: { documentVersionId: v.documentVersionId, recipientId: v.recipientId ?? null },
          }))
        }
        invalidate={[['campaign', 'detail', campaign.id]]}
        onClose={() => setAttaching(false)}
      >
        <Form.Item name="documentVersionId" label={tx.shared.documentVersion} rules={required}><DocumentVersionSelect /></Form.Item>
        <Form.Item name="recipientId" label={tx.eml.attachTo} extra={tx.eml.attachAll}>
          <Select allowClear showSearch filterOption={filterOption} options={recipientOptions} />
        </Form.Item>
      </FormModal>

      <FormModal<{ recipientId: string; address: string }>
        open={testing}
        title={tx.eml.testSend}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Email_Campaign/{id}/Test_Send', { params: { path: { id: campaign.id } }, body: v }))}
        onClose={() => setTesting(false)}
      >
        <Form.Item name="recipientId" label={tx.eml.recipients} rules={required}>
          <Select showSearch filterOption={filterOption} options={recipientOptions} />
        </Form.Item>
        <Form.Item name="address" label={tx.eml.testAddress} rules={[...required, { type: 'email' }]}><Input /></Form.Item>
      </FormModal>
    </>
  );
}

/** API-EML-07: xem trước từng người nhận – biến thiếu, tệp đính kèm. */
function PreviewTab({ campaign }: { campaign: Campaign }) {
  const [data, setData] = useState<Preview[] | null>(null);
  const preview = useApiMutation(
    () => unwrap(api.POST('/api/v1/Email_Campaign/{id}/Preview', { params: { path: { id: campaign.id } }, body: null })),
    { onSuccess: setData, success: tx.eml.preview },
  );
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Button onClick={() => preview.mutate(undefined)} loading={preview.isPending}>{tx.eml.preview}</Button>
      {data && (
        <List
          bordered
          dataSource={data}
          pagination={{ pageSize: 5, hideOnSinglePage: true }}
          renderItem={(p) => (
            <List.Item>
              <Space direction="vertical" style={{ width: '100%' }}>
                <Space wrap>
                  <Typography.Text strong>{p.address}</Typography.Text>
                  {p.missingVariables.map((m) => <Tag key={m} color="red">{tx.eml.missing}: {m}</Tag>)}
                  {p.attachments.map((a) => <Tag key={a}>{a}</Tag>)}
                </Space>
                <Typography.Text>{p.subject}</Typography.Text>
                <HtmlPreview html={p.body} />
              </Space>
            </List.Item>
          )}
        />
      )}
    </Space>
  );
}

/** FR-EML-010/011, SQ08: thư từng người, các lần gửi; thư Unknown phải đối soát, không tự gửi lại. */
function MessagesTab({ campaign }: { campaign: Campaign }) {
  const { can } = useAuth();
  const list = useListState(20);
  const [status, setStatus] = useState<MessageStatus>();
  const [reconciling, setReconciling] = useState<Message | null>(null);
  const key = ['campaign', 'messages', campaign.id];

  const q = useQuery({
    queryKey: [...key, list.query, status],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Email_Campaign/{id}/Messages', {
        params: { path: { id: campaign.id }, query: { ...list.query, ...(status ? { Status: status } : {}) } },
      })),
  });

  return (
    <>
      <Space style={{ marginBottom: 12 }}>
        <Select allowClear placeholder={tx.common.status} style={{ width: 220 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
          options={statusOptions(['Queued', 'Sending', 'Retry_Scheduled', 'Accepted_By_Provider', 'Delivered', 'Bounced', 'Failed', 'Unknown', 'Cancelled'])} />
      </Space>
      <Table<Message>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        expandable={{ expandedRowRender: (m) => <Attempts messageId={m.id} /> }}
        columns={list.columns([
          { title: tx.eml.subject, dataIndex: 'renderedSubject', ellipsis: true },
          { title: tx.common.status, dataIndex: 'status', width: 200, render: (s: string) => <StatusTag status={s} /> },
          { title: tx.common.updatedAt, width: 150, render: (_, m) => formatDateTime(m.updatedAt ?? m.createdAt) },
          {
            title: '',
            width: 110,
            render: (_, m) =>
              m.status === 'Unknown' && can(P.emailMessage.reconcile) && (
                <Button size="small" danger onClick={() => setReconciling(m)}>{tx.eml.reconcile}</Button>
              ),
          },
        ], q.data)}
      />
      <FormModal<{ outcome: string; reason: string }>
        open={reconciling !== null}
        title={tx.eml.reconcile}
        extra={<Alert type="warning" showIcon message={tx.eml.reconcileHint} style={{ marginBottom: 12 }} />}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Email_Message/{id}/Reconcile', {
            params: { path: { id: reconciling!.id } }, body: v, headers: ifMatch(reconciling!.rowVersion),
          }))
        }
        invalidate={[key, ['campaign', 'detail', campaign.id]]}
        onClose={() => setReconciling(null)}
      >
        <Form.Item name="outcome" label={tx.eml.outcome} rules={required}>
          <Select options={Object.entries(tx.eml.outcomes).map(([value, label]) => ({ value, label }))} />
        </Form.Item>
        <Form.Item name="reason" label={tx.shared.reason} rules={[{ required: true, whitespace: true, message: tx.common.required }]}>
          <Input.TextArea rows={3} />
        </Form.Item>
      </FormModal>
    </>
  );
}

/** Các lần gửi một thư (dùng ở thẻ Thư đã tạo và màn Hàng chờ email). */
export function Attempts({ messageId }: { messageId: string }) {
  const q = useQuery({
    queryKey: ['emailMessage', 'attempts', messageId],
    queryFn: () => unwrap(api.GET('/api/v1/Email_Message/{id}/Attempts', { params: { path: { id: messageId } } })),
  });
  return (
    <ClientTable
      rowKey="id"
      size="small"
      loading={q.isFetching}
      dataSource={q.data ?? []}
      columns={[
        { title: '#', dataIndex: 'attemptNumber', width: 50 },
        { title: tx.eml.attempts, dataIndex: 'occurredAt', width: 150, render: formatDateTime },
        { title: tx.shared.result, dataIndex: 'result', width: 160, render: (s: string) => <StatusTag status={s} /> },
        { title: tx.labels.ma, dataIndex: 'providerResponseCode', width: 100 },
        { title: tx.shared.note, dataIndex: 'errorSummary' },
      ]}
    />
  );
}
