import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, Form, Input, Space, Typography } from 'antd';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { useOpenParam } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type EvaluationView = Schemas['EmployeeEvaluationViewDto'];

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
  }, [openId]);

  const q = useQuery({
    queryKey: ['evaluation', 'list', mine, employeeId],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Employee_Evaluation', { params: { query: { ...(mine ? { Mine: true } : {}), ...(employeeId ? { Employee_ID: employeeId } : {}) } } })),
  });

  const submit = useApiMutation(
    (e: EvaluationView) => unwrap(api.POST('/api/v1/Employee_Evaluation/{id}/Submit', { params: { path: { id: e.evaluation.id } } })),
    { invalidate: [['evaluation'], ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );

  const rows = (q.data ?? []).filter((e) => !highlight || e.evaluation.id === highlight);

  return (
    <Card title={tx.nav2.evaluations}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <ClientTable<EvaluationView>
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={canManage ? () => setOpening(true) : undefined} createLabel={tx.hr.newEvaluation}
        exportType="Employee_Evaluation" exportParams={{ Mine: mine || undefined, Employee_ID: employeeId }}
        filters={(
          <>
            <Checkbox checked={mine} onChange={(e) => setMine(e.target.checked)}>{tx.hr.mine}</Checkbox>
            <div style={{ width: 260 }}><EmployeeSelect value={employeeId} onChange={setEmployeeId} /></div>
            {highlight && <Button onClick={() => setHighlight(null)}>{tx.common.all}</Button>}
          </>
        )}
        rowKey={(e) => e.evaluation.id}
        loading={q.isFetching}
        dataSource={rows}
        pageSize={20}
        expandable={{
          rowExpandable: (e) => !!(e.goals || e.result),
          expandedRowRender: (e) => (
            <Space direction="vertical">
              <Typography.Text strong>{tx.hr.goals}</Typography.Text>
              <Typography.Paragraph style={{ whiteSpace: 'pre-wrap' }}>{e.goals}</Typography.Paragraph>
              <Typography.Text strong>{tx.shared.result}</Typography.Text>
              <Typography.Paragraph style={{ whiteSpace: 'pre-wrap' }}>{e.result}</Typography.Paragraph>
            </Space>
          ),
        }}
        columns={[
          { title: tx.cer.employee, render: (_, e) => <EmployeeName id={e.evaluation.employeeId} /> },
          { title: tx.hr.evalPeriod, render: (_, e) => e.evaluation.period, width: 140 },
          { title: tx.hr.evaluator, render: (_, e) => e.evaluatorName ?? (users.name(e.evaluation.evaluatorUserId) || shortId(e.evaluation.evaluatorUserId)) },
          { title: tx.common.status, width: 160, render: (_, e) => <><StatusTag status={e.evaluation.status} /><WorkflowProgressButton resourceType="Employee_Evaluation" resourceId={e.evaluation.id} /></> },
          { title: tx.common.updatedAt, width: 150, render: (_, e) => formatDateTime(e.evaluation.updatedAt ?? e.evaluation.createdAt) },
          {
            title: tx.common.actions,
            width: 260,
            render: (_, e) => {
              const assignedToMe = e.evaluation.evaluatorUserId === me?.userId;
              return (
                <Space wrap>
                  {e.evaluation.status === 'Assigned' && assignedToMe && (
                    <Button size="small" type="primary" onClick={() => setRecording(e)}>{tx.hr.record}</Button>
                  )}
                  {e.evaluation.status === 'Assigned' && e.result && (assignedToMe || canManage) && (
                    <SubmitButton resourceType="Employee_Evaluation" onConfirm={() => submit.mutate(e)} />
                  )}
                  {['Assigned', 'Pending_Approval'].includes(e.evaluation.status) && canManage && (
                    <Button size="small" danger onClick={() => setCancelling(e)}>{tx.shared.cancel}</Button>
                  )}
                </Space>
              );
            },
          },
        ]}
      />
      <FormModal<{ employeeId: string; period: string; evaluatorEmployeeId: string }>
        open={opening}
        title={tx.hr.newEvaluation}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Employee_Evaluation', { body: v }))}
        invalidate={[['evaluation']]}
        onClose={() => setOpening(false)}
      >
        <Form.Item name="employeeId" label={tx.cer.employee} rules={required}><EmployeeSelect /></Form.Item>
        <Form.Item name="period" label={tx.hr.evalPeriod} rules={required} extra={tx.labels.viDu20262026H12026}><Input /></Form.Item>
        <Form.Item name="evaluatorEmployeeId" label={tx.hr.evaluator} rules={required} extra={tx.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
      </FormModal>
      <FormModal<{ goals: string; result: string }>
        open={recording !== null}
        width={720}
        title={tx.hr.record}
        initialValues={{ goals: recording?.goals ?? '', result: recording?.result ?? '' }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Employee_Evaluation/{id}/Record', {
            params: { path: { id: recording!.evaluation.id } }, body: v, headers: ifMatch(recording!.evaluation.rowVersion),
          }))
        }
        invalidate={[['evaluation']]}
        onClose={() => setRecording(null)}
      >
        <Form.Item name="goals" label={tx.hr.goals} rules={required}><Input.TextArea rows={5} /></Form.Item>
        <Form.Item name="result" label={tx.shared.result} rules={required}><Input.TextArea rows={5} /></Form.Item>
      </FormModal>
      <ReasonModal
        open={cancelling !== null}
        title={`${tx.shared.cancel} · ${cancelling?.evaluation.period ?? ''}`}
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
