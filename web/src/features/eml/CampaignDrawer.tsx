import { PaperClipOutlined, PlusOutlined, SendOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, DatePicker, Descriptions, Drawer, Form, Input, List, Select, Space, Table, Tabs, Tag, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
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

type Campaign = Schemas['EmailCampaignDto'];
type Recipient = Schemas['EmailRecipientDto'];
type Message = Schemas['EmailMessageDto'];
type Preview = Schemas['EmailPreviewDto'];
type MessageStatus = 'Queued' | 'Sending' | 'Retry_Scheduled' | 'Accepted_By_Provider' | 'Delivered' | 'Bounced' | 'Failed' | 'Unknown' | 'Cancelled';
type RecipientStatus = 'Included' | 'Removed' | 'Invalid_Address' | 'Duplicate' | 'Test';

const required = [{ required: true, message: vi.common.required }];

/** Đếm theo trạng thái (object từ API) → các thẻ. */
function Counts({ value }: { value: unknown }) {
  if (!value || typeof value !== 'object') return null;
  return (
    <Space size={4} wrap>
      {Object.entries(value as Record<string, unknown>).map(([k, n]) => (
        <Tag key={k}>
          {vi.status[k] ?? k}: {String(n)}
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
  if (variables.length === 0) return <Typography.Text type="secondary">{vi.eml.noVariables}</Typography.Text>;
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
    <Drawer open={campaignId !== null} onClose={onClose} width={1040} destroyOnHidden title={c ? c.subject : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {c && q.data && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={vi.common.status}><StatusTag status={c.status} /></Descriptions.Item>
            <Descriptions.Item label={vi.eml.scheduleAt}>{formatDateTime(c.scheduledAt)}</Descriptions.Item>
            <Descriptions.Item label={vi.eml.recipients}><Counts value={q.data.recipients} /></Descriptions.Item>
            <Descriptions.Item label={vi.eml.messages}><Counts value={q.data.messages} /></Descriptions.Item>
          </Descriptions>
          <WorkflowProgressLine resourceType="Email_Campaign" resourceId={c.id} />
          <Space wrap>
            {editable && can(P.campaign.update) && <Button size="small" onClick={() => setEditing(true)}>{vi.common.edit}</Button>}
            {c.status === 'Draft' && can(P.campaign.approve) && (
              <ConfirmButton title={vi.eml.approveHint} onConfirm={() => act.mutate({ x: c, action: 'Approve' })}>{vi.eml.approve}</ConfirmButton>
            )}
            {c.status === 'Frozen' && can(P.campaign.submit) && (
              <SubmitButton resourceType="Email_Campaign" onConfirm={() => act.mutate({ x: c, action: 'Submit' })} />
            )}
            {c.status === 'Approved' && can(P.campaign.schedule) && (
              <Button size="small" type="primary" onClick={() => setScheduling(true)}>{vi.eml.schedule}</Button>
            )}
            {['Draft', 'Frozen', 'Approved', 'Scheduled'].includes(c.status) && can(P.campaign.cancel) && (
              <ConfirmButton title={`${vi.shared.cancel}?`} danger onConfirm={() => act.mutate({ x: c, action: 'Cancel' })}>{vi.shared.cancel}</ConfirmButton>
            )}
          </Space>
          {editable && c.status !== 'Draft' && <Alert type="info" showIcon message={vi.eml.approveHint} />}
          <Tabs
            items={[
              {
                key: 'content',
                label: vi.eml.content,
                children: (
                  <Space direction="vertical" style={{ width: '100%' }}>
                    <Typography.Text strong>{c.subject}</Typography.Text>
                    <Typography.Paragraph style={{ whiteSpace: 'pre-wrap' }}>{c.body}</Typography.Paragraph>
                  </Space>
                ),
              },
              { key: 'recipients', label: vi.eml.recipients, children: <RecipientsTab campaign={c} /> },
              { key: 'preview', label: vi.eml.preview, children: <PreviewTab campaign={c} /> },
              ...(can(P.emailMessage.read) ? [{ key: 'messages', label: vi.eml.messages, children: <MessagesTab campaign={c} /> }] : []),
            ]}
          />

          <FormModal<{ subject: string; body: string }>
            open={editing}
            width={760}
            title={vi.common.edit}
            initialValues={{ subject: c.subject, body: c.body }}
            extra={c.status !== 'Draft' ? <Alert type="warning" showIcon message={vi.eml.approveHint} style={{ marginBottom: 12 }} /> : undefined}
            versioned={{
              rowVersion: c.rowVersion,
              reload: async () => {
                const x = (await unwrap(api.GET('/api/v1/Email_Campaign/{id}', { params: { path: { id: c.id } } }))).campaign;
                return { values: { subject: x.subject, body: x.body }, rowVersion: x.rowVersion };
              },
              compare: [
                { name: 'subject', label: vi.eml.subject },
                { name: 'body', label: vi.eml.body, format: (v) => (v ? `${String(v).slice(0, 120)}${String(v).length > 120 ? '…' : ''}` : '—') },
              ],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Email_Campaign/{id}', { params: { path: { id: c.id } }, body: v, headers: ifMatch(rv ?? c.rowVersion) }))}
            invalidate={[['campaign']]}
            onClose={() => setEditing(false)}
          >
            <Form.Item name="subject" label={vi.eml.subject} rules={required}><Input /></Form.Item>
            <Form.Item name="body" label={vi.eml.body} rules={required}><Input.TextArea rows={12} /></Form.Item>
          </FormModal>
          <FormModal<{ scheduledAt: Dayjs | null }>
            open={scheduling}
            title={vi.eml.schedule}
            onSubmit={(v) =>
              unwrap(api.POST('/api/v1/Email_Campaign/{id}/Schedule', {
                params: { path: { id: c.id } }, body: { scheduledAt: toIsoOffset(v.scheduledAt) }, headers: ifMatch(c.rowVersion),
              }))
            }
            invalidate={[['campaign']]}
            onClose={() => setScheduling(false)}
          >
            <Form.Item name="scheduledAt" label={vi.eml.scheduleAt}>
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
          <Select allowClear placeholder={vi.common.status} style={{ width: 180 }} value={status} onChange={setStatus}
            options={statusOptions(['Included', 'Removed', 'Invalid_Address', 'Duplicate', 'Test'])} />
        </div>
        <div className="ems-toolbar-actions">
          {can(P.campaign.testSend) && <Button icon={<SendOutlined />} onClick={() => setTesting(true)}>{vi.eml.testSend}</Button>}
          {canUpdate && <Button icon={<PaperClipOutlined />} onClick={() => setAttaching(true)}>{vi.eml.attachments}</Button>}
          {canUpdate && <Button type="primary" icon={<PlusOutlined />} onClick={() => setAdding(true)}>{vi.eml.addRecipients}</Button>}
        </div>
      </div>
      <Table<Recipient>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        columns={[
          { title: vi.eml.address, dataIndex: 'address' },
          { title: vi.eml.employees, dataIndex: 'employeeId', render: (id: string | null) => <EmployeeName id={id} /> },
          {
            title: vi.eml.values, dataIndex: 'personalizationSnapshot', ellipsis: true,
            render: (raw: string | null) => Object.entries(parseValues(raw)).map(([k, v]) => `${k}: ${v}`).join(' · '),
          },
          { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          {
            title: '',
            width: 170,
            render: (_, r) =>
              canUpdate && r.status === 'Included' && (
                <Space>
                  <Button size="small" onClick={() => setValuesOf(r)}>{vi.eml.values}</Button>
                  <ConfirmButton title={`${vi.eml.remove} ${r.address}?`} danger onConfirm={() => remove.mutate(r)}>{vi.eml.remove}</ConfirmButton>
                </Space>
              ),
          },
        ]}
      />

      <FormModal<{ employeeIds: string[]; departmentId: string | null; addresses: string; values?: Record<string, string> }>
        open={adding}
        width={680}
        title={vi.eml.addRecipients}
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
          return vi.eml.addResult(result.included, result.invalidAddress, result.duplicate);
        }}
        invalidate={[key, ['campaign', 'detail', campaign.id]]}
        onClose={() => setAdding(false)}
      >
        <Form.Item name="employeeIds" label={vi.eml.employees}>
          <EmployeeMultiSelect />
        </Form.Item>
        <Form.Item name="departmentId" label={vi.eml.departmentAll}>
          <Select allowClear showSearch filterOption={filterOption} options={departments.options} />
        </Form.Item>
        <Form.Item name="addresses" label={vi.eml.addresses}><Input.TextArea rows={3} /></Form.Item>
        <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>{vi.eml.values}: {vi.eml.valuesHint}</Typography.Paragraph>
        <VariableValueFields variables={variables} />
      </FormModal>

      <FormModal<{ values?: Record<string, string> }>
        open={valuesOf !== null}
        title={`${vi.eml.values} · ${valuesOf?.address ?? ''}`}
        initialValues={{ values: parseValues(valuesOf?.personalizationSnapshot) }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Email_Campaign/{id}/Recipients/{recipientId}/Values', {
            params: { path: { id: campaign.id, recipientId: valuesOf!.id } }, body: { values: cleanValues(v.values) ?? {} },
          }))
        }
        invalidate={[key]}
        onClose={() => setValuesOf(null)}
      >
        <Typography.Paragraph type="secondary" style={{ marginBottom: 8 }}>{vi.eml.valuesHint}</Typography.Paragraph>
        <VariableValueFields variables={[...new Set([...variables, ...Object.keys(parseValues(valuesOf?.personalizationSnapshot))])]} />
      </FormModal>

      <FormModal<{ documentVersionId: string; recipientId: string | null }>
        open={attaching}
        title={vi.eml.attachments}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Email_Campaign/{id}/Attachments', {
            params: { path: { id: campaign.id } }, body: { documentVersionId: v.documentVersionId, recipientId: v.recipientId ?? null },
          }))
        }
        invalidate={[['campaign', 'detail', campaign.id]]}
        onClose={() => setAttaching(false)}
      >
        <Form.Item name="documentVersionId" label={vi.shared.documentVersion} rules={required}><DocumentVersionSelect /></Form.Item>
        <Form.Item name="recipientId" label={vi.eml.attachTo} extra={vi.eml.attachAll}>
          <Select allowClear showSearch filterOption={filterOption} options={recipientOptions} />
        </Form.Item>
      </FormModal>

      <FormModal<{ recipientId: string; address: string }>
        open={testing}
        title={vi.eml.testSend}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Email_Campaign/{id}/Test_Send', { params: { path: { id: campaign.id } }, body: v }))}
        onClose={() => setTesting(false)}
      >
        <Form.Item name="recipientId" label={vi.eml.recipients} rules={required}>
          <Select showSearch filterOption={filterOption} options={recipientOptions} />
        </Form.Item>
        <Form.Item name="address" label={vi.eml.testAddress} rules={[...required, { type: 'email' }]}><Input /></Form.Item>
      </FormModal>
    </>
  );
}

/** API-EML-07: xem trước từng người nhận – biến thiếu, tệp đính kèm. */
function PreviewTab({ campaign }: { campaign: Campaign }) {
  const [data, setData] = useState<Preview[] | null>(null);
  const preview = useApiMutation(
    () => unwrap(api.POST('/api/v1/Email_Campaign/{id}/Preview', { params: { path: { id: campaign.id } }, body: null })),
    { onSuccess: setData, success: vi.eml.preview },
  );
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Button onClick={() => preview.mutate(undefined)} loading={preview.isPending}>{vi.eml.preview}</Button>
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
                  {p.missingVariables.map((m) => <Tag key={m} color="red">{vi.eml.missing}: {m}</Tag>)}
                  {p.attachments.map((a) => <Tag key={a}>{a}</Tag>)}
                </Space>
                <Typography.Text>{p.subject}</Typography.Text>
                <Typography.Paragraph style={{ whiteSpace: 'pre-wrap', marginBottom: 0 }} type="secondary">{p.body}</Typography.Paragraph>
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
        <Select allowClear placeholder={vi.common.status} style={{ width: 220 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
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
          { title: vi.eml.subject, dataIndex: 'renderedSubject', ellipsis: true },
          { title: vi.common.status, dataIndex: 'status', width: 200, render: (s: string) => <StatusTag status={s} /> },
          { title: vi.common.updatedAt, width: 150, render: (_, m) => formatDateTime(m.updatedAt ?? m.createdAt) },
          {
            title: '',
            width: 110,
            render: (_, m) =>
              m.status === 'Unknown' && can(P.emailMessage.reconcile) && (
                <Button size="small" danger onClick={() => setReconciling(m)}>{vi.eml.reconcile}</Button>
              ),
          },
        ], q.data)}
      />
      <FormModal<{ outcome: string; reason: string }>
        open={reconciling !== null}
        title={vi.eml.reconcile}
        extra={<Alert type="warning" showIcon message={vi.eml.reconcileHint} style={{ marginBottom: 12 }} />}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Email_Message/{id}/Reconcile', {
            params: { path: { id: reconciling!.id } }, body: v, headers: ifMatch(reconciling!.rowVersion),
          }))
        }
        invalidate={[key, ['campaign', 'detail', campaign.id]]}
        onClose={() => setReconciling(null)}
      >
        <Form.Item name="outcome" label={vi.eml.outcome} rules={required}>
          <Select options={Object.entries(vi.eml.outcomes).map(([value, label]) => ({ value, label }))} />
        </Form.Item>
        <Form.Item name="reason" label={vi.shared.reason} rules={[{ required: true, whitespace: true, message: vi.common.required }]}>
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
    <Table
      rowKey="id"
      size="small"
      loading={q.isFetching}
      dataSource={q.data ?? []}
      pagination={false}
      columns={[
        { title: '#', dataIndex: 'attemptNumber', width: 50 },
        { title: vi.eml.attempts, dataIndex: 'occurredAt', width: 150, render: formatDateTime },
        { title: vi.shared.result, dataIndex: 'result', width: 160, render: (s: string) => <StatusTag status={s} /> },
        { title: vi.labels.ma, dataIndex: 'providerResponseCode', width: 100 },
        { title: vi.shared.note, dataIndex: 'errorSummary' },
      ]}
    />
  );
}
