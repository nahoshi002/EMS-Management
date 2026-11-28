import { useQuery } from '@tanstack/react-query';
import { NodeIndexOutlined } from '@ant-design/icons';
import { Alert, Button, Popover, Space, Tooltip, Typography } from 'antd';
import { api, unwrap, type Schemas } from '@/api/client';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { StatusTag } from '@/shared/StatusTag';

const t = vi.workflowProgress;
export type WorkflowProgressInfo = Schemas['WorkflowProgressDto'];

/** Tiến trình duyệt của một hồ sơ (2026-11-28): truy vấn dùng chung để làm mới sau khi trình/duyệt. */
export function useWorkflowProgress(resourceType: string, resourceId: string | null | undefined) {
  return useQuery({
    queryKey: ['workflowProgress', resourceType, resourceId],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Instance/Progress', { params: { query: { Resource_Type: resourceType, Resource_ID: resourceId! } } })),
    enabled: !!resourceId,
  });
}

/**
 * "Đang chờ: <người duyệt> – bước n/N" cho một hồ sơ đã trình. Rê chuột xem từng bước; thiếu người duyệt thì cảnh báo để báo quản trị.
 * Đặt trong Descriptions.Item của drawer hồ sơ có nút "Trình".
 */
export function WorkflowProgress({ resourceType, resourceId }: { resourceType: string; resourceId: string | null | undefined }) {
  const q = useWorkflowProgress(resourceType, resourceId);
  const p = q.data?.current;
  if (!p) return <Typography.Text type="secondary">{q.isLoading ? '…' : t.none}</Typography.Text>;

  const current = p.steps.filter((s) => s.state === 'Current');
  const index = p.steps.findIndex((s) => s.state === 'Current');
  const waiting = current.flatMap((s) => s.assignees.filter((a) => a.status === 'Pending').map((a) => a.name));
  const detail = (
    <Space direction="vertical" size={2}>
      {p.submittedBy && <span>{t.submittedBy}: {p.submittedBy} · {formatDateTime(p.createdAt)}</span>}
      {p.steps.map((s, i) => (
        <span key={s.code}>
          {i + 1}. {s.name ?? s.code}: {t.stepStates[s.state] ?? s.state} – {s.assignees.map((a) => a.name).join(', ')}
        </span>
      ))}
    </Space>
  );

  return (
    <Space direction="vertical" size={4} style={{ width: '100%' }}>
      <Space wrap>
        <StatusTag status={p.status} />
        {waiting.length > 0 && (
          <Tooltip title={detail}>
            <Typography.Text>
              {t.waitingFor}: <Typography.Text strong>{waiting.join(', ')}</Typography.Text>
              {p.steps.length > 1 && <Typography.Text type="secondary"> ({t.step(index + 1, p.steps.length)})</Typography.Text>}
            </Typography.Text>
          </Tooltip>
        )}
        {waiting.length === 0 && p.steps.length > 0 && (
          <Tooltip title={detail}><Typography.Text type="secondary">{p.submittedBy && `${t.submittedBy}: ${p.submittedBy}`}</Typography.Text></Tooltip>
        )}
      </Space>
      {p.approversMissing && <Alert type="warning" showIcon message={t.missing} />}
    </Space>
  );
}

/** Dòng "Quy trình duyệt: …" đặt dưới khối thông tin của drawer (không chen vào Descriptions để khỏi lệch cột). */
export function WorkflowProgressLine({ resourceType, resourceId }: { resourceType: string; resourceId: string | null | undefined }) {
  return (
    <Space align="start" wrap>
      <Typography.Text type="secondary">{t.label}:</Typography.Text>
      <WorkflowProgress resourceType={resourceType} resourceId={resourceId} />
    </Space>
  );
}

/** Nút nhỏ trên dòng danh sách: bấm để xem hồ sơ đang chờ ai (chỉ tải khi mở). */
export function WorkflowProgressButton({ resourceType, resourceId }: { resourceType: string; resourceId: string }) {
  return (
    <Popover trigger="click" destroyOnHidden title={t.label} content={<div style={{ maxWidth: 420 }}><WorkflowProgress resourceType={resourceType} resourceId={resourceId} /></div>}>
      <Button size="small" type="link" icon={<NodeIndexOutlined />} aria-label={t.label} title={t.label} />
    </Popover>
  );
}
