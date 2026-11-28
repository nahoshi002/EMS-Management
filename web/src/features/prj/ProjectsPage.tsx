import { useQuery } from '@tanstack/react-query';
import { Button, Card, Form, Input, Select, Table } from 'antd';
import { useEffect, useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ListToolbar, useOpenParam } from '@/shared/PageParts';
import { UserSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { PlanFields, planToRequest, type PlanValues } from './PlanFields';
import { ProjectDrawer } from './ProjectDrawer';
import { useUrlFilters } from '@/shared/urlFilters';

type Project = Schemas['ProjectDto'];
type ProjectStatus = 'Draft' | 'Active' | 'Closed' | 'Cancelled';
const required = [{ required: true, message: vi.common.required }];

/** API-PRJ-01/02: danh mục dự án; đề xuất (nháp) kèm kế hoạch phiên bản 1. */
export function ProjectsPage() {
  const { can } = useAuth();
  const list = useListState();
  const users = useUserOptions();
  const url = useUrlFilters();
  const [status, setStatus] = useState<ProjectStatus | undefined>(() => url.get('Status') as ProjectStatus | undefined);
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();

  useEffect(() => {
    if (!openId) return;
    setViewing(openId);
    clearOpen();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const q = useQuery({
    queryKey: ['project', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Project', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });

  return (
    <Card title={vi.prj.projects}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Project" exportParams={{ ...list.query, Status: status }}
        onCreate={can(P.project.create) ? () => setCreating(true) : undefined}
        filters={<Select allowClear placeholder={vi.common.status} style={{ width: 160 }} options={statusOptions(['Draft', 'Active', 'Closed', 'Cancelled'])}
          value={status} onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <Table<Project>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 130 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.prj.owner, dataIndex: 'ownerUserId', render: (id: string) => users.name(id) },
          { title: vi.time.startDate, dataIndex: 'startDate', width: 110, render: formatDate },
          { title: vi.time.endDate, dataIndex: 'endDate', width: 110, render: formatDate },
          { title: vi.time.version, dataIndex: 'baselineVersion', width: 90 },
          { title: vi.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, p) => <Button size="small" onClick={() => setViewing(p.id)}>{vi.common.detail}</Button> },
        ], q.data)}
      />
      <FormModal<PlanValues & { code: string; name: string; ownerUserId: string }>
        open={creating}
        width={860}
        title={`${vi.common.create} ${vi.prj.projects.toLowerCase()}`}
        initialValues={{ currencyCode: 'VND', range: [dayjs(), null], milestones: [] }}
        onSubmit={async (v) => {
          const created = await unwrap(api.POST('/api/v1/Project', { body: { code: v.code, name: v.name, ownerUserId: v.ownerUserId, plan: planToRequest(v) } }));
          setViewing(created.project.id);
        }}
        invalidate={[['project']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="code" label={vi.common.code} rules={required}><Input /></Form.Item>
        <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
        <Form.Item name="ownerUserId" label={vi.prj.owner} rules={required}><UserSelect /></Form.Item>
        <PlanFields showReason={false} />
      </FormModal>
      <ProjectDrawer projectId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}
