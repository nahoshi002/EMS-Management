import { PaperClipOutlined, PlusOutlined, UploadOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, Button, Card, Descriptions, Empty, Form, Input, List, Rate, Result, Select, Space, Table, Tag, Timeline, Typography, Upload, type UploadFile } from 'antd';
import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api, downloadFile, ifMatch, rawFetch, unwrap, type Schemas } from '@/api/client';
import { ApiError, errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useApiMutation } from '@/shared/useApiMutation';

const required = [{ required: true, message: vi.common.required }];
const statusColor: Record<string, string> = {
  Draft: 'default', Received: 'blue', In_Progress: 'processing', Pending_Approval: 'processing', Waiting_Info: 'warning', Resolved: 'success', Closed: 'default',
};

export function PortalStatus({ status }: { status: string }) {
  return <Tag color={statusColor[status] ?? 'default'}>{vi.portal.statuses[status] ?? status}</Tag>;
}

/** Tài khoản chưa gắn người liên hệ (403 *_PORTAL_NOT_LINKED) → hướng dẫn liên hệ đơn vị thay vì báo lỗi chung. */
function PortalError({ error }: { error: unknown }) {
  if (error instanceof ApiError && error.status === 403) return <Result status="403" title={vi.portal.notLinked} />;
  return <Alert type="error" showIcon message={errorMessage(error)} />;
}

async function uploadPortalFile(caseId: string, file: File) {
  const form = new FormData();
  form.append('file', file);
  await rawFetch(`/api/v1/Portal/Case/${caseId}/Attachment`, { method: 'POST', body: form });
}

/** Cổng EXT: danh sách hồ sơ của tổ chức (hồ sơ hạn chế chỉ hồ sơ mình gửi) và gửi hồ sơ mới. */
export function PortalCasesPage() {
  const navigate = useNavigate();
  const [creating, setCreating] = useState(false);
  const [files, setFiles] = useState<UploadFile[]>([]);
  const q = useQuery({ queryKey: ['portal', 'cases'], queryFn: () => unwrap(api.GET('/api/v1/Portal/Case', { params: { query: {} } })) });
  const options = useQuery({ queryKey: ['portal', 'options'], queryFn: () => unwrap(api.GET('/api/v1/Portal/Case/Options')), enabled: creating });

  if (q.error) return <PortalError error={q.error} />;
  return (
    <Card
      title={vi.portal.cases}
      extra={<Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>{vi.portal.newCase}</Button>}
    >
      <Table<Schemas['PortalCaseListItemDto']>
        rowKey="id"
        size="middle"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        onRow={(r) => ({ onClick: () => navigate(`/portal/cases/${r.id}`), style: { cursor: 'pointer' } })}
        columns={[
          { title: vi.cs.number, dataIndex: 'number', render: (v: string, r) => <Space>{v}{r.submittedByMe && <Tag>{vi.portal.submittedByMe}</Tag>}</Space> },
          { title: vi.portal.type, dataIndex: 'type' },
          { title: vi.common.status, dataIndex: 'status', render: (s: string) => <PortalStatus status={s} /> },
          { title: vi.common.createdAt, dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
        ]}
      />
      <FormModal<{ type: string; content: string }>
        open={creating}
        width={680}
        title={vi.portal.newCase}
        okText={vi.portal.send}
        success={vi.portal.sent}
        onSubmit={async (v) => {
          const created = await unwrap(api.POST('/api/v1/Portal/Case', { body: { type: v.type, content: v.content } }));
          for (const f of files) if (f.originFileObj) await uploadPortalFile(created.id, f.originFileObj);
          setFiles([]);
          navigate(`/portal/cases/${created.id}`);
          return created;
        }}
        invalidate={[['portal']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="type" label={vi.portal.type} rules={required}>
          <Select loading={options.isFetching} options={(options.data?.types ?? []).map((t) => ({ value: t, label: t }))} />
        </Form.Item>
        <Form.Item name="content" label={vi.portal.content} rules={required} extra={vi.portal.contentHint}><Input.TextArea rows={5} /></Form.Item>
        <Form.Item label={vi.portal.attachOptional}>
          <Upload multiple fileList={files} beforeUpload={() => false} onChange={(e) => setFiles(e.fileList)}>
            <Button icon={<UploadOutlined />}>{vi.portal.attachFile}</Button>
          </Upload>
        </Form.Item>
      </FormModal>
    </Card>
  );
}

/** Chi tiết phần công khai: trao đổi, tệp, bổ sung khi đơn vị yêu cầu, đánh giá sau khi đóng. */
export function PortalCaseDetailPage() {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  const [form] = Form.useForm<{ content: string }>();
  const [feedbackOpen, setFeedbackOpen] = useState(false);
  const [uploading, setUploading] = useState(false);
  const q = useQuery({
    queryKey: ['portal', 'case', id],
    queryFn: () => unwrap(api.GET('/api/v1/Portal/Case/{id}', { params: { path: { id: id! } } })),
    enabled: !!id,
  });
  const d = q.data;
  const send = useApiMutation(
    (content: string) => unwrap(api.POST('/api/v1/Portal/Case/{id}/Message', { params: { path: { id: d!.id } }, body: { content }, headers: ifMatch(d!.rowVersion) })),
    { invalidate: [['portal']], onSuccess: () => form.resetFields() },
  );

  if (q.error) return <PortalError error={q.error} />;
  if (!d) return <Card loading />;

  const upload = async (file: File) => {
    setUploading(true);
    try {
      await uploadPortalFile(d.id, file);
      await queryClient.invalidateQueries({ queryKey: ['portal'] });
      message.success(vi.common.done);
    } catch (e) {
      message.error(errorMessage(e), 6);
    } finally {
      setUploading(false);
    }
  };

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Button type="link" style={{ padding: 0 }} onClick={() => navigate('/portal')}>← {vi.portal.back}</Button>
      <Card title={`${vi.cs.number} ${d.number}`} extra={<PortalStatus status={d.status} />}>
        <Descriptions size="small" column={3}>
          <Descriptions.Item label={vi.portal.type}>{d.type}</Descriptions.Item>
          <Descriptions.Item label={vi.common.createdAt}>{formatDateTime(d.createdAt)}</Descriptions.Item>
          {d.submittedByMe && <Descriptions.Item label=""><Tag>{vi.portal.submittedByMe}</Tag></Descriptions.Item>}
        </Descriptions>
      </Card>
      {d.waitingForInfo && <Alert type="warning" showIcon message={vi.portal.waitingAlert} />}

      <Card title={vi.cs.activities}>
        <Timeline
          items={d.activities.map((a: Schemas['PortalActivityDto']) => ({
            color: a.fromCustomer ? 'green' : 'blue',
            children: (
              <>
                <div style={{ color: '#888', fontSize: 12 }}>
                  {formatDateTime(a.occurredAt)} · {a.fromCustomer ? (a.authorName ?? vi.portal.customerSide) : vi.portal.unitSide} · {vi.portal.activityTypes[a.type] ?? a.type}
                </div>
                <div style={{ whiteSpace: 'pre-wrap' }}>{a.content}</div>
              </>
            ),
          }))}
        />
        {d.canAddInfo ? (
          <Form form={form} layout="vertical" onFinish={(v) => send.mutate(v.content)}>
            <Form.Item name="content" label={vi.portal.reply} rules={required}><Input.TextArea rows={3} /></Form.Item>
            <Space>
              <Button type="primary" htmlType="submit" loading={send.isPending}>{vi.portal.send}</Button>
              <Upload showUploadList={false} beforeUpload={(f) => { void upload(f); return false; }}>
                <Button icon={<UploadOutlined />} loading={uploading}>{vi.portal.attachFile}</Button>
              </Upload>
            </Space>
          </Form>
        ) : (
          <Typography.Text type="secondary">{vi.portal.closedNote}</Typography.Text>
        )}
      </Card>

      <Card title={vi.portal.attachments}>
        {d.attachments.length === 0 ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={vi.cs.noAttachments} /> : (
          <List
            size="small"
            dataSource={d.attachments}
            renderItem={(f: Schemas['PortalAttachmentDto']) => (
              <List.Item>
                <Space>
                  <PaperClipOutlined />
                  <Button type="link" style={{ padding: 0 }} onClick={() => void downloadFile(`/api/v1/Portal/Case_Attachment/${f.id}/Download`, f.fileName)}>{f.fileName}</Button>
                  <Typography.Text type="secondary">
                    {f.fromCustomer ? (f.authorName ?? vi.portal.customerSide) : vi.portal.unitSide} · {formatDateTime(f.createdAt)}
                  </Typography.Text>
                </Space>
              </List.Item>
            )}
          />
        )}
      </Card>

      {(d.canFeedback || d.latestFeedback) && (
        <Card title={vi.portal.feedback} extra={d.canFeedback && <Button onClick={() => setFeedbackOpen(true)}>{vi.portal.feedback}</Button>}>
          {d.latestFeedback ? (
            <Space direction="vertical">
              <Typography.Text>{vi.portal.feedbackDone} ({formatDateTime(d.latestFeedback.createdAt)})</Typography.Text>
              {d.latestFeedback.satisfaction !== null && <Rate disabled value={d.latestFeedback.satisfaction} />}
              {d.latestFeedback.note && <Typography.Paragraph>{d.latestFeedback.note}</Typography.Paragraph>}
            </Space>
          ) : <Typography.Text type="secondary">—</Typography.Text>}
        </Card>
      )}
      <FormModal<{ satisfaction?: number; note?: string }> open={feedbackOpen} title={vi.portal.feedback}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Portal/Case/{id}/Feedback', { params: { path: { id: d.id } }, body: { satisfaction: v.satisfaction ?? null, note: v.note || null } }))}
        invalidate={[['portal']]} onClose={() => setFeedbackOpen(false)}>
        <Form.Item name="satisfaction" label={vi.portal.satisfaction} rules={required}><Rate /></Form.Item>
        <Form.Item name="note" label={vi.portal.note}><Input.TextArea rows={3} /></Form.Item>
      </FormModal>
    </Space>
  );
}

/** Thông tin tổ chức (chỉ đọc): đối tác và người liên hệ đang dùng. */
export function PortalProfilePage() {
  const q = useQuery({ queryKey: ['portal', 'profile'], queryFn: () => unwrap(api.GET('/api/v1/Portal/Profile')) });
  if (q.error) return <PortalError error={q.error} />;
  const p = q.data;
  return (
    <Card title={vi.portal.profile} loading={!p}>
      {p && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Alert type="info" showIcon message={vi.portal.readOnly} />
          <Descriptions bordered size="small" column={2}>
            <Descriptions.Item label={vi.crm.partner}>{p.partnerCode} – {p.partnerName}</Descriptions.Item>
            <Descriptions.Item label={vi.portal.taxNumber}>{p.taxNumber ?? ''}</Descriptions.Item>
            <Descriptions.Item label={vi.portal.email}>{p.email ?? ''}</Descriptions.Item>
            <Descriptions.Item label={vi.portal.contact}>{p.contactName}</Descriptions.Item>
          </Descriptions>
          <Table<Schemas['PortalContactDto']>
            rowKey="id"
            size="small"
            pagination={false}
            title={() => vi.portal.contacts}
            dataSource={p.contacts}
            columns={[
              { title: vi.common.name, dataIndex: 'name', render: (v: string, r) => <Space>{v}{r.isMe && <Tag color="blue">{vi.portal.me}</Tag>}</Space> },
              { title: vi.portal.email, dataIndex: 'email' },
              { title: vi.portal.phone, dataIndex: 'phone' },
            ]}
          />
        </Space>
      )}
    </Card>
  );
}

/** Thông báo trên cổng (chốt 2026-11-14): bấm để đánh dấu đã đọc và mở hồ sơ của cổng. */
export function PortalNotificationsPage() {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const q = useQuery({
    queryKey: ['notification', 'portal'],
    queryFn: () => unwrap(api.GET('/api/v1/Notification', { params: { query: { Page_Size: 50 } } })),
  });
  const open = async (n: Schemas['MyNotificationDto']) => {
    if (!n.readAt) {
      await unwrap(api.POST('/api/v1/Notification/{id}/Read', { params: { path: { id: n.id } }, headers: ifMatch(n.rowVersion) }));
      await queryClient.invalidateQueries({ queryKey: ['notification'] });
    }
    if (n.sourceType === 'Portal_Case') navigate(`/portal/cases/${n.sourceId}`);
  };
  if (q.error) return <PortalError error={q.error} />;
  return (
    <Card title={vi.portal.notifications}>
      <List
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        locale={{ emptyText: vi.portal.noNotifications }}
        renderItem={(n: Schemas['MyNotificationDto']) => (
          <List.Item style={{ cursor: 'pointer' }} onClick={() => void open(n)}>
            <Space>
              {!n.readAt && <Tag color="blue">{vi.portal.unread}</Tag>}
              <Typography.Text strong={!n.readAt}>{n.title}</Typography.Text>
              <Typography.Text type="secondary">{formatDateTime(n.createdAt)}</Typography.Text>
            </Space>
          </List.Item>
        )}
      />
    </Card>
  );
}
