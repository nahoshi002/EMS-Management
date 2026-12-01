import { PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, DatePicker, Drawer, Form, Input, InputNumber, Progress, Select, Space, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDateTime, toIsoOffset } from '@/shared/dates';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { UserSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Task = Schemas['ProjectTaskDto'];

interface TaskValues {
  parentTaskId: string | null;
  name: string;
  ownerUserId: string;
  dueAt: Dayjs | null;
  reason?: string | null;
}

/** FR-PRJ-002/003: công việc (cha/con, người phụ trách, hạn), cập nhật tiến độ, vướng mắc, phụ thuộc (NV-08). */
const taskValues = (t: Task) => ({ parentTaskId: t.parentTaskId, name: t.name, ownerUserId: t.ownerUserId, dueAt: t.dueAt ? dayjs(t.dueAt) : null });

export function TasksPanel({ projectId }: { projectId: string }) {
  const { can } = useAuth();
  const users = useUserOptions();
  const [editing, setEditing] = useState<Task | null | undefined>(undefined);
  const [viewing, setViewing] = useState<string | null>(null);
  const key = ['project', 'tasks', projectId];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Project/{id}/Project_Task', { params: { path: { id: projectId } } })) });
  const tasks = q.data ?? [];
  const nameOf = (id: string | null) => tasks.find((t) => t.id === id)?.name ?? '';

  return (
    <>
      {can(P.project.manage) && <Button type="primary" icon={<PlusOutlined />} style={{ marginBottom: 12 }} onClick={() => setEditing(null)}>{tx.common.create}</Button>}
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ClientTable<Task>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={tasks}
        pageSize={50}
        columns={[
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.prj.parentTask, dataIndex: 'parentTaskId', render: (id: string | null) => nameOf(id) },
          { title: tx.prj.owner, dataIndex: 'ownerUserId', render: (id: string) => users.name(id) },
          { title: tx.prj.dueAt, dataIndex: 'dueAt', width: 140, render: formatDateTime },
          { title: tx.prj.progress, dataIndex: 'progress', width: 140, render: (n: number) => <Progress percent={Math.round(n)} size="small" /> },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          {
            title: '', width: 150,
            render: (_, t) => (
              <Space>
                <Button size="small" onClick={() => setViewing(t.id)}>{tx.common.detail}</Button>
                {can(P.project.manage) && !['Completed', 'Cancelled'].includes(t.status) && <Button size="small" onClick={() => setEditing(t)}>{tx.common.edit}</Button>}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<TaskValues>
        open={editing !== undefined}
        title={editing ? `${tx.common.edit} ${editing.name}` : `${tx.common.create} ${tx.prj.tasks.toLowerCase()}`}
        initialValues={editing ? taskValues(editing) : {}}
        versioned={editing ? {
          rowVersion: editing.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Project_Task/{id}', { params: { path: { id: editing.id } } }))).task;
            return { values: taskValues(x), rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'name', label: tx.common.name },
            { name: 'parentTaskId', label: tx.prj.parentTask, format: (v) => tasks.find((t) => t.id === v)?.name ?? '—' },
            { name: 'ownerUserId', label: tx.prj.owner, format: (v) => users.name(v as string | null) || '—' },
            { name: 'dueAt', label: tx.prj.dueAt, format: (v) => (v ? (v as Dayjs).format('DD/MM/YYYY HH:mm') : '—') },
          ],
        } : undefined}
        onSubmit={(v, rv) => {
          const common = { parentTaskId: v.parentTaskId ?? null, name: v.name, ownerUserId: v.ownerUserId, dueAt: toIsoOffset(v.dueAt) };
          return editing
            ? unwrap(api.PATCH('/api/v1/Project_Task/{id}', { params: { path: { id: editing.id } }, body: { ...common, reason: v.reason || null }, headers: ifMatch(rv ?? editing.rowVersion) }))
            : unwrap(api.POST('/api/v1/Project_Task', { body: { ...common, projectId } }));
        }}
        invalidate={[key, ['project', 'detail', projectId]]}
        onClose={() => setEditing(undefined)}
      >
        <Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="parentTaskId" label={tx.prj.parentTask}>
          <Select allowClear options={tasks.filter((t) => t.id !== editing?.id).map((t) => ({ value: t.id, label: t.name }))} />
        </Form.Item>
        <Form.Item name="ownerUserId" label={tx.prj.owner} rules={required}><UserSelect /></Form.Item>
        <Form.Item name="dueAt" label={tx.prj.dueAt}><DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" /></Form.Item>
        {editing && <Form.Item name="reason" label={tx.prj.reschedReason}><Input /></Form.Item>}
      </FormModal>
      <TaskDrawer taskId={viewing} tasks={tasks} onClose={() => setViewing(null)} listKey={key} />
    </>
  );
}

function TaskDrawer({ taskId, tasks, onClose, listKey }: { taskId: string | null; tasks: Task[]; onClose: () => void; listKey: unknown[] }) {
  const { can } = useAuth();
  const [updating, setUpdating] = useState(false);
  const [depending, setDepending] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const key = ['projectTask', 'detail', taskId];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Project_Task/{id}', { params: { path: { id: taskId! } } })), enabled: taskId !== null });
  const d = q.data;
  const t = d?.task;
  const nameOf = (id: string) => tasks.find((x) => x.id === id)?.name ?? id.slice(0, 8);
  const invalidate = [key, listKey];

  const act = useApiMutation(
    async ({ action, depId, depVersion }: { action: 'Complete' | 'Reopen' | 'RemoveDep'; depId?: string; depVersion?: string }): Promise<unknown> => {
      if (action === 'RemoveDep') return unwrap(api.POST('/api/v1/Project_Task_Dependency/{id}/Remove', { params: { path: { id: depId! } }, headers: ifMatch(depVersion!) }));
      const opts = { params: { path: { id: t!.id } }, headers: ifMatch(t!.rowVersion) };
      return action === 'Complete' ? unwrap(api.POST('/api/v1/Project_Task/{id}/Complete', opts)) : unwrap(api.POST('/api/v1/Project_Task/{id}/Reopen', opts));
    },
    { invalidate },
  );

  return (
    <Drawer open={taskId !== null} onClose={onClose} width={860} destroyOnHidden title={t?.name ?? tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {t && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space wrap>
            <StatusTag status={t.status} />
            <Progress percent={Math.round(t.progress)} size="small" style={{ width: 160 }} />
            {d.openIssueIds.length > 0 && <Tag color="red">{tx.prj.openIssues}: {d.openIssueIds.length}</Tag>}
          </Space>
          <Space wrap>
            {can(P.projectTask.update) && !['Completed', 'Cancelled'].includes(t.status) && <Button size="small" type="primary" onClick={() => setUpdating(true)}>{tx.prj.addUpdate}</Button>}
            {can(P.project.manage) && !['Completed', 'Cancelled'].includes(t.status) && <Button size="small" onClick={() => setDepending(true)}>{tx.prj.addDependency}</Button>}
            {can(P.projectTask.update) && t.status !== 'Completed' && t.status !== 'Cancelled' && (
              <ConfirmButton title={tx.labels.hoanThanhCongViecKhongDong} onConfirm={() => act.mutate({ action: 'Complete' })}>{tx.shared.complete}</ConfirmButton>
            )}
            {can(P.projectTask.update) && t.status === 'Completed' && (
              <ConfirmButton title={`${tx.cs.reopen}?`} onConfirm={() => act.mutate({ action: 'Reopen' })}>{tx.cs.reopen}</ConfirmButton>
            )}
            {can(P.project.manage) && !['Completed', 'Cancelled'].includes(t.status) && <Button size="small" danger onClick={() => setCancelling(true)}>{tx.shared.cancel}</Button>}
          </Space>
          <ClientTable rowKey="id" size="small" title={() => tx.prj.dependencies} dataSource={d.dependencies.filter((x) => x.status === 'Active')}
            columns={[
              { title: tx.prj.tasks, dataIndex: 'predecessorTaskId', render: nameOf },
              { title: '', width: 90, render: (_, dep) => can(P.project.manage) && (
                <ConfirmButton title={tx.labels.goPhuThuoc} danger onConfirm={() => act.mutate({ action: 'RemoveDep', depId: dep.id, depVersion: dep.rowVersion })}>{tx.eml.remove}</ConfirmButton>
              ) },
            ]} />
          <ClientTable rowKey="id" size="small" title={() => tx.prj.updates} dataSource={[...d.updates].reverse()} pageSize={10}
            columns={[
              { title: tx.common.createdAt, dataIndex: 'createdAt', width: 140, render: formatDateTime },
              { title: tx.prj.kind, dataIndex: 'kind', width: 140, render: (k: string) => <Tag color={k === 'Issue' ? 'red' : k === 'Issue_Resolved' ? 'green' : undefined}>{tx.prj.kinds[k] ?? k}</Tag> },
              { title: tx.prj.progress, dataIndex: 'progress', width: 90 },
              { title: tx.shared.note, dataIndex: 'note' },
            ]} />
          <FormModal<{ kind: string; progress: number | null; note: string | null; relatedUpdateId: string | null }>
            open={updating}
            title={tx.prj.addUpdate}
            initialValues={{ kind: 'Progress', progress: t.progress }}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Project_Task/{id}/Update', {
              params: { path: { id: t.id } },
              body: { kind: v.kind, progress: v.kind === 'Progress' ? v.progress ?? null : null, note: v.note || null, relatedUpdateId: v.relatedUpdateId ?? null },
            }))}
            invalidate={invalidate}
            onClose={() => setUpdating(false)}
          >
            <Form.Item name="kind" label={tx.prj.kind} rules={required}><Select options={Object.entries(tx.prj.kinds).map(([value, label]) => ({ value, label }))} /></Form.Item>
            <Form.Item name="progress" label={tx.prj.progress}><InputNumber min={0} max={100} /></Form.Item>
            <Form.Item name="relatedUpdateId" label={tx.shared.resolvedIssue}>
              <Select allowClear options={d.updates.filter((u) => u.kind === 'Issue' && d.openIssueIds.includes(u.id)).map((u) => ({ value: u.id, label: u.note ?? u.id }))} />
            </Form.Item>
            <Form.Item name="note" label={tx.shared.note}><Input.TextArea rows={3} /></Form.Item>
          </FormModal>
          <FormModal<{ predecessorTaskId: string }>
            open={depending}
            title={tx.prj.addDependency}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Project_Task/{id}/Dependency', { params: { path: { id: t.id } }, body: v }))}
            invalidate={invalidate}
            onClose={() => setDepending(false)}
          >
            <Form.Item name="predecessorTaskId" label={tx.prj.dependencies} rules={required}>
              <Select showSearch optionFilterProp="label" options={tasks.filter((x) => x.id !== t.id).map((x) => ({ value: x.id, label: x.name }))} />
            </Form.Item>
          </FormModal>
          <ReasonModal
            open={cancelling}
            title={`${tx.shared.cancel} ${t.name}`}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Project_Task/{id}/Cancel', { params: { path: { id: t.id } }, body: { reason }, headers: ifMatch(t.rowVersion) }))}
            invalidate={invalidate}
            onClose={() => setCancelling(false)}
          />
        </Space>
      )}
    </Drawer>
  );
}
