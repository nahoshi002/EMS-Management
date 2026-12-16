import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Descriptions, Drawer, Form, Input, Space, Tabs, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, formatDateTime } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { DocumentSelect, UserSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { PlanFields, planToRequest, planToValues, type PlanValues } from './PlanFields';
import { ProjectCostPanel, ProjectRiskPanel } from './ProjectExtras';
import { TasksPanel } from './TasksPanel';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { useSubmitLabel } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Detail = Schemas['ProjectDetailDto'];
type Milestone = Schemas['ProjectMilestoneDto'];

function PlanView({ view }: { view: Schemas['BaselineViewDto'] }) {
  const b = view.baseline;
  return (
    <Descriptions size="small" bordered column={2}>
      <Descriptions.Item label={tx.time.version}>v{b.versionNumber} <StatusTag status={b.status} /></Descriptions.Item>
      <Descriptions.Item label={tx.time.dateRange}>{formatDate(b.startDate)} → {formatDate(b.endDate)}</Descriptions.Item>
      <Descriptions.Item label={tx.prj.objective} span={2}>{b.objective}</Descriptions.Item>
      <Descriptions.Item label={tx.prj.scope} span={2}>{b.scope}</Descriptions.Item>
      <Descriptions.Item label={tx.prj.deliverables} span={2}>{b.deliverables}</Descriptions.Item>
      <Descriptions.Item label={tx.prj.budget}>{formatAmount(b.budgetAmount, b.currencyCode)}</Descriptions.Item>
      <Descriptions.Item label={tx.prj.changeReason}>{b.changeReason}</Descriptions.Item>
      <Descriptions.Item label={tx.prj.milestones} span={2}>
        {view.plan.milestones.map((m) => `${m.name} (${formatDate(m.dueDate)})`).join('; ')}
      </Descriptions.Item>
    </Descriptions>
  );
}

/** API-PRJ-03..05, FR-PRJ-005/007: kế hoạch có phiên bản, mốc nghiệm thu, công việc, rủi ro (WF10), chi phí. */
export function ProjectDrawer({ projectId, onClose }: { projectId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const submitLabel = useSubmitLabel('Project_Milestone'); // ADR-0010: tắt duyệt → "Xác nhận"
  const users = useUserOptions();
  const [editingProject, setEditingProject] = useState(false);
  const [planForm, setPlanForm] = useState<'edit' | 'new' | null>(null);
  const [accepting, setAccepting] = useState<Milestone | null>(null);
  const key = ['project', 'detail', projectId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Project/{id}', { params: { path: { id: projectId! } } })),
    enabled: projectId !== null,
  });
  const d: Detail | undefined = q.data;
  const p = d?.project;
  const canManage = can(P.project.manage);

  const act = useApiMutation(
    async ({ action }: { action: 'Submit' | 'Close' | 'Cancel' | 'CancelPlan' }): Promise<unknown> => {
      const path = { params: { path: { id: p!.id } } };
      if (action === 'Submit') return unwrap(api.POST('/api/v1/Project/{id}/Submit', path));
      if (action === 'Close') return unwrap(api.POST('/api/v1/Project/{id}/Close', { ...path, headers: ifMatch(p!.rowVersion) }));
      if (action === 'Cancel') return unwrap(api.POST('/api/v1/Project/{id}/Cancel', { ...path, headers: ifMatch(p!.rowVersion) }));
      const pb = d!.pending!.baseline;
      return unwrap(api.POST('/api/v1/Project/{id}/Baseline/{baselineId}/Cancel', { params: { path: { id: p!.id, baselineId: pb.id } }, headers: ifMatch(pb.rowVersion) }));
    },
    { invalidate: [['project'], ['workflowTask'], ['workflowProgress']] },
  );

  const pendingDraft = d?.pending?.baseline.status === 'Draft';

  return (
    <Drawer open={projectId !== null} onClose={onClose} width={1100} destroyOnHidden title={p ? `${p.code} · ${p.name}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {p && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space wrap>
            <StatusTag status={p.status} />
            <WorkflowProgressButton resourceType="Project" resourceId={p.id} />
            <span>{tx.prj.owner}: {users.name(p.ownerUserId)}</span>
            <span>{formatDate(p.startDate)} → {formatDate(p.endDate)}</span>
          </Space>
          <Space wrap>
            {canManage && ['Draft', 'Active'].includes(p.status) && <Button size="small" onClick={() => setEditingProject(true)}>{tx.common.edit}</Button>}
            {canManage && pendingDraft && <Button size="small" onClick={() => setPlanForm('edit')}>{tx.common.edit} {tx.prj.pendingPlan.toLowerCase()}</Button>}
            {canManage && p.status === 'Active' && !d.pending && <Button size="small" onClick={() => setPlanForm('new')}>{tx.prj.newBaseline}</Button>}
            {can(P.project.submit) && pendingDraft && (
              <SubmitButton resourceType={p.status === 'Draft' ? 'Project' : 'Project_Baseline'} hint={tx.prj.submitPlanHint} onConfirm={() => act.mutate({ action: 'Submit' })} />
            )}
            {canManage && pendingDraft && p.status === 'Active' && (
              <ConfirmButton title={`${tx.shared.cancel} ${tx.prj.pendingPlan.toLowerCase()}?`} danger onConfirm={() => act.mutate({ action: 'CancelPlan' })}>{tx.misc.cancelChanges}</ConfirmButton>
            )}
            {canManage && p.status === 'Draft' && (
              <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => act.mutate({ action: 'Cancel' })}>{tx.shared.cancel}</ConfirmButton>
            )}
            {can(P.project.submit) && p.status === 'Active' && (
              <ConfirmButton title={tx.prj.closeHint} onConfirm={() => act.mutate({ action: 'Close' })}>{tx.pur.close}</ConfirmButton>
            )}
          </Space>
          <Tabs
            destroyOnHidden
            items={[
              {
                key: 'plan',
                label: tx.prj.currentPlan,
                children: (
                  <Space direction="vertical" style={{ width: '100%' }}>
                    {d.current ? <PlanView view={d.current} /> : <Typography.Text type="secondary">—</Typography.Text>}
                    {d.pending && (<><Typography.Title level={5}>{tx.prj.pendingPlan}</Typography.Title><PlanView view={d.pending} /></>)}
                  </Space>
                ),
              },
              {
                key: 'milestones',
                label: tx.prj.milestones,
                children: (
                  <ClientTable<Milestone> rowKey="id" size="small" dataSource={d.milestones}
                    columns={[
                      { title: tx.common.name, dataIndex: 'name' },
                      { title: tx.prj.dueAt, dataIndex: 'dueDate', width: 120, render: formatDate },
                      { title: tx.prj.conclusion, dataIndex: 'acceptanceResult' },
                      { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
                      {
                        title: '', width: 160,
                        render: (_, m) => can(P.project.submit) && m.status === 'Planned' && p.status === 'Active' && (
                          <Button size="small" onClick={() => setAccepting(m)}>{tx.prj.acceptance}</Button>
                        ),
                      },
                    ]} />
                ),
              },
              { key: 'tasks', label: tx.prj.tasks, children: <TasksPanel projectId={p.id} /> },
              ...(can(P.risk.read) || can(P.correctiveAction.read) ? [{ key: 'risk', label: tx.prj.risks, children: <ProjectRiskPanel projectId={p.id} /> }] : []),
              ...(can(P.projectCost.read) ? [{ key: 'cost', label: tx.prj.cost, children: <ProjectCostPanel projectId={p.id} /> }] : []),
            ]}
          />
          <FormModal<{ name: string; ownerUserId: string }>
            open={editingProject}
            title={tx.common.edit}
            initialValues={{ name: p.name, ownerUserId: p.ownerUserId }}
            versioned={{
              rowVersion: p.rowVersion,
              reload: async () => {
                const x = (await unwrap(api.GET('/api/v1/Project/{id}', { params: { path: { id: p.id } } }))).project;
                return { values: { name: x.name, ownerUserId: x.ownerUserId }, rowVersion: x.rowVersion };
              },
              compare: [
                { name: 'name', label: tx.common.name },
                { name: 'ownerUserId', label: tx.prj.owner, format: (v) => users.name(v as string | null) || '—' },
              ],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Project/{id}', { params: { path: { id: p.id } }, body: v, headers: ifMatch(rv ?? p.rowVersion) }))}
            invalidate={[['project']]}
            onClose={() => setEditingProject(false)}
          >
            <Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item>
            <Form.Item name="ownerUserId" label={tx.prj.owner} rules={required} extra={tx.labels.doiChuTriChiKhiDu}><UserSelect /></Form.Item>
          </FormModal>
          <FormModal<PlanValues>
            open={planForm !== null}
            width={860}
            title={planForm === 'new' ? tx.prj.newBaseline : `${tx.common.edit} ${tx.prj.pendingPlan.toLowerCase()}`}
            initialValues={planForm === 'edit' && d.pending ? planToValues(d.pending) : d.current ? planToValues(d.current, false) : undefined}
            versioned={planForm === 'edit' && d.pending ? {
              rowVersion: d.pending.baseline.rowVersion,
              reload: async () => {
                const x = (await unwrap(api.GET('/api/v1/Project/{id}', { params: { path: { id: p.id } } }))).pending;
                if (!x) throw new Error(tx.common.notFound);
                return { values: planToValues(x), rowVersion: x.baseline.rowVersion };
              },
              compare: [
                { name: 'objective', label: tx.prj.objective },
                { name: 'scope', label: tx.prj.scope },
                { name: 'deliverables', label: tx.prj.deliverables },
                { name: 'range', label: tx.time.dateRange, format: (v) => (Array.isArray(v) ? v.map((d: Dayjs | null) => (d ? d.format('DD/MM/YYYY') : '…')).join(' – ') : '—') },
                { name: 'budgetAmount', label: tx.prj.budget, format: (v) => (v === null || v === undefined ? '—' : formatAmount(v as number)) },
                { name: 'milestones', label: tx.prj.milestones },
              ],
            } : undefined}
            onSubmit={(v, rv) => {
              const body = planToRequest(v);
              if (planForm === 'new') return unwrap(api.POST('/api/v1/Project/{id}/Baseline', { params: { path: { id: p.id } }, body }));
              const pb = d.pending!.baseline;
              return unwrap(api.PATCH('/api/v1/Project/{id}/Baseline/{baselineId}', { params: { path: { id: p.id, baselineId: pb.id } }, body, headers: ifMatch(rv ?? pb.rowVersion) }));
            }}
            invalidate={[['project']]}
            onClose={() => setPlanForm(null)}
          >
            <PlanFields showReason={planForm === 'new' || (d.pending?.baseline.versionNumber ?? 1) > 1} />
          </FormModal>
          <FormModal<Schemas['SubmitMilestoneRequest']>
            open={accepting !== null}
            title={`${tx.prj.acceptance} · ${accepting?.name ?? ''}`}
            okText={submitLabel.label}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Project_Milestone/{id}/Submit', { params: { path: { id: accepting!.id } }, body: v, headers: ifMatch(accepting!.rowVersion) }))}
            invalidate={[['project'], ['workflowTask'], ['workflowProgress']]}
            onClose={() => setAccepting(null)}
          >
            <Form.Item name="documentId" label={tx.prj.evidence} rules={required}><DocumentSelect context="PRJ.MilestoneAcceptance" /></Form.Item>
            <Form.Item name="conclusion" label={tx.prj.conclusion} rules={required}><Input.TextArea rows={3} /></Form.Item>
          </FormModal>
          <Typography.Text type="secondary">{tx.common.updatedAt}: {formatDateTime(p.updatedAt ?? p.createdAt)}</Typography.Text>
        </Space>
      )}
    </Drawer>
  );
}
