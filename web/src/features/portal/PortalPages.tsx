import { PaperClipOutlined, UploadOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, Button, Card, Descriptions, Empty, Form, Input, List, Rate, Result, Select, Space, Spin, Tag, Timeline, Typography, Upload, type UploadFile } from 'antd';
import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { api, downloadFile, ifMatch, rawFetch, unwrap, type Schemas } from '@/api/client';
import { ApiError, errorMessage } from '@/api/problem';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useApiMutation } from '@/shared/useApiMutation';
import { NotificationItem, useMarkAllNotificationsRead, useMarkNotificationRead, useOpenNotification } from '@/features/eml/NotificationCenter';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

const statusColor: Record<string, string> = {
  Draft: 'default', Received: 'blue', In_Progress: 'processing', Pending_Approval: 'processing', Waiting_Info: 'warning', Resolved: 'success', Closed: 'default',
};

export function PortalStatus({ status }: { status: string }) {
  return <Tag color={statusColor[status] ?? 'default'}>{tx.portal.statuses[status] ?? status}</Tag>;
}

/** Tài khoản chưa gắn người liên hệ (403 *_PORTAL_NOT_LINKED) → hướng dẫn liên hệ đơn vị thay vì báo lỗi chung. */
function PortalError({ error }: { error: unknown }) {
  if (error instanceof ApiError && error.status === 403) return <Result status="403" title={tx.portal.notLinked} />;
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
    <Card title={tx.portal.cases}>
      <ClientTable<Schemas['PortalCaseListItemDto']>
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={() => setCreating(true)} createLabel={tx.portal.newCase}
        rowKey="id"
        size="middle"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={20}
        onRow={(r) => ({ onClick: () => navigate(`/portal/cases/${r.id}`), style: { cursor: 'pointer' } })}
        columns={[
          { title: tx.cs.number, dataIndex: 'number', render: (v: string, r) => <Space>{v}{r.submittedByMe && <Tag>{tx.portal.submittedByMe}</Tag>}</Space> },
          { title: tx.portal.type, dataIndex: 'type' },
          { title: tx.common.status, dataIndex: 'status', render: (s: string) => <PortalStatus status={s} /> },
          { title: tx.common.createdAt, dataIndex: 'createdAt', render: (v: string) => formatDateTime(v) },
        ]}
      />
      <FormModal<{ type: string; content: string }>
        open={creating}
        width={680}
        title={tx.portal.newCase}
        okText={tx.portal.send}
        success={tx.portal.sent}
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
        <Form.Item name="type" label={tx.portal.type} rules={required}>
          <Select loading={options.isFetching} options={(options.data?.types ?? []).map((t) => ({ value: t, label: t }))} />
        </Form.Item>
        <Form.Item name="content" label={tx.portal.content} rules={required} extra={tx.portal.contentHint}><Input.TextArea rows={5} /></Form.Item>
        <Form.Item label={tx.portal.attachOptional}>
          <Upload multiple fileList={files} beforeUpload={() => false} onChange={(e) => setFiles(e.fileList)}>
            <Button icon={<UploadOutlined />}>{tx.portal.attachFile}</Button>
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
      message.success(tx.common.done);
    } catch (e) {
      message.error(errorMessage(e), 6);
    } finally {
      setUploading(false);
    }
  };

  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      <Button type="link" style={{ padding: 0 }} onClick={() => navigate('/portal')}>← {tx.portal.back}</Button>
      <Card title={`${tx.cs.number} ${d.number}`} extra={<PortalStatus status={d.status} />}>
        <Descriptions size="small" column={3}>
          <Descriptions.Item label={tx.portal.type}>{d.type}</Descriptions.Item>
          <Descriptions.Item label={tx.common.createdAt}>{formatDateTime(d.createdAt)}</Descriptions.Item>
          {d.submittedByMe && <Descriptions.Item label=""><Tag>{tx.portal.submittedByMe}</Tag></Descriptions.Item>}
        </Descriptions>
      </Card>
      {d.waitingForInfo && <Alert type="warning" showIcon message={tx.portal.waitingAlert} />}

      <Card title={tx.cs.activities}>
        <Timeline
          items={d.activities.map((a: Schemas['PortalActivityDto']) => ({
            color: a.fromCustomer ? 'green' : 'blue',
            children: (
              <>
                <div style={{ color: 'var(--ems-text-secondary)', fontSize: 12 }}>
                  {formatDateTime(a.occurredAt)} · {a.fromCustomer ? (a.authorName ?? tx.portal.customerSide) : tx.portal.unitSide} · {tx.portal.activityTypes[a.type] ?? a.type}
                </div>
                <div style={{ whiteSpace: 'pre-wrap' }}>{a.content}</div>
              </>
            ),
          }))}
        />
        {d.canAddInfo ? (
          <Form form={form} layout="vertical" onFinish={(v) => send.mutate(v.content)}>
            <Form.Item name="content" label={tx.portal.reply} rules={required}><Input.TextArea rows={3} /></Form.Item>
            <Space>
              <Button type="primary" htmlType="submit" loading={send.isPending}>{tx.portal.send}</Button>
              <Upload showUploadList={false} beforeUpload={(f) => { void upload(f); return false; }}>
                <Button icon={<UploadOutlined />} loading={uploading}>{tx.portal.attachFile}</Button>
              </Upload>
            </Space>
          </Form>
        ) : (
          <Typography.Text type="secondary">{tx.portal.closedNote}</Typography.Text>
        )}
      </Card>

      <Card title={tx.portal.attachments}>
        {d.attachments.length === 0 ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={tx.cs.noAttachments} /> : (
          <List
            size="small"
            dataSource={d.attachments}
            renderItem={(f: Schemas['PortalAttachmentDto']) => (
              <List.Item>
                <Space>
                  <PaperClipOutlined />
                  <Button type="link" style={{ padding: 0 }} onClick={() => void downloadFile(`/api/v1/Portal/Case_Attachment/${f.id}/Download`, f.fileName)}>{f.fileName}</Button>
                  <Typography.Text type="secondary">
                    {f.fromCustomer ? (f.authorName ?? tx.portal.customerSide) : tx.portal.unitSide} · {formatDateTime(f.createdAt)}
                  </Typography.Text>
                </Space>
              </List.Item>
            )}
          />
        )}
      </Card>

      {(d.canFeedback || d.latestFeedback) && (
        <Card title={tx.portal.feedback} extra={d.canFeedback && <Button onClick={() => setFeedbackOpen(true)}>{tx.portal.feedback}</Button>}>
          {d.latestFeedback ? (
            <Space direction="vertical">
              <Typography.Text>{tx.portal.feedbackDone} ({formatDateTime(d.latestFeedback.createdAt)})</Typography.Text>
              {d.latestFeedback.satisfaction !== null && <Rate disabled value={d.latestFeedback.satisfaction} />}
              {d.latestFeedback.note && <Typography.Paragraph>{d.latestFeedback.note}</Typography.Paragraph>}
            </Space>
          ) : <Typography.Text type="secondary">—</Typography.Text>}
        </Card>
      )}
      <FormModal<{ satisfaction?: number; note?: string }> open={feedbackOpen} title={tx.portal.feedback}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Portal/Case/{id}/Feedback', { params: { path: { id: d.id } }, body: { satisfaction: v.satisfaction ?? null, note: v.note || null } }))}
        invalidate={[['portal']]} onClose={() => setFeedbackOpen(false)}>
        <Form.Item name="satisfaction" label={tx.portal.satisfaction} rules={required}><Rate /></Form.Item>
        <Form.Item name="note" label={tx.portal.note}><Input.TextArea rows={3} /></Form.Item>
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
    <Card title={tx.portal.profile} loading={!p}>
      {p && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Alert type="info" showIcon message={tx.portal.readOnly} />
          <Descriptions bordered size="small" column={2}>
            <Descriptions.Item label={tx.crm.partner}>{p.partnerCode} – {p.partnerName}</Descriptions.Item>
            <Descriptions.Item label={tx.portal.taxNumber}>{p.taxNumber ?? ''}</Descriptions.Item>
            <Descriptions.Item label={tx.portal.email}>{p.email ?? ''}</Descriptions.Item>
            <Descriptions.Item label={tx.portal.contact}>{p.contactName}</Descriptions.Item>
          </Descriptions>
          <ClientTable<Schemas['PortalContactDto']>
            rowKey="id"
            size="small"
            title={() => tx.portal.contacts}
            dataSource={p.contacts}
            columns={[
              { title: tx.common.name, dataIndex: 'name', render: (v: string, r) => <Space>{v}{r.isMe && <Tag color="blue">{tx.portal.me}</Tag>}</Space> },
              { title: tx.portal.email, dataIndex: 'email' },
              { title: tx.portal.phone, dataIndex: 'phone' },
            ]}
          />
        </Space>
      )}
    </Card>
  );
}

/** Thông báo trên cổng (chốt 2026-11-14): bấm để đánh dấu đã đọc và mở hồ sơ của cổng. */
export function PortalNotificationsPage() {
  const open = useOpenNotification('portal');
  const markRead = useMarkNotificationRead();
  const markAll = useMarkAllNotificationsRead();
  const q = useQuery({
    queryKey: ['notification', 'portal'],
    queryFn: () => unwrap(api.GET('/api/v1/Notification', { params: { query: { Page_Size: 50 } } })),
  });
  const items = q.data?.items ?? [];
  if (q.error) return <PortalError error={q.error} />;
  return (
    <Card
      title={tx.portal.notifications}
      styles={{ body: { padding: 0 } }}
      extra={
        <Button disabled={!items.some((n) => !n.readAt)} loading={markAll.isPending} onClick={() => markAll.mutate(undefined)}>
          {tx.notify.markAllRead}
        </Button>
      }
    >
      {q.isLoading ? (
        <div style={{ padding: 32, textAlign: 'center' }}><Spin /></div>
      ) : items.length === 0 ? (
        <Empty description={tx.portal.noNotifications} style={{ padding: 24 }} />
      ) : (
        items.map((n) => (
          <NotificationItem key={n.id} n={n} showCategory={false} onOpen={(x) => void open(x)} onMarkRead={(x) => markRead.mutate(x)} />
        ))
      )}
    </Card>
  );
}
