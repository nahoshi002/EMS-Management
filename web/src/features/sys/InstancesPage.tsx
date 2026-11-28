import { useQuery } from '@tanstack/react-query';
import { Alert, AutoComplete, Button, Card, Col, DatePicker, Descriptions, Drawer, Row, Select, Space, Table } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { ReasonModal } from '@/shared/FormModal';
import { useDepartmentOptions, useUserOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, ReportFileButtons, useOpenParam } from '@/shared/PageParts';
import { ResourceLink } from '@/shared/resourceLinks';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { resourceTypeLabel, resourceTypeOptions } from './WorkflowsPage';
import { BarList, ChartCard } from '@/shared/charts';

type Instance = Schemas['WorkflowInstanceListItemDto'];
type InstanceStatus = 'Draft' | 'Submitted' | 'In_Review' | 'Approved' | 'Rejected' | 'Needs_Revision' | 'Cancelled';
const running = ['Submitted', 'In_Review'];

/** API-SYS-01/03, FR-SYS-003/004: quy trình trong phạm vi quyền – rút (người trình), hủy, xác định lại người duyệt khi giữ chờ. */
export function InstancesPage() {
  const list = useListState();
  const users = useUserOptions();
  const [status, setStatus] = useState<InstanceStatus>();
  const [resourceType, setResourceType] = useState<string>();
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  useEffect(() => { if (openId) { setViewing(openId); clearOpen(); } /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [openId]);
  const q = useQuery({
    queryKey: ['workflowInstance', 'list', list.query, status, resourceType],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Instance', {
      params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(resourceType ? { Resource_Type: resourceType } : {}) } },
    })),
  });
  return (
    <Card title={vi.sys.instances}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        searchPlaceholder={vi.common.searchSubmitter} // phiên duyệt không có mã/tên – tìm theo người trình (ui-gaps 2026-11-22)
        exportType="Workflow_Instance"
        exportParams={{ ...list.query, Status: status, Resource_Type: resourceType }}
        onReload={() => void q.refetch()}
        filters={(
          <>
            <Select allowClear placeholder={vi.common.status} style={{ width: 160 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
              options={statusOptions(['Draft', 'Submitted', 'In_Review', 'Approved', 'Rejected', 'Needs_Revision', 'Cancelled'])} />
            <AutoComplete allowClear placeholder={vi.sys.resourceType} style={{ width: 240 }} options={resourceTypeOptions}
              filterOption={(i, o) => String(o?.value ?? '').toLowerCase().includes(i.toLowerCase())}
              onChange={(v?: string) => { setResourceType(v?.trim() || undefined); list.resetPage(); }} />
          </>
        )}
      />
      <Table<Instance> rowKey="id" loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)} columns={list.columns([
        { title: vi.sys.resourceType, dataIndex: 'resourceType', render: (t: string) => resourceTypeLabel(t) },
        { title: vi.sys.resourceId, render: (_, i) => <ResourceLink type={i.resourceType} id={i.resourceId} /> },
        { title: vi.common.submitter, dataIndex: 'submittedByUserId', render: (id: string | null) => users.name(id) },
        { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
        { title: vi.labels.taoLuc, dataIndex: 'createdAt', width: 150, render: formatDateTime },
        { title: '', width: 90, render: (_, i) => <Button size="small" onClick={() => setViewing(i.id)}>{vi.common.detail}</Button> },
      ], q.data)} />
      <InstanceDrawer instanceId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function InstanceDrawer({ instanceId, onClose }: { instanceId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const users = useUserOptions();
  const [modal, setModal] = useState<'withdraw' | 'cancel' | null>(null);
  const q = useQuery({
    queryKey: ['workflowInstance', 'detail', instanceId],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Instance/{id}', { params: { path: { id: instanceId! } } })),
    enabled: instanceId !== null,
  });
  const i = q.data?.instance;
  const tag = i ? ifMatch(i.rowVersion) : undefined;
  const resolve = useApiMutation(
    () => unwrap(api.POST('/api/v1/Workflow_Instance/{id}/Resolve-Approvers', { params: { path: { id: i!.id } } })),
    { invalidate: [['workflowInstance']] },
  );
  const isRunning = i ? running.includes(i.status) : false;
  return (
    <Drawer open={instanceId !== null} onClose={onClose} width={900} destroyOnHidden title={i ? `${resourceTypeLabel(i.resourceType)} · ${formatDateTime(i.createdAt)}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {i && q.data && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={vi.common.status}><StatusTag status={i.status} /></Descriptions.Item>
            <Descriptions.Item label={vi.sys.resourceId}><ResourceLink type={i.resourceType} id={i.resourceId} /></Descriptions.Item>
          </Descriptions>
          <Space wrap>
            {can(P.workflowInstance.create) && isRunning && <Button size="small" onClick={() => setModal('withdraw')}>{vi.sys.withdraw}</Button>}
            {can(P.workflowInstance.cancel) && isRunning && <Button size="small" danger onClick={() => setModal('cancel')}>{vi.sys.cancelInstance}</Button>}
            {can(P.workflowInstance.manage) && i.status === 'Submitted' && (
              <ConfirmButton title={`${vi.sys.resolveApprovers}?`} onConfirm={() => resolve.mutate()}>{vi.sys.resolveApprovers}</ConfirmButton>
            )}
          </Space>
          <Table size="small" rowKey="id" pagination={false} title={() => vi.sys.tasks} dataSource={q.data.tasks} columns={[
            { title: vi.sys.stepCodeCol, dataIndex: 'stepCode', width: 120 },
            { title: vi.sys.assignee, dataIndex: 'assignedUserId', render: (id: string, t) => <>{users.name(id)}{t.delegationId && ` (${vi.approval.viaDelegation})`}</> },
            { title: vi.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
            { title: vi.sys.decision, dataIndex: 'decision', width: 120, render: (d: string | null) => (d ? <StatusTag status={d} /> : null) },
            { title: vi.shared.reason, dataIndex: 'reason' },
            { title: vi.sys.decidedAt, dataIndex: 'decidedAt', width: 150, render: formatDateTime },
          ]} />
          <ReasonModal open={modal === 'withdraw'} title={vi.sys.withdraw}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Workflow_Instance/{id}/Withdraw', { params: { path: { id: i.id } }, body: { reason }, headers: tag }))}
            invalidate={[['workflowInstance'], ['approval']]} onClose={() => setModal(null)} />
          <ReasonModal open={modal === 'cancel'} title={vi.sys.cancelInstance}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Workflow_Instance/{id}/Cancel', { params: { path: { id: i.id } }, body: { reason }, headers: tag }))}
            invalidate={[['workflowInstance'], ['approval']]} onClose={() => setModal(null)} />
        </Space>
      )}
    </Drawer>
  );
}

/** API-SYS-06, FR-SYS-008: báo cáo quy trình – loại × trạng thái, thời gian xử lý, theo đơn vị người trình, hàng chờ. */
export function WorkflowReportPage() {
  const users = useUserOptions();
  const departments = useDepartmentOptions();
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs()]);
  const query = { From: toDateOnly(range[0])!, To: toDateOnly(range[1])! };
  const q = useQuery({
    queryKey: ['workflowInstance', 'report', query.From, query.To],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Instance/Report', { params: { query } })),
  });
  const r = q.data;
  const csv = (section: string) => void downloadFile(`/api/v1/Workflow_Instance/Report?From=${query.From}&To=${query.To}&Format=csv&Section=${section}`, `bao-cao-quy-trinh-${section}.csv`);
  return (
    <Card title={vi.sys.report} extra={(
      <Space>
        {['Summary', 'Units', 'Queue'].map((s) => <Button key={s} size="small" onClick={() => csv(s)}>{vi.sys.downloadCsv} {s}</Button>)}
        <ReportFileButtons path="/api/v1/Workflow_Instance/Report" params={query} name="bao-cao-quy-trinh" />
      </Space>
    )}>
      <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} style={{ marginBottom: 12 }}
        onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={vi.sys.total}>{r.total}</Descriptions.Item>
            <Descriptions.Item label={vi.sys.heldForApprovers}>{r.heldForApprovers.length}</Descriptions.Item>
          </Descriptions>
          <Row gutter={[12, 12]}>
            <Col xs={24} lg={8}>
              <ChartCard title={vi.charts.byResourceType}>
                <BarList items={Object.entries(r.statuses.reduce<Record<string, number>>((acc, x) => ({ ...acc, [x.resourceType]: (acc[x.resourceType] ?? 0) + x.count }), {}))
                  .map(([k, v]) => ({ key: k, label: resourceTypeLabel(k), value: v }))} />
              </ChartCard>
            </Col>
            <Col xs={24} lg={8}>
              <ChartCard title={vi.charts.averageHours}>
                <BarList format={(h) => `${h.toLocaleString('vi-VN', { maximumFractionDigits: 1 })} giờ`}
                  items={r.durations.map((x) => ({ key: x.resourceType, label: resourceTypeLabel(x.resourceType), value: x.averageHours }))} />
              </ChartCard>
            </Col>
            <Col xs={24} lg={8}>
              <ChartCard title={vi.charts.byUnit}>
                <BarList items={r.units.map((u) => ({ key: u.departmentId ?? 'none', label: u.departmentName ?? (u.departmentId ? departments.name(u.departmentId) : vi.shared.unknown), value: u.total }))} />
              </ChartCard>
            </Col>
          </Row>
          <Space align="start" wrap>
            <Table size="small" rowKey={(x) => `${x.resourceType}-${x.status}`} pagination={false} title={() => `${vi.sys.resourceType} × ${vi.common.status}`} dataSource={r.statuses} columns={[
              { title: vi.sys.resourceType, dataIndex: 'resourceType', render: resourceTypeLabel },
              { title: vi.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
              { title: vi.sys.total, dataIndex: 'count', width: 80 },
            ]} />
            <Table size="small" rowKey="resourceType" pagination={false} title={() => vi.shared.durations} dataSource={r.durations} columns={[
              { title: vi.sys.resourceType, dataIndex: 'resourceType', render: resourceTypeLabel },
              { title: vi.sys.completed, dataIndex: 'completed', width: 100 },
              { title: vi.sys.averageHours, dataIndex: 'averageHours', width: 100, render: (h: number) => h.toFixed(1) },
            ]} />
          </Space>
          <Table size="small" rowKey={(x) => x.departmentId ?? 'none'} pagination={false} title={() => vi.shared.bySubmitterUnit} dataSource={r.units} columns={[
            { title: vi.labels.donVi, render: (_, u) => (u.departmentId ? `${u.departmentCode ?? ''} – ${u.departmentName ?? departments.name(u.departmentId)}` : vi.shared.unknown) },
            { title: vi.sys.total, dataIndex: 'total', width: 80 },
            { title: vi.sys.running, dataIndex: 'running', width: 90 },
            { title: vi.labels.daDuyet, dataIndex: 'approved', width: 90 },
            { title: vi.sys.rejectedOrReturned, dataIndex: 'rejectedOrReturned', width: 120 },
            { title: vi.labels.daHuy, dataIndex: 'cancelled', width: 80 },
          ]} />
          <Table size="small" rowKey={(x) => `${x.resourceType}-${x.stepCode}-${x.assignedUserId}`} pagination={false} title={() => vi.shared.currentQueue} dataSource={r.queue} columns={[
            { title: vi.sys.resourceType, dataIndex: 'resourceType', render: resourceTypeLabel },
            { title: vi.sys.stepCodeCol, dataIndex: 'stepCode', width: 120 },
            { title: vi.sys.assignee, dataIndex: 'assignedUserId', render: (id: string) => users.name(id) },
            { title: vi.sys.pending, dataIndex: 'pending', width: 90 },
            { title: vi.sys.oldestDays, dataIndex: 'oldestPendingDays', width: 150 },
          ]} />
        </Space>
      )}
    </Card>
  );
}
