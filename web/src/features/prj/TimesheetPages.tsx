import { ClockCircleOutlined, ExclamationCircleOutlined, PlusOutlined, ProjectOutlined, RiseOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Form, InputNumber, Select, Space } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, usePositionOptions, useProjectOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ReportFileButtons } from '@/shared/PageParts';
import { KpiGrid, PeriodFilter, ReportSection, ReportShell, toneIf } from '@/shared/reportKit';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { ChartCard, InlineBar } from '@/shared/charts';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx, locale } from '@/i18n';

type Timesheet = Schemas['TimesheetDto'];
type TsStatus = 'Draft' | 'Submitted' | 'Approved' | 'Cancelled';

/** FR-PRJ-004: ghi thời gian theo công việc, trình, duyệt/trả lại (không cộng vào chấm công/lương – BR-TIME-02). */
export function TimesheetsPage() {
  const { can } = useAuth();
  const projects = useProjectOptions();
  const [projectId, setProjectId] = useState<string>();
  const [status, setStatus] = useState<TsStatus>();
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs().endOf('month')]);
  const [creating, setCreating] = useState(false);
  const [returning, setReturning] = useState<Timesheet | null>(null);
  const q = useQuery({
    queryKey: ['timesheet', projectId, status, toDateOnly(range[0]), toDateOnly(range[1])],
    queryFn: () => unwrap(api.GET('/api/v1/Timesheet', {
      params: { query: { ...(projectId ? { Project_ID: projectId } : {}), ...(status ? { Status: status } : {}), From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '' } },
    })),
  });
  const tasks = useQuery({
    queryKey: ['project', 'tasks', projectId],
    queryFn: () => unwrap(api.GET('/api/v1/Project/{id}/Project_Task', { params: { path: { id: projectId! } } })),
    enabled: !!projectId,
  });
  const taskName = (id: string) => (tasks.data ?? []).find((t) => t.id === id)?.name ?? id.slice(0, 8);

  const act = useApiMutation(
    async ({ x, action }: { x: Timesheet; action: 'Submit' | 'Approve' | 'Cancel' }): Promise<unknown> => {
      const opts = { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) };
      if (action === 'Submit') return unwrap(api.POST('/api/v1/Timesheet/{id}/Submit', opts));
      if (action === 'Approve') return unwrap(api.POST('/api/v1/Timesheet/{id}/Approve', opts));
      return unwrap(api.POST('/api/v1/Timesheet/{id}/Cancel', opts));
    },
    { invalidate: [['timesheet']] },
  );

  return (
    <Card title={tx.prj.timesheets}>
      <Alert type="info" showIcon message={tx.prj.timesheetHint} style={{ marginBottom: 12 }} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <ClientTable<Timesheet>
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={can(P.timesheet.record) ? () => setCreating(true) : undefined}
        exportType="Timesheet" exportParams={{ Project_ID: projectId, Status: status, From: toDateOnly(range[0]), To: toDateOnly(range[1]) }}
        filters={(
          <>
            <Select allowClear showSearch filterOption={filterOption} placeholder={tx.prj.projects} style={{ width: 260 }} options={projects.options} value={projectId} onChange={setProjectId} />
            <Select allowClear placeholder={tx.common.status} style={{ width: 150 }} options={statusOptions(['Draft', 'Submitted', 'Approved', 'Cancelled'])} value={status} onChange={setStatus} />
            <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
          </>
        )}
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={50}
        columns={[
          { title: tx.prj.workDate, dataIndex: 'workDate', width: 110, render: formatDate },
          { title: tx.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
          { title: tx.prj.tasks, dataIndex: 'projectTaskId', render: taskName },
          { title: tx.prj.minutes, dataIndex: 'minutes', width: 90, align: 'right' },
          { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.common.actions, width: 250,
            render: (_, x) => (
              <Space wrap>
                {x.status === 'Draft' && can(P.timesheet.record) && (
                  <>
                    <ConfirmButton title={`${tx.common.submit}?`} onConfirm={() => act.mutate({ x, action: 'Submit' })}>{tx.common.submit}</ConfirmButton>
                    <ConfirmButton title={`${tx.shared.cancel}?`} danger onConfirm={() => act.mutate({ x, action: 'Cancel' })}>{tx.shared.cancel}</ConfirmButton>
                  </>
                )}
                {x.status === 'Submitted' && can(P.timesheet.approve) && (
                  <>
                    <ConfirmButton title={`${tx.prj.approve}?`} onConfirm={() => act.mutate({ x, action: 'Approve' })}>{tx.prj.approve}</ConfirmButton>
                    <Button size="small" onClick={() => setReturning(x)}>{tx.prj.returnBack}</Button>
                  </>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<{ projectTaskId: string; workDate: Dayjs; minutes: number }>
        open={creating}
        title={tx.prj.timesheets}
        initialValues={{ workDate: dayjs(), minutes: 60 }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Timesheet', { body: { projectTaskId: v.projectTaskId, workDate: toDateOnly(v.workDate) ?? '', minutes: v.minutes } }))}
        invalidate={[['timesheet']]}
        onClose={() => setCreating(false)}
        extra={!projectId ? <Alert type="warning" showIcon message={tx.labels.chonDuAnOBoLoc} style={{ marginBottom: 12 }} /> : undefined}
      >
        <Form.Item name="projectTaskId" label={tx.prj.tasks} rules={required}>
          <Select showSearch optionFilterProp="label" options={(tasks.data ?? []).filter((t) => !['Completed', 'Cancelled'].includes(t.status)).map((t) => ({ value: t.id, label: t.name }))} />
        </Form.Item>
        <Space>
          <Form.Item name="workDate" label={tx.prj.workDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          <Form.Item name="minutes" label={tx.prj.minutes} rules={required}><InputNumber min={1} max={1440} /></Form.Item>
        </Space>
      </FormModal>
      <ReasonModal
        open={returning !== null}
        title={tx.prj.returnBack}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Timesheet/{id}/Return', { params: { path: { id: returning!.id } }, body: { reason }, headers: ifMatch(returning!.rowVersion) }))}
        invalidate={[['timesheet']]}
        onClose={() => setReturning(null)}
      />
    </Card>
  );
}

/**
 * API-PRJ-06 + FR-PRJ-006 – báo cáo TIẾN ĐỘ dự án; đơn giá nhân công (quyền riêng). Vị trí theo quyền:
 * - có PRJ báo cáo: chỉ số (công việc trễ hạn tô đỏ, vấn đề mở tô vàng) → bảng dự án, dự án trễ nhiều nhất lên đầu → tải nguồn lực;
 * - có quyền đơn giá: mục "Đơn giá nhân công" ở cuối trang (chỉ người quản lý đơn giá thấy).
 */
export function ProjectReportPage() {
  const { can } = useAuth();
  const positions = usePositionOptions();
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs().endOf('month')]);
  const [adding, setAdding] = useState(false);
  const [ending, setEnding] = useState<Schemas['ProjectLaborRateDto'] | null>(null);
  const canReport = can(P.project.report);
  const canRates = can(P.laborRate.manage);
  const report = useQuery({
    queryKey: ['project', 'report', toDateOnly(range[0]), toDateOnly(range[1])],
    queryFn: () => unwrap(api.GET('/api/v1/Project/Report', { params: { query: { From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '' } } })),
    enabled: canReport,
  });
  const rates = useQuery({ queryKey: ['laborRate'], queryFn: () => unwrap(api.GET('/api/v1/Project_Labor_Rate', { params: { query: {} } })), enabled: canRates });
  const r = report.data;
  const projects = [...(r?.projects ?? [])].sort((a, b) => b.overdueTasks - a.overdueTasks || a.progressPercent - b.progressPercent);
  const overdue = projects.reduce((t, p) => t + p.overdueTasks, 0);
  const issues = projects.reduce((t, p) => t + p.openIssues, 0);
  const avg = projects.length > 0 ? Math.round(projects.reduce((t, p) => t + p.progressPercent, 0) / projects.length) : null;
  return (
    <ReportShell icon={<ProjectOutlined />} title={tx.prj.report} description={tx.reportKit.desc.project} error={report.error}
      filters={canReport ? <PeriodFilter value={range} onChange={setRange} /> : undefined}
      actions={canReport ? <ReportFileButtons path="/api/v1/Project/Report" params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} name="bao-cao-tien-do-du-an" /> : undefined}
      footer={r && `${tx.prj.progressBasis}: ${r.progressBasis} · ${formatDateTime(r.generatedAt)}`}>
      {canReport && (
        <>
          <KpiGrid items={[
            { label: tx.reportKit.projectCount, value: projects.length, icon: <ProjectOutlined /> },
            { label: tx.reportKit.avgProgress, value: avg === null ? '—' : `${avg}%`, icon: <RiseOutlined />, tone: 'accent' },
            { label: tx.reportKit.overdueTasks, value: overdue, icon: <ClockCircleOutlined />, tone: toneIf(overdue, 'danger') },
            { label: tx.reportKit.openIssues, value: issues, icon: <ExclamationCircleOutlined />, tone: toneIf(issues, 'warning') },
          ]} />
          <ReportSection title={tx.reportKit.analysis}>
            <ChartCard title={tx.prj.projects}>
            <ClientTable rowKey="projectId" size="small" loading={report.isFetching} dataSource={projects}
              columns={[
                { title: tx.common.code, dataIndex: 'code', width: 120 },
                { title: tx.common.name, dataIndex: 'name' },
                { title: tx.prj.progress, dataIndex: 'progressPercent', width: 180, render: (n: number) => <InlineBar value={n} max={100} text={`${Math.round(n)}%`} /> },
                { title: tx.prj.tasks, width: 160, render: (_, p) => <InlineBar value={p.completedTasks} max={p.tasks} text={`${p.completedTasks}/${p.tasks}`} /> },
                { title: tx.prj.overdue, dataIndex: 'overdueTasks', width: 90, align: 'right',
                  render: (n: number) => <span style={{ color: n > 0 ? 'var(--ems-danger)' : undefined, fontWeight: n > 0 ? 600 : undefined }}>{n}</span> },
                { title: tx.prj.milestones, render: (_, p) => `${p.acceptedMilestones}/${p.milestones}` },
                { title: tx.prj.openIssues, dataIndex: 'openIssues', width: 110, align: 'right' },
                { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
              ]} />
            </ChartCard>
            <ChartCard title={tx.prj.resourceLoad}>
            <ClientTable rowKey="employeeId" size="small" dataSource={r?.resourceLoad ?? []}
              columns={[
                { title: tx.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
                { title: tx.labels.phutDaDuyet, dataIndex: 'approvedMinutes', width: 220,
                  render: (n: number) => <InlineBar value={n} max={Math.max(...(r?.resourceLoad ?? []).map((x) => x.approvedMinutes), 1)} text={n.toLocaleString(locale())} /> },
                { title: tx.labels.phutDaTrinh, dataIndex: 'submittedMinutes', align: 'right' },
                { title: tx.prj.projects, dataIndex: 'projects', align: 'right' },
              ]} />
            </ChartCard>
          </ReportSection>
        </>
      )}
      {canRates && (
        <ReportSection title={tx.prj.laborRates} extra={<Button type="primary" icon={<PlusOutlined />} onClick={() => setAdding(true)}>{tx.common.create}</Button>}>
          <ClientTable rowKey="id" size="small" loading={rates.isFetching} dataSource={rates.data ?? []}
            columns={[
              { title: tx.position.title, dataIndex: 'positionId', render: (id: string) => positions.name(id) },
              { title: tx.prj.hourlyRate, align: 'right', render: (_, x) => formatAmount(x.hourlyRate, x.currencyCode) },
              { title: tx.common.effectiveFrom, dataIndex: 'effectiveFrom', render: formatDate },
              { title: tx.common.effectiveTo, dataIndex: 'effectiveTo', render: formatDate },
              { title: '', width: 100, render: (_, x) => !x.effectiveTo && <Button size="small" onClick={() => setEnding(x)}>{tx.common.end}</Button> },
            ]} />
        </ReportSection>
      )}
      <FormModal<{ positionId: string; hourlyRate: number; currencyCode: string; effectiveFrom: Dayjs }>
        open={adding}
        title={tx.prj.laborRates}
        initialValues={{ currencyCode: 'VND', effectiveFrom: dayjs() }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Project_Labor_Rate', { body: { ...v, effectiveFrom: toDateOnly(v.effectiveFrom) ?? '' } }))}
        invalidate={[['laborRate']]}
        onClose={() => setAdding(false)}
      >
        <Form.Item name="positionId" label={tx.position.title} rules={required}><Select showSearch filterOption={filterOption} options={positions.options} /></Form.Item>
        <Space>
          <Form.Item name="hourlyRate" label={tx.prj.hourlyRate} rules={required}><InputNumber min={0} style={{ width: 180 }} /></Form.Item>
          <Form.Item name="currencyCode" label={tx.fin.currency} rules={required}><Select options={[{ value: 'VND' }, { value: 'USD' }]} style={{ width: 90 }} /></Form.Item>
          <Form.Item name="effectiveFrom" label={tx.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        </Space>
      </FormModal>
      <FormModal<{ lastDay: Dayjs }>
        open={ending !== null}
        title={tx.common.end}
        initialValues={{ lastDay: dayjs() }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Project_Labor_Rate/{id}/End', { params: { path: { id: ending!.id } }, body: { lastDay: toDateOnly(v.lastDay) ?? '' }, headers: ifMatch(ending!.rowVersion) }))}
        invalidate={[['laborRate']]}
        onClose={() => setEnding(null)}
      >
        <Form.Item name="lastDay" label={tx.inv.lastDay} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </FormModal>
    </ReportShell>
  );
}
