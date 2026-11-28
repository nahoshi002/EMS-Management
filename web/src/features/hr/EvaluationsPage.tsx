import { ReloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, Form, Input, Space, Table, Typography } from 'antd';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ExportButton, useOpenParam } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';

type EvaluationView = Schemas['EmployeeEvaluationViewDto'];
const required = [{ required: true, message: vi.common.required }];

/** FR-HR-005: mở kỳ đánh giá, người được giao ghi mục tiêu/kết quả, trình duyệt; duyệt xong khóa kết quả. */
export function EvaluationsPage() {
  const { can, me } = useAuth();
  const canManage = can(P.evaluation.manage);
  const users = useUserOptions();
  const [mine, setMine] = useState(!canManage);
  const [employeeId, setEmployeeId] = useState<string | null>(null);
  const [opening, setOpening] = useState(false);
  const [recording, setRecording] = useState<EvaluationView | null>(null);
  const [cancelling, setCancelling] = useState<EvaluationView | null>(null);
  const [highlight, setHighlight] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();

  useEffect(() => {
    if (!openId) return;
    setHighlight(openId);
    setMine(false);
    clearOpen();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const q = useQuery({
    queryKey: ['evaluation', 'list', mine, employeeId],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Employee_Evaluation', { params: { query: { ...(mine ? { Mine: true } : {}), ...(employeeId ? { Employee_ID: employeeId } : {}) } } })),
  });

  const submit = useApiMutation(
    (e: EvaluationView) => unwrap(api.POST('/api/v1/Employee_Evaluation/{id}/Submit', { params: { path: { id: e.evaluation.id } } })),
    { invalidate: [['evaluation'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );

  const rows = (q.data ?? []).filter((e) => !highlight || e.evaluation.id === highlight);

  return (
    <Card title={vi.nav2.evaluations} extra={canManage && <Button type="primary" onClick={() => setOpening(true)}>{vi.hr.newEvaluation}</Button>}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Checkbox checked={mine} onChange={(e) => setMine(e.target.checked)}>{vi.hr.mine}</Checkbox>
          <div style={{ width: 260 }}><EmployeeSelect value={employeeId} onChange={setEmployeeId} /></div>
          {highlight && <Button onClick={() => setHighlight(null)}>{vi.common.all}</Button>}
        </div>
        <div className="ems-toolbar-actions">
          <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{vi.common.reload}</Button>
          <ExportButton type="Employee_Evaluation" params={{ Mine: mine || undefined, Employee_ID: employeeId }} />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table<EvaluationView>
        rowKey={(e) => e.evaluation.id}
        loading={q.isFetching}
        dataSource={rows}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        expandable={{
          rowExpandable: (e) => !!(e.goals || e.result),
          expandedRowRender: (e) => (
            <Space direction="vertical">
              <Typography.Text strong>{vi.hr.goals}</Typography.Text>
              <Typography.Paragraph style={{ whiteSpace: 'pre-wrap' }}>{e.goals}</Typography.Paragraph>
              <Typography.Text strong>{vi.shared.result}</Typography.Text>
              <Typography.Paragraph style={{ whiteSpace: 'pre-wrap' }}>{e.result}</Typography.Paragraph>
            </Space>
          ),
        }}
        columns={[
          { title: vi.cer.employee, render: (_, e) => <EmployeeName id={e.evaluation.employeeId} /> },
          { title: vi.hr.evalPeriod, render: (_, e) => e.evaluation.period, width: 140 },
          { title: vi.hr.evaluator, render: (_, e) => e.evaluatorName ?? (users.name(e.evaluation.evaluatorUserId) || shortId(e.evaluation.evaluatorUserId)) },
          { title: vi.common.status, width: 160, render: (_, e) => <><StatusTag status={e.evaluation.status} /><WorkflowProgressButton resourceType="Employee_Evaluation" resourceId={e.evaluation.id} /></> },
          { title: vi.common.updatedAt, width: 150, render: (_, e) => formatDateTime(e.evaluation.updatedAt ?? e.evaluation.createdAt) },
          {
            title: vi.common.actions,
            width: 260,
            render: (_, e) => {
              const assignedToMe = e.evaluation.evaluatorUserId === me?.userId;
              return (
                <Space wrap>
                  {e.evaluation.status === 'Assigned' && assignedToMe && (
                    <Button size="small" type="primary" onClick={() => setRecording(e)}>{vi.hr.record}</Button>
                  )}
                  {e.evaluation.status === 'Assigned' && e.result && (assignedToMe || canManage) && (
                    <SubmitButton resourceType="Employee_Evaluation" onConfirm={() => submit.mutate(e)} />
                  )}
                  {['Assigned', 'Pending_Approval'].includes(e.evaluation.status) && canManage && (
                    <Button size="small" danger onClick={() => setCancelling(e)}>{vi.shared.cancel}</Button>
                  )}
                </Space>
              );
            },
          },
        ]}
      />
      <FormModal<{ employeeId: string; period: string; evaluatorEmployeeId: string }>
        open={opening}
        title={vi.hr.newEvaluation}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Employee_Evaluation', { body: v }))}
        invalidate={[['evaluation']]}
        onClose={() => setOpening(false)}
      >
        <Form.Item name="employeeId" label={vi.cer.employee} rules={required}><EmployeeSelect /></Form.Item>
        <Form.Item name="period" label={vi.hr.evalPeriod} rules={required} extra={vi.labels.viDu20262026H12026}><Input /></Form.Item>
        <Form.Item name="evaluatorEmployeeId" label={vi.hr.evaluator} rules={required} extra={vi.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
      </FormModal>
      <FormModal<{ goals: string; result: string }>
        open={recording !== null}
        width={720}
        title={vi.hr.record}
        initialValues={{ goals: recording?.goals ?? '', result: recording?.result ?? '' }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Employee_Evaluation/{id}/Record', {
            params: { path: { id: recording!.evaluation.id } }, body: v, headers: ifMatch(recording!.evaluation.rowVersion),
          }))
        }
        invalidate={[['evaluation']]}
        onClose={() => setRecording(null)}
      >
        <Form.Item name="goals" label={vi.hr.goals} rules={required}><Input.TextArea rows={5} /></Form.Item>
        <Form.Item name="result" label={vi.shared.result} rules={required}><Input.TextArea rows={5} /></Form.Item>
      </FormModal>
      <ReasonModal
        open={cancelling !== null}
        title={`${vi.shared.cancel} · ${cancelling?.evaluation.period ?? ''}`}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Employee_Evaluation/{id}/Cancel', {
            params: { path: { id: cancelling!.evaluation.id } }, body: { reason }, headers: ifMatch(cancelling!.evaluation.rowVersion),
          }))
        }
        invalidate={[['evaluation']]}
        onClose={() => setCancelling(null)}
      />
    </Card>
  );
}
