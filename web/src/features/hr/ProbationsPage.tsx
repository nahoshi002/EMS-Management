import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Select, Space, Table, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, fromDateOnly, toDateOnly } from '@/shared/dates';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ExportButton, useOpenParam } from '@/shared/PageParts';
import { useUrlFilters } from '@/shared/urlFilters';
import { DocumentSelect, EmployeeSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';

type View = Schemas['EmployeeProbationViewDto'];
type Task = Schemas['OnboardingTaskDto'];
type Status = 'Ongoing' | 'Passed' | 'Failed' | 'Cancelled';
const required = [{ required: true, message: vi.common.required }];

interface OpenValues { employeeId: string; mentorEmployeeId: string; start: Dayjs; plannedEnd: Dayjs }
interface EditValues { mentorEmployeeId: string; plannedEnd: Dayjs; reason?: string }

/** FR-HR-002, UAT-017 (chốt 2026-11-13): theo dõi thử việc, checklist tiếp nhận, kết luận bằng đánh giá + quyết định đã duyệt. */
export function ProbationsPage() {
  const { can } = useAuth();
  const manage = can(P.probation.manage);
  const users = useUserOptions();
  const [status, setStatus] = useState<Status | undefined>('Ongoing');
  const url = useUrlFilters();
  const [ending, setEnding] = useState<number | null>(() => (url.get('Ending_Within_Days') ? Number(url.get('Ending_Within_Days')) : null));
  const [mine, setMine] = useState(!manage);
  const [opening, setOpening] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  useEffect(() => { if (openId) { setViewing(openId); clearOpen(); } /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [openId]);

  const q = useQuery({
    queryKey: ['probation', 'list', status, ending, mine],
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Probation', {
      params: { query: { ...(status ? { Status: status } : {}), ...(ending !== null ? { Ending_Within_Days: ending } : {}), ...(mine ? { Mine: true } : {}) } },
    })),
  });

  return (
    <Card title={vi.nav2.probations} extra={manage && <Button type="primary" onClick={() => setOpening(true)}>{vi.probation.open}</Button>}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Select allowClear placeholder={vi.common.status} style={{ width: 170 }} value={status} onChange={setStatus}
            options={statusOptions(['Ongoing', 'Passed', 'Failed', 'Cancelled'], vi.shared.probationStatus)} />
          <InputNumber min={0} placeholder={vi.probation.endingWithin} style={{ width: 180 }} value={ending} onChange={(v) => setEnding(v)} />
          <Checkbox checked={mine} onChange={(e) => setMine(e.target.checked)}>{vi.probation.mine}</Checkbox>
        </div>
        <div className="ems-toolbar-actions">
          <ExportButton type="Employee_Probation" params={{ Status: status, Ending_Within_Days: ending, Mine: mine || undefined }} />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <Table<View> rowKey={(r) => r.probation.id} loading={q.isFetching} dataSource={q.data ?? []} pagination={{ pageSize: 20 }} columns={[
        { title: vi.probation.employee, render: (_, r) => `${r.employeeCode} – ${r.employeeName}` },
        { title: vi.probation.mentor, render: (_, r) => r.people[r.probation.mentorUserId] ?? users.name(r.probation.mentorUserId) },
        { title: vi.probation.start, width: 110, render: (_, r) => formatDate(r.probation.startDate) },
        { title: vi.probation.plannedEnd, width: 130, render: (_, r) => formatDate(r.probation.plannedEndDate) },
        { title: vi.probation.daysLeft, width: 100, render: (_, r) => r.probation.status === 'Ongoing' && <DaysLeft days={r.daysLeft} /> },
        { title: vi.probation.openTasks, dataIndex: 'openTasks', width: 110 },
        { title: vi.probation.outcome, width: 150, render: (_, r) => <Outcome view={r} /> },
        { title: vi.common.status, width: 140, render: (_, r) => <StatusTag status={r.probation.status} labels={vi.shared.probationStatus} /> },
        { title: '', width: 90, render: (_, r) => <Button size="small" onClick={() => setViewing(r.probation.id)}>{vi.common.detail}</Button> },
      ]} />
      <FormModal<OpenValues> open={opening} title={vi.probation.open} initialValues={{ start: dayjs(), plannedEnd: dayjs().add(60, 'day') }}
        onSubmit={async (v) => {
          const r = await unwrap(api.POST('/api/v1/Employee_Probation', {
            body: { employeeId: v.employeeId, mentorEmployeeId: v.mentorEmployeeId, startDate: toDateOnly(v.start)!, plannedEndDate: toDateOnly(v.plannedEnd)! },
          }));
          setViewing(r.probation.id);
        }}
        invalidate={[['probation']]} onClose={() => setOpening(false)}>
        <Form.Item name="employeeId" label={vi.probation.employee} rules={required}><EmployeeSelect /></Form.Item>
        <Form.Item name="mentorEmployeeId" label={vi.probation.mentor} rules={required} extra={vi.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
        <Space>
          <Form.Item name="start" label={vi.probation.start} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          <Form.Item name="plannedEnd" label={vi.probation.plannedEnd} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        </Space>
      </FormModal>
      <ProbationDrawer id={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function DaysLeft({ days }: { days: number }) {
  if (days < 0) return <Tag color="red">{vi.probation.overdue} {-days}</Tag>;
  return <Tag color={days <= 7 ? 'orange' : undefined}>{days}</Tag>;
}

function Outcome({ view }: { view: View }) {
  if (!view.outcome) return null;
  const label = vi.probation.outcomes[view.outcome] ?? view.outcome;
  return view.probation.status === 'Ongoing'
    ? <Tag color="gold">{label} · {vi.probation.pendingEffective} {formatDate(view.effectiveDate)}</Tag>
    : <Tag color={view.outcome === 'Passed' ? 'green' : 'red'}>{label}</Tag>;
}

type Modal = 'edit' | 'conclude' | 'cancel' | null;

function ProbationDrawer({ id, onClose }: { id: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const users = useUserOptions();
  const [modal, setModal] = useState<Modal>(null);
  const q = useQuery({
    queryKey: ['probation', 'detail', id],
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Probation/{id}', { params: { path: { id: id! } } })),
    enabled: id !== null,
  });
  const v = q.data;
  const p = v?.probation;
  const editable = can(P.probation.manage) && p?.status === 'Ongoing' && !p.employeeDecisionId;
  const tag = p ? ifMatch(p.rowVersion) : undefined;
  const close = () => setModal(null);
  return (
    <Drawer open={id !== null} onClose={onClose} width={960} destroyOnHidden title={v ? `${vi.nav2.probations} · ${v.employeeCode} – ${v.employeeName}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {v && p && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={vi.common.status}><StatusTag status={p.status} /></Descriptions.Item>
            <Descriptions.Item label={vi.probation.mentor}>{v.people[p.mentorUserId] ?? users.name(p.mentorUserId)}</Descriptions.Item>
            <Descriptions.Item label={vi.probation.start}>{formatDate(p.startDate)}</Descriptions.Item>
            <Descriptions.Item label={vi.probation.plannedEnd}>{formatDate(p.plannedEndDate)} {p.status === 'Ongoing' && <DaysLeft days={v.daysLeft} />}</Descriptions.Item>
            <Descriptions.Item label={vi.probation.outcome} span={2}><Outcome view={v} /></Descriptions.Item>
          </Descriptions>
          {editable && (
            <Space wrap>
              <Button size="small" onClick={() => setModal('edit')}>{vi.probation.edit}</Button>
              <Button size="small" type="primary" onClick={() => setModal('conclude')}>{vi.probation.conclude}</Button>
              <Button size="small" danger onClick={() => setModal('cancel')}>{vi.probation.cancel}</Button>
            </Space>
          )}
          <TasksTable probation={v} />
          <FormModal<EditValues> open={modal === 'edit'} title={vi.probation.edit}
            initialValues={{ mentorEmployeeId: v.mentorEmployeeId ?? undefined, plannedEnd: fromDateOnly(p.plannedEndDate) ?? undefined }}
            onSubmit={(x) => unwrap(api.PATCH('/api/v1/Employee_Probation/{id}', {
              params: { path: { id: p.id } }, headers: tag,
              body: { mentorEmployeeId: x.mentorEmployeeId, plannedEndDate: toDateOnly(x.plannedEnd)!, reason: x.reason?.trim() || null },
            }))}
            invalidate={[['probation']]} onClose={close}>
            <Form.Item name="mentorEmployeeId" label={vi.probation.mentor} rules={required} extra={vi.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
            <Form.Item name="plannedEnd" label={vi.probation.plannedEnd} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            <Form.Item name="reason" label={vi.probation.extendReason}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
          <ConcludeModal open={modal === 'conclude'} view={v} onClose={close} />
          <ReasonModal open={modal === 'cancel'} title={vi.probation.cancel}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Employee_Probation/{id}/Cancel', { params: { path: { id: p.id } }, body: { reason }, headers: tag }))}
            invalidate={[['probation']]} onClose={close} />
        </Space>
      )}
    </Drawer>
  );
}

function ConcludeModal({ open, view, onClose }: { open: boolean; view: View; onClose: () => void }) {
  const p = view.probation;
  const decisions = useQuery({
    queryKey: ['decision', 'employee', p.employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Employee/{id}/Decisions', { params: { path: { id: p.employeeId } } })),
    enabled: open,
  });
  const evaluations = useQuery({
    queryKey: ['evaluation', 'list', false, p.employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Evaluation', { params: { query: { Employee_ID: p.employeeId } } })),
    enabled: open,
  });
  const approvedDecisions = (decisions.data ?? []).filter((d) => d.decision.status === 'Approved');
  const approvedEvaluations = (evaluations.data ?? []).filter((e) => e.evaluation.status === 'Approved');
  return (
    <FormModal<Schemas['ConcludeProbationRequest']> open={open} width={640} title={vi.probation.conclude}
      extra={<Alert type="info" showIcon style={{ marginBottom: 12 }} message={vi.probation.concludeHint} />}
      onSubmit={async (x) => {
        const r = await unwrap(api.POST('/api/v1/Employee_Probation/{id}/Conclude', {
          params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion), body: { decisionId: x.decisionId, evaluationId: x.evaluationId ?? null },
        }));
        // Việc tiếp nhận còn mở chỉ cảnh báo (chốt 2026-11-13) – hiện cùng thông báo thành công.
        return r.warnings.length > 0 ? `${vi.common.done} ${r.warnings.join(' ')}` : undefined;
      }}
      invalidate={[['probation']]} onClose={onClose}>
      <Form.Item name="decisionId" label={vi.probation.decision} rules={required}>
        <Select loading={decisions.isFetching} options={approvedDecisions.map((d) => ({
          value: d.decision.id,
          label: `${d.decision.number} · ${d.decision.type} · ${vi.probation.effective} ${formatDate(d.decision.effectiveDate)}`,
        }))} />
      </Form.Item>
      <Form.Item name="evaluationId" label={vi.probation.evaluation}>
        <Select allowClear loading={evaluations.isFetching} options={approvedEvaluations.map((e) => ({
          value: e.evaluation.id, label: `${e.evaluation.period} · ${e.result ?? ''}`.slice(0, 120),
        }))} />
      </Form.Item>
    </FormModal>
  );
}

function TasksTable({ probation }: { probation: View }) {
  const { can, me } = useAuth();
  const users = useUserOptions();
  const [completing, setCompleting] = useState<Task | null>(null);
  const [waiving, setWaiving] = useState<Task | null>(null);
  const manage = can(P.probation.manage);
  const today = dayjs().format('YYYY-MM-DD');
  if (probation.tasks.length === 0) return <Alert type="info" showIcon message={vi.probation.noTemplate} />;
  return (
    <>
      <Table<Task> rowKey="id" size="small" pagination={false} title={() => vi.probation.tasks} dataSource={probation.tasks} columns={[
        { title: vi.hr.taskType, dataIndex: 'type' },
        { title: vi.crm.owner, dataIndex: 'ownerUserId', render: (u: string) => probation.people[u] ?? users.name(u) },
        {
          title: vi.crm.dueAt, dataIndex: 'dueDate', width: 120,
          render: (d: string | null, t) => <span style={{ color: t.status === 'Open' && d && d < today ? '#cf1322' : undefined }}>{formatDate(d)}</span>,
        },
        { title: vi.common.status, dataIndex: 'status', width: 110, render: (s: string) => <StatusTag status={s} /> },
        {
          title: '', width: 200, render: (_, t) => t.status === 'Open' && (
            <Space>
              {(manage || t.ownerUserId === me?.userId) && <Button size="small" onClick={() => setCompleting(t)}>{vi.probation.markDone}</Button>}
              {manage && <Button size="small" onClick={() => setWaiving(t)}>{vi.hr.waive}</Button>}
            </Space>
          ),
        },
      ]} />
      <FormModal<{ evidenceDocumentId: string }> open={completing !== null} title={vi.probation.markDone}
        onSubmit={(x) => unwrap(api.POST('/api/v1/Onboarding_Task/{id}/Complete', {
          params: { path: { id: completing!.id } }, body: x, headers: ifMatch(completing!.rowVersion),
        }))}
        invalidate={[['probation']]} onClose={() => setCompleting(null)}>
        <Form.Item name="evidenceDocumentId" label={vi.hr.evidence} rules={required}><DocumentSelect /></Form.Item>
      </FormModal>
      <ReasonModal open={waiving !== null} title={vi.hr.waive}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Onboarding_Task/{id}/Waive', {
          params: { path: { id: waiving!.id } }, body: { reason }, headers: ifMatch(waiving!.rowVersion),
        }))}
        invalidate={[['probation']]} onClose={() => setWaiving(null)} />
    </>
  );
}

