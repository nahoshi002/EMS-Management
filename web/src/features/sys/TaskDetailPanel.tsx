import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Descriptions, Skeleton, Tag, Timeline, Typography } from 'antd';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { ReadableValue } from '@/shared/readable';
import { tx } from '@/i18n';
import { formatDate, formatDateTime } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { StatusTag } from '@/shared/StatusTag';
import { IdentityCheckLink } from '@/features/self/IdentityCheck';
import { BankAccountLink } from '@/features/self/BankAccount';

type Field = Schemas['WorkflowTaskSummaryFieldDto'];

const FIRST = 10; // số trường hiện trước – còn lại bấm "Xem đủ"

/** Giá trị trường theo kiểu (Date/DateTime/Decimal/Bool/Enum) – giá trị máy chủ đã là chuỗi chuẩn của công cụ dữ liệu. */
export function formatSummaryValue(field: Field) {
  const t = tx.approval;
  if (field.masked) return <Typography.Text type="secondary" title={t.masked}>••••••</Typography.Text>;
  const v = field.value ?? '';
  switch (field.kind) {
    case 'Date': return formatDate(v);
    case 'DateTime': return formatDateTime(v);
    case 'Decimal':
    case 'Integer': return Number.isFinite(Number(v)) ? formatAmount(Number(v)) : v;
    case 'Bool': return v === 'true' ? t.yes : t.no;
    case 'Enum': return <StatusTag status={v} />;
    // Cột chữ có thể chứa JSON (công thức lương, lịch SLA…) hoặc HTML (nội dung email) → hiện dạng đọc được.
    default: return <span style={{ wordBreak: 'break-word' }}><ReadableValue value={v} /></span>;
  }
}

/**
 * Chi tiết việc duyệt (2026-12-06): tóm tắt hồ sơ (trường nhạy cảm bị che theo quyền người xem) và lịch sử các bước – dùng trong hộp Quyết định duyệt.
 */
export function TaskDetailPanel({ taskId }: { taskId: string }) {
  const t = tx.approval;
  const [all, setAll] = useState(false);
  const q = useQuery({
    queryKey: ['workflowTask', 'detail', taskId],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Task/{id}', { params: { path: { id: taskId } } })),
  });
  if (q.isLoading) return <Skeleton active paragraph={{ rows: 4 }} />;
  if (q.error) return <Alert type="warning" showIcon message={errorMessage(q.error)} />;
  const d = q.data!;
  const fields = all ? d.summary : d.summary.slice(0, FIRST);
  return (
    <>
      {d.submittedBy && <Typography.Paragraph type="secondary">{t.submittedBy(d.submittedBy, formatDateTime(d.submittedAt))}</Typography.Paragraph>}
      <Typography.Title level={5} style={{ marginTop: 0 }}>{t.detail}</Typography.Title>
      {/* Xác thực CCCD (bước 6): người duyệt đối chiếu dữ liệu QR và ảnh thẻ trước khi quyết định. */}
      {d.item.resourceType === 'Employee_Change_Request' && <IdentityCheckLink requestId={d.item.resourceId} />}
      {d.item.resourceType === 'Employee_Change_Request' && <BankAccountLink requestId={d.item.resourceId} />}
      {d.summary.length === 0
        ? <Alert type="info" showIcon message={t.noSummary} style={{ marginBottom: 12 }} />
        : (
          <>
            <Descriptions size="small" column={1} bordered items={fields.map((f) => ({ key: f.column, label: f.label, children: formatSummaryValue(f) }))} />
            {!all && d.summary.length > FIRST && <Button type="link" size="small" onClick={() => setAll(true)}>{t.showAll(d.summary.length)}</Button>}
          </>
        )}
      {d.history.length > 0 && (
        <>
          <Typography.Title level={5} style={{ marginTop: 16 }}>{t.history}</Typography.Title>
          <Timeline
            items={d.history.map((h, i) => ({
              key: i,
              color: h.decision === 'Approved' ? 'green' : h.decision ? 'red' : h.status === 'Pending' ? 'blue' : 'gray',
              children: (
                <>
                  <Typography.Text strong>{h.stepName ?? h.stepCode}</Typography.Text> · {h.assignedTo}{' '}
                  <Tag>{h.decision ? (t.decisions[h.decision] ?? h.decision) : (t.taskStatus[h.status] ?? h.status)}</Tag>
                  {h.decidedAt && <Typography.Text type="secondary">{formatDateTime(h.decidedAt)}</Typography.Text>}
                  {h.reason && <div><Typography.Text type="secondary">{h.reason}</Typography.Text></div>}
                </>
              ),
            }))}
          />
        </>
      )}
    </>
  );
}
