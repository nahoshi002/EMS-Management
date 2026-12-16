import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, Form, Space, Tag } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { ClientTable } from '@/shared/ClientTable';
import { formatDate, formatDateTime } from '@/shared/dates';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { DocumentSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { tx } from '@/i18n';

/**
 * C2 (chốt 2026-12-12): việc tiếp nhận nhân viên mới tự tạo khi duyệt hồ sơ/hợp đồng (cấp tài khoản, bàn giao thiết bị, đào tạo hội nhập).
 * Người phụ trách hoặc nhân sự có quyền quản lý tiếp nhận đánh dấu xong (If-Match); chỉ nhân sự có quyền quản lý được miễn (lý do).
 */
type TaskView = Schemas['EmployeeHiringTaskViewDto'];

const KEY = 'hiringTask';

function HiringTasksTable({ rows, loading, showEmployee }: { rows: TaskView[]; loading: boolean; showEmployee: boolean }) {
  const { can, me } = useAuth();
  const manage = can(P.probation.manage);
  const [completing, setCompleting] = useState<TaskView | null>(null);
  const [waiving, setWaiving] = useState<TaskView | null>(null);
  const today = new Date().toISOString().slice(0, 10);
  return (
    <>
      <ClientTable<TaskView>
        rowKey={(r) => r.task.id}
        size="small"
        loading={loading}
        dataSource={rows}
        pageSize={20}
        columns={[
          ...(showEmployee ? [{ title: tx.cer.employee, render: (_: unknown, r: TaskView) => r.employeeName }] : []),
          { title: tx.hr.hiringTaskType, render: (_, r) => tx.hr.hiringTaskTypes[r.task.type] ?? r.task.type },
          { title: tx.shared.owner, render: (_, r) => r.ownerName ?? '—' },
          {
            title: tx.shared.dueDate, width: 120,
            render: (_, r) => (
              <span style={{ color: r.task.status === 'Open' && r.task.dueDate && r.task.dueDate < today ? 'var(--ems-danger)' : undefined }}>{formatDate(r.task.dueDate)}</span>
            ),
          },
          { title: tx.common.status, width: 120, render: (_, r) => <StatusTag status={r.task.status} labels={tx.hr.hiringTaskStatuses} /> },
          { title: tx.common.updatedAt, width: 150, render: (_, r) => formatDateTime(r.task.updatedAt ?? r.task.createdAt) },
          {
            title: '', width: 180,
            render: (_, r) => r.task.status === 'Open' && (
              <Space>
                {(manage || r.task.ownerUserId === me?.userId) && (
                  <Button size="small" type="primary" onClick={() => setCompleting(r)}>{tx.probation.markDone}</Button>
                )}
                {manage && <Button size="small" onClick={() => setWaiving(r)}>{tx.hr.waive}</Button>}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<{ evidenceDocumentId?: string | null }>
        open={completing !== null}
        title={`${tx.probation.markDone} · ${completing ? (tx.hr.hiringTaskTypes[completing.task.type] ?? completing.task.type) : ''}`}
        success={tx.hr.hiringTaskDone}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Employee_Hiring_Task/{id}/Complete', {
            params: { path: { id: completing!.task.id } },
            body: { evidenceDocumentId: v.evidenceDocumentId ?? null },
            headers: ifMatch(completing!.task.rowVersion),
          }))
        }
        invalidate={[[KEY]]}
        onClose={() => setCompleting(null)}
      >
        <Form.Item name="evidenceDocumentId" label={tx.hr.evidence}>
          <DocumentSelect context="HR.OnboardingTask" subject={completing ? { employeeId: completing.task.employeeId } : undefined} />
        </Form.Item>
      </FormModal>
      <ReasonModal
        open={waiving !== null}
        title={`${tx.hr.waive} · ${waiving ? (tx.hr.hiringTaskTypes[waiving.task.type] ?? waiving.task.type) : ''}`}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Employee_Hiring_Task/{id}/Waive', {
            params: { path: { id: waiving!.task.id } }, body: { reason }, headers: ifMatch(waiving!.task.rowVersion),
          }))
        }
        invalidate={[[KEY]]}
        onClose={() => setWaiving(null)}
      />
    </>
  );
}

/** Tab trong hồ sơ nhân viên: việc tiếp nhận của nhân viên đó (trong phạm vi quyền). */
export function HiringTasksPanel({ employeeId }: { employeeId: string }) {
  const q = useQuery({
    queryKey: [KEY, 'employee', employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Hiring_Task', { params: { query: { Employee_ID: employeeId } } })),
  });
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <HiringTasksTable rows={q.data ?? []} loading={q.isFetching} showEmployee={false} />
    </Space>
  );
}

/** Trang "Việc tiếp nhận của tôi": việc được giao cho tài khoản đang đăng nhập (mặc định chỉ việc chưa xong). */
export function MyHiringTasksPage() {
  const [all, setAll] = useState(false);
  const q = useQuery({
    queryKey: [KEY, 'mine', all],
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Hiring_Task', { params: { query: { Mine: true, Open_Only: !all } } })),
  });
  const open = (q.data ?? []).filter((r) => r.task.status === 'Open').length;
  return (
    <Card
      title={<Space>{tx.hr.myHiringTasks}{open > 0 && <Tag color="gold">{open}</Tag>}</Space>}
      extra={<Button onClick={() => void q.refetch()}>{tx.common.reload}</Button>}
    >
      <Alert type="info" showIcon message={tx.hr.myHiringTasksHint} style={{ marginBottom: 12 }} />
      <Checkbox checked={all} onChange={(e) => setAll(e.target.checked)} style={{ marginBottom: 12 }}>{tx.hr.showDone}</Checkbox>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <HiringTasksTable rows={q.data ?? []} loading={q.isFetching} showEmployee />
    </Card>
  );
}
