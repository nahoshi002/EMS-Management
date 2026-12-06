import { useQuery } from '@tanstack/react-query';
import { ApartmentOutlined, ClockCircleOutlined, DownloadOutlined, FileTextOutlined, InboxOutlined, PauseCircleOutlined, SyncOutlined } from '@ant-design/icons';
import { Alert, AutoComplete, Button, Card, Col, Descriptions, Drawer, Row, Select, Space, Table } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { ReasonModal } from '@/shared/FormModal';
import { useDepartmentOptions, useUserOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, ReportFileButtons, useOpenParamEffect } from '@/shared/PageParts';
import { KpiGrid, PeriodFilter, ReportSection, ReportShell, toneIf } from '@/shared/reportKit';
import { ResourceLink } from '@/shared/resourceLinks';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { resourceTypeLabel, resourceTypeOptions } from './WorkflowsPage';
import { BarList, ChartCard } from '@/shared/charts';
import { ClientTable } from '@/shared/ClientTable';
import { StackedBars } from '@/shared/chartForms';
import { tx, locale } from '@/i18n';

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
  useOpenParamEffect((id) => setViewing(id));
  const q = useQuery({
    queryKey: ['workflowInstance', 'list', list.query, status, resourceType],
    queryFn: () => unwrap(api.GET('/api/v1/Workflow_Instance', {
      params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(resourceType ? { Resource_Type: resourceType } : {}) } },
    })),
  });
  return (
    <Card title={tx.sys.instances}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        searchPlaceholder={tx.common.searchSubmitter} // phiên duyệt không có mã/tên – tìm theo người trình (ui-gaps 2026-11-22)
        exportType="Workflow_Instance"
        exportParams={{ ...list.query, Status: status, Resource_Type: resourceType }}
        onReload={() => void q.refetch()}
        filters={(
          <>
            <Select allowClear placeholder={tx.common.status} style={{ width: 160 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
              options={statusOptions(['Draft', 'Submitted', 'In_Review', 'Approved', 'Rejected', 'Needs_Revision', 'Cancelled'])} />
            <AutoComplete allowClear placeholder={tx.sys.resourceType} style={{ width: 240 }} options={resourceTypeOptions}
              filterOption={(i, o) => String(o?.value ?? '').toLowerCase().includes(i.toLowerCase())}
              onChange={(v?: string) => { setResourceType(v?.trim() || undefined); list.resetPage(); }} />
          </>
        )}
      />
      <Table<Instance> rowKey="id" loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)} columns={list.columns([
        { title: tx.sys.resourceType, dataIndex: 'resourceType', render: (t: string) => resourceTypeLabel(t) },
        { title: tx.sys.resourceId, render: (_, i) => <ResourceLink type={i.resourceType} id={i.resourceId} /> },
        { title: tx.common.submitter, dataIndex: 'submittedByUserId', render: (id: string | null) => users.name(id) },
        { title: tx.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
        { title: tx.labels.taoLuc, dataIndex: 'createdAt', width: 150, render: formatDateTime },
        { title: '', width: 90, render: (_, i) => <Button size="small" onClick={() => setViewing(i.id)}>{tx.common.detail}</Button> },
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
    <Drawer open={instanceId !== null} onClose={onClose} width={900} destroyOnHidden title={i ? `${resourceTypeLabel(i.resourceType)} · ${formatDateTime(i.createdAt)}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {i && q.data && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={tx.common.status}><StatusTag status={i.status} /></Descriptions.Item>
            <Descriptions.Item label={tx.sys.resourceId}><ResourceLink type={i.resourceType} id={i.resourceId} /></Descriptions.Item>
          </Descriptions>
          <Space wrap>
            {can(P.workflowInstance.create) && isRunning && <Button size="small" onClick={() => setModal('withdraw')}>{tx.sys.withdraw}</Button>}
            {can(P.workflowInstance.cancel) && isRunning && <Button size="small" danger onClick={() => setModal('cancel')}>{tx.sys.cancelInstance}</Button>}
            {can(P.workflowInstance.manage) && i.status === 'Submitted' && (
              <ConfirmButton title={`${tx.sys.resolveApprovers}?`} onConfirm={() => resolve.mutate()}>{tx.sys.resolveApprovers}</ConfirmButton>
            )}
          </Space>
          <ClientTable size="small" rowKey="id" title={() => tx.sys.tasks} dataSource={q.data.tasks} columns={[
            { title: tx.sys.stepCodeCol, dataIndex: 'stepCode', width: 120 },
            { title: tx.sys.assignee, dataIndex: 'assignedUserId', render: (id: string, t) => <>{users.name(id)}{t.delegationId && ` (${tx.approval.viaDelegation})`}</> },
            { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
            { title: tx.sys.decision, dataIndex: 'decision', width: 120, render: (d: string | null) => (d ? <StatusTag status={d} /> : null) },
            { title: tx.shared.reason, dataIndex: 'reason' },
            { title: tx.sys.decidedAt, dataIndex: 'decidedAt', width: 150, render: formatDateTime },
          ]} />
          <ReasonModal open={modal === 'withdraw'} title={tx.sys.withdraw}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Workflow_Instance/{id}/Withdraw', { params: { path: { id: i.id } }, body: { reason }, headers: tag }))}
            invalidate={[['workflowInstance'], ['approval']]} onClose={() => setModal(null)} />
          <ReasonModal open={modal === 'cancel'} title={tx.sys.cancelInstance}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Workflow_Instance/{id}/Cancel', { params: { path: { id: i.id } }, body: { reason }, headers: tag }))}
            invalidate={[['workflowInstance'], ['approval']]} onClose={() => setModal(null)} />
        </Space>
      )}
    </Drawer>
  );
}

const STATUS_ORDER = ['Approved', 'Completed', 'In_Progress', 'Running', 'Pending', 'Returned', 'Rejected', 'Cancelled'];
const statusRank = (s: string) => (STATUS_ORDER.indexOf(s) < 0 ? STATUS_ORDER.length : STATUS_ORDER.indexOf(s));

/**
 * API-SYS-06, FR-SYS-008 – báo cáo HÀNG CHỜ quy trình duyệt. Thứ tự: chỉ số (việc đang chờ, chờ lâu nhất) →
 * "Cần xử lý trước": hàng chờ hiện tại theo người duyệt, chờ lâu nhất lên đầu → số hồ sơ theo loại / thời gian xử lý trung bình /
 * theo đơn vị người trình (xếp hạng) → bảng chi tiết.
 */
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
  const queue = r ? [...r.queue].sort((a, b) => (b.oldestPendingDays ?? 0) - (a.oldestPendingDays ?? 0)) : [];
  const pending = queue.reduce((t, x) => t + x.pending, 0);
  const oldest = queue[0]?.oldestPendingDays ?? 0;
  const running = r?.units.reduce((t, u) => t + u.running, 0) ?? 0;
  // Thứ tự trạng thái cố định để cùng một trạng thái mang cùng màu ở mọi biểu đồ (đã duyệt → đang chạy → từ chối/trả lại → hủy).
  const wfStatuses = [...new Set((r?.statuses ?? []).map((x) => x.status))].sort((a, b) => statusRank(a) - statusRank(b));
  return (
    <ReportShell icon={<ApartmentOutlined />} title={tx.sys.report} description={tx.reportKit.desc.workflow} error={q.error}
      filters={<PeriodFilter value={range} onChange={setRange} />}
      actions={(
        <>
          {['Summary', 'Units', 'Queue'].map((s) => <Button key={s} icon={<DownloadOutlined />} onClick={() => csv(s)}>{tx.sys.downloadCsv} {s}</Button>)}
          <ReportFileButtons path="/api/v1/Workflow_Instance/Report" params={query} name="bao-cao-quy-trinh" />
        </>
      )}>
      {r && (
        <>
          <KpiGrid items={[
            { label: tx.sys.total, value: r.total, icon: <FileTextOutlined /> },
            { label: tx.sys.running, value: running, icon: <SyncOutlined /> },
            { label: tx.reportKit.queueTotal, value: pending, icon: <InboxOutlined />, tone: toneIf(pending, 'warning') },
            { label: tx.reportKit.oldestDays, value: oldest, icon: <ClockCircleOutlined />, tone: oldest >= 3 ? 'danger' : 'default' },
            { label: tx.sys.heldForApprovers, value: r.heldForApprovers.length, icon: <PauseCircleOutlined />, tone: 'accent' },
          ]} />
          {queue.length > 0 && (
            <ReportSection title={tx.reportKit.priority}>
              <ClientTable size="small" rowKey={(x) => `${x.resourceType}-${x.stepCode}-${x.assignedUserId}`} title={() => tx.shared.currentQueue} dataSource={queue} columns={[
                { title: tx.sys.resourceType, dataIndex: 'resourceType', render: resourceTypeLabel },
                { title: tx.sys.stepCodeCol, dataIndex: 'stepCode', width: 120 },
                { title: tx.sys.assignee, dataIndex: 'assignedUserId', render: (id: string) => users.name(id) },
                { title: tx.sys.pending, dataIndex: 'pending', width: 90, align: 'right' },
                { title: tx.sys.oldestDays, dataIndex: 'oldestPendingDays', width: 150, align: 'right' },
              ]} />
            </ReportSection>
          )}
          <ReportSection title={tx.reportKit.analysis}>
            <Row gutter={[16, 16]}>
              <Col xs={24} xl={12}>
                <ChartCard title={tx.charts.byResourceType}>
                  <StackedBars series={wfStatuses.map((s) => (tx.status as Record<string, string>)[s] ?? s)}
                    rows={[...new Set(r.statuses.map((x) => x.resourceType))].map((t) => ({ key: t, label: resourceTypeLabel(t),
                      values: wfStatuses.map((s) => r.statuses.filter((x) => x.resourceType === t && x.status === s).reduce((n, x) => n + x.count, 0)) }))} />
                </ChartCard>
              </Col>
              <Col xs={24} xl={12}>
                <ChartCard title={tx.charts.averageHours}>
                  <BarList format={(h) => tx.misc.hours(h.toLocaleString(locale(), { maximumFractionDigits: 1 }))}
                    items={r.durations.map((x) => ({ key: x.resourceType, label: resourceTypeLabel(x.resourceType), value: x.averageHours }))} />
                </ChartCard>
              </Col>
              <Col xs={24}>
                <ChartCard title={tx.charts.byUnit}>
                  <StackedBars series={[tx.labels.daDuyet, tx.sys.running, tx.sys.rejectedOrReturned, tx.labels.daHuy]}
                    rows={r.units.map((u) => ({ key: u.departmentId ?? 'none', label: u.departmentName ?? (u.departmentId ? departments.name(u.departmentId) : tx.shared.unknown),
                      values: [u.approved, u.running, u.rejectedOrReturned, u.cancelled] }))} />
                </ChartCard>
              </Col>
            </Row>
          </ReportSection>
          <ReportSection title={tx.reportKit.detail}>
            <Row gutter={[16, 16]}>
              <Col xs={24} xl={14}>
                <ClientTable size="small" rowKey={(x) => `${x.resourceType}-${x.status}`} title={() => `${tx.sys.resourceType} × ${tx.common.status}`} dataSource={r.statuses} columns={[
                  { title: tx.sys.resourceType, dataIndex: 'resourceType', render: resourceTypeLabel },
                  { title: tx.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
                  { title: tx.sys.total, dataIndex: 'count', width: 80, align: 'right' },
                ]} />
              </Col>
              <Col xs={24} xl={10}>
                <ClientTable size="small" rowKey="resourceType" title={() => tx.shared.durations} dataSource={r.durations} columns={[
                  { title: tx.sys.resourceType, dataIndex: 'resourceType', render: resourceTypeLabel },
                  { title: tx.sys.completed, dataIndex: 'completed', width: 100, align: 'right' },
                  { title: tx.sys.averageHours, dataIndex: 'averageHours', width: 100, align: 'right', render: (h: number) => h.toFixed(1) },
                ]} />
              </Col>
              <Col xs={24}>
                <ClientTable size="small" rowKey={(x) => x.departmentId ?? 'none'} title={() => tx.shared.bySubmitterUnit} dataSource={r.units} columns={[
                  { title: tx.labels.donVi, render: (_, u) => (u.departmentId ? `${u.departmentCode ?? ''} – ${u.departmentName ?? departments.name(u.departmentId)}` : tx.shared.unknown) },
                  { title: tx.sys.total, dataIndex: 'total', width: 80, align: 'right' },
                  { title: tx.sys.running, dataIndex: 'running', width: 90, align: 'right' },
                  { title: tx.labels.daDuyet, dataIndex: 'approved', width: 90, align: 'right' },
                  { title: tx.sys.rejectedOrReturned, dataIndex: 'rejectedOrReturned', width: 120, align: 'right' },
                  { title: tx.labels.daHuy, dataIndex: 'cancelled', width: 80, align: 'right' },
                ]} />
              </Col>
            </Row>
          </ReportSection>
        </>
      )}
    </ReportShell>
  );
}
