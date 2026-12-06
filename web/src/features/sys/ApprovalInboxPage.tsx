import { CheckOutlined, CloseOutlined, RollbackOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Input, Modal, Segmented, Space, Tag, Typography } from 'antd';
import { useEffect, useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { formatDateTime } from '@/shared/dates';
import { ResourceLink } from '@/shared/resourceLinks';
import { StatusTag } from '@/shared/StatusTag';
import { onValid } from '@/shared/forms';
import { useApiMutation } from '@/shared/useApiMutation';
import { ClientTable } from '@/shared/ClientTable';
import { tx } from '@/i18n';
import { TaskDetailPanel } from './TaskDetailPanel';

type QueueItem = Schemas['WorkflowTaskQueueItemDto'];
export type Decision = 'Approved' | 'Rejected' | 'Returned';

const resourceLink = (type: string, id: string) => <ResourceLink type={type} id={id} />;

const DECISION_LABEL: Record<Decision, string> = {
  Approved: tx.approval.approve,
  Rejected: tx.approval.reject,
  Returned: tx.approval.return,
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
    <Card title={tx.approval.title}>
      {tasks.error && <Alert type="error" showIcon message={errorMessage(tasks.error)} style={{ marginBottom: 16 }} />}
      <ClientTable<QueueItem>
        toolbar="full"
        onReload={() => void tasks.refetch()}
        filters={(
          <Segmented
            value={status}
            onChange={(v) => setStatus(v as typeof status)}
            options={[
              { value: 'Pending', label: tx.status.Pending },
              { value: 'Completed', label: tx.status.Completed },
            ]}
          />
        )}
        rowKey={(r) => r.task.id}
        loading={tasks.isFetching}
        dataSource={tasks.data ?? []}
        locale={{ emptyText: tx.approval.empty }}
        pageSize={20}
        columns={[
          {
            title: tx.approval.resourceType,
            dataIndex: 'resourceType',
            render: (t: string) => tx.approval.resourceTypes[t] ?? t,
          },
          { title: tx.approval.resourceId, render: (_, r) => resourceLink(r.resourceType, r.resourceId) },
          { title: tx.approval.step, render: (_, r) => r.task.stepCode },
          { title: tx.approval.receivedAt, render: (_, r) => formatDateTime(r.task.createdAt) },
          {
            title: tx.approval.viaDelegation,
            render: (_, r) => (r.viaDelegationId ? <Tag color="purple">{tx.approval.viaDelegation}</Tag> : null),
          },
          {
            title: tx.common.status,
            render: (_, r) => (
              <Space size={4}>
                <StatusTag status={r.task.status} />
                {r.task.decision && <StatusTag status={r.task.decision} />}
              </Space>
            ),
          },
          {
            title: tx.common.actions,
            render: (_, r) =>
              r.task.status === 'Pending' ? (
                <Space wrap>
                  <Button size="small" type="primary" icon={<CheckOutlined />} onClick={() => setDeciding({ item: r, decision: 'Approved' })}>
                    {tx.approval.approve}
                  </Button>
                  <Button size="small" icon={<RollbackOutlined />} onClick={() => setDeciding({ item: r, decision: 'Returned' })}>
                    {tx.approval.return}
                  </Button>
                  <Button size="small" danger icon={<CloseOutlined />} onClick={() => setDeciding({ item: r, decision: 'Rejected' })}>
                    {tx.approval.reject}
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
  // Chi tiết hồ sơ (2026-12-06) chỉ tải khi người duyệt mở – hộp quyết định không gọi API nào trước khi bấm quyết.
  const [showDetail, setShowDetail] = useState(false);
  useEffect(() => setShowDetail(false), [target?.item.task.id]);
  const decide = useApiMutation(
    (v: { id: string; decision: Decision; reason: string | null }) =>
      unwrap(
        api.POST('/api/v1/Workflow_Task/{id}/Decide', {
          params: { path: { id: v.id } },
          body: { decision: v.decision, reason: v.reason },
        }),
      ),
    { invalidate: [['workflowTask'], ['workflowProgress']], success: tx.approval.decided, onSuccess: onClose },
  );

  const requireReason = target?.decision !== 'Approved';

  return (
    <Modal
      open={target !== null}
      title={target ? tx.approval.decideTitle(DECISION_LABEL[target.decision]) : ''}
      okText={target ? DECISION_LABEL[target.decision] : tx.common.confirm}
      okButtonProps={{ danger: target?.decision === 'Rejected', loading: decide.isPending }}
      onCancel={onClose}
      width={720}
      destroyOnHidden
      onOk={onValid(form, ({ reason }) => {
        if (target) decide.mutate({ id: target.item.task.id, decision: target.decision, reason: reason?.trim() || null });
      })}
    >
      {target && (
        <Typography.Paragraph>
          {tx.approval.resourceTypes[target.item.resourceType] ?? target.item.resourceType} ·{' '}
          {resourceLink(target.item.resourceType, target.item.resourceId)} · {tx.approval.step}: {target.item.task.stepCode}
        </Typography.Paragraph>
      )}
      {target && (showDetail
        ? <TaskDetailPanel taskId={target.item.task.id} />
        : <Button type="link" style={{ paddingInline: 0, marginBottom: 8 }} onClick={() => setShowDetail(true)}>{tx.approval.showDetail}</Button>)}
      <Form form={form} layout="vertical" preserve={false}>
        <Form.Item
          name="reason"
          label={tx.approval.reason}
          rules={[
            { required: requireReason, whitespace: true, message: tx.approval.reasonRequired },
            { max: 1000 },
          ]}
        >
          <Input.TextArea rows={4} autoFocus />
        </Form.Item>
      </Form>
    </Modal>
  );
}
