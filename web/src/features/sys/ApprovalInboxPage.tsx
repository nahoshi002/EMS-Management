import { CheckOutlined, CloseOutlined, RollbackOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Input, Modal, Segmented, Space, Table, Tag, Typography } from 'antd';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { StatusTag } from '@/shared/StatusTag';
import { onValid } from '@/shared/forms';
import { useApiMutation } from '@/shared/useApiMutation';

type QueueItem = Schemas['WorkflowTaskQueueItemDto'];
export type Decision = 'Approved' | 'Rejected' | 'Returned';

/** Trang hồ sơ nguồn trong phạm vi web hiện có (các loại khác hiện mã hồ sơ). */
const RESOURCE_PAGES: Record<string, string> = {
  Department: '/org/departments',
  Employee: '/hr/employees',
  Document: '/doc/documents',
};

export function resourceLink(type: string, id: string) {
  const page = RESOURCE_PAGES[type];
  const text = id.slice(0, 8);
  return page ? <Link to={`${page}?open=${id}`}>{text}</Link> : <Typography.Text code>{text}</Typography.Text>;
}

const DECISION_LABEL: Record<Decision, string> = {
  Approved: vi.approval.approve,
  Rejected: vi.approval.reject,
  Returned: vi.approval.return,
};

/** API-SYS-07: hộp việc của người duyệt – duyệt, từ chối hoặc trả bổ sung một bước (lý do bắt buộc khi không duyệt). */
export function ApprovalInboxPage() {
  const [status, setStatus] = useState<'Pending' | 'Completed'>('Pending');
  const [deciding, setDeciding] = useState<{ item: QueueItem; decision: Decision } | null>(null);

  const tasks = useQuery({
    queryKey: ['workflowTask', status],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Task', { params: { query: { Status: status } } })),
  });

  return (
    <Card
      title={vi.approval.title}
      extra={
        <Space>
          <Segmented
            value={status}
            onChange={(v) => setStatus(v as typeof status)}
            options={[
              { value: 'Pending', label: vi.status.Pending },
              { value: 'Completed', label: vi.status.Completed },
            ]}
          />
          <Button onClick={() => void tasks.refetch()}>{vi.common.reload}</Button>
        </Space>
      }
    >
      {tasks.error && <Alert type="error" showIcon message={errorMessage(tasks.error)} style={{ marginBottom: 16 }} />}
      <Table<QueueItem>
        rowKey={(r) => r.task.id}
        loading={tasks.isFetching}
        dataSource={tasks.data ?? []}
        locale={{ emptyText: vi.approval.empty }}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          {
            title: vi.approval.resourceType,
            dataIndex: 'resourceType',
            render: (t: string) => vi.approval.resourceTypes[t] ?? t,
          },
          { title: vi.approval.resourceId, render: (_, r) => resourceLink(r.resourceType, r.resourceId) },
          { title: vi.approval.step, render: (_, r) => r.task.stepCode },
          { title: vi.approval.receivedAt, render: (_, r) => formatDateTime(r.task.createdAt) },
          {
            title: vi.approval.viaDelegation,
            render: (_, r) => (r.viaDelegationId ? <Tag color="purple">{vi.approval.viaDelegation}</Tag> : null),
          },
          {
            title: vi.common.status,
            render: (_, r) => (
              <Space size={4}>
                <StatusTag status={r.task.status} />
                {r.task.decision && <StatusTag status={r.task.decision} />}
              </Space>
            ),
          },
          {
            title: vi.common.actions,
            render: (_, r) =>
              r.task.status === 'Pending' ? (
                <Space wrap>
                  <Button size="small" type="primary" icon={<CheckOutlined />} onClick={() => setDeciding({ item: r, decision: 'Approved' })}>
                    {vi.approval.approve}
                  </Button>
                  <Button size="small" icon={<RollbackOutlined />} onClick={() => setDeciding({ item: r, decision: 'Returned' })}>
                    {vi.approval.return}
                  </Button>
                  <Button size="small" danger icon={<CloseOutlined />} onClick={() => setDeciding({ item: r, decision: 'Rejected' })}>
                    {vi.approval.reject}
                  </Button>
                </Space>
              ) : (
                r.task.reason && <Typography.Text type="secondary">{r.task.reason}</Typography.Text>
              ),
          },
        ]}
      />
      <DecideModal target={deciding} onClose={() => setDeciding(null)} />
    </Card>
  );
}

export function DecideModal({ target, onClose }: { target: { item: QueueItem; decision: Decision } | null; onClose: () => void }) {
  const [form] = Form.useForm<{ reason?: string }>();
  const decide = useApiMutation(
    (v: { id: string; decision: Decision; reason: string | null }) =>
      unwrap(
        api.POST('/api/v1/Workflow_Task/{id}/Decide', {
          params: { path: { id: v.id } },
          body: { decision: v.decision, reason: v.reason },
        }),
      ),
    { invalidate: [['workflowTask']], success: vi.approval.decided, onSuccess: onClose },
  );

  const requireReason = target?.decision !== 'Approved';

  return (
    <Modal
      open={target !== null}
      title={target ? vi.approval.decideTitle(DECISION_LABEL[target.decision]) : ''}
      okText={target ? DECISION_LABEL[target.decision] : vi.common.confirm}
      okButtonProps={{ danger: target?.decision === 'Rejected', loading: decide.isPending }}
      onCancel={onClose}
      destroyOnHidden
      onOk={onValid(form, ({ reason }) => {
        if (target) decide.mutate({ id: target.item.task.id, decision: target.decision, reason: reason?.trim() || null });
      })}
    >
      {target && (
        <Typography.Paragraph>
          {vi.approval.resourceTypes[target.item.resourceType] ?? target.item.resourceType} ·{' '}
          {resourceLink(target.item.resourceType, target.item.resourceId)} · {vi.approval.step}: {target.item.task.stepCode}
        </Typography.Paragraph>
      )}
      <Form form={form} layout="vertical" preserve={false}>
        <Form.Item
          name="reason"
          label={vi.approval.reason}
          rules={[
            { required: requireReason, whitespace: true, message: vi.approval.reasonRequired },
            { max: 1000 },
          ]}
        >
          <Input.TextArea rows={4} autoFocus />
        </Form.Item>
      </Form>
    </Modal>
  );
}
