import { PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Form, InputNumber, Select, Space, Statistic, Table, Tabs } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, usePositionOptions, useProjectOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ExportButton, ReportFileButtons } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { InlineBar } from '@/shared/charts';

type Timesheet = Schemas['TimesheetDto'];
type TsStatus = 'Draft' | 'Submitted' | 'Approved' | 'Cancelled';
const required = [{ required: true, message: vi.common.required }];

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
    <Card title={vi.prj.timesheets} extra={can(P.timesheet.record) && <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>{vi.common.create}</Button>}>
      <Alert type="info" showIcon message={vi.prj.timesheetHint} style={{ marginBottom: 12 }} />
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <Select allowClear showSearch filterOption={filterOption} placeholder={vi.prj.projects} style={{ width: 260 }} options={projects.options} value={projectId} onChange={setProjectId} />
          <Select allowClear placeholder={vi.common.status} style={{ width: 150 }} options={statusOptions(['Draft', 'Submitted', 'Approved', 'Cancelled'])} value={status} onChange={setStatus} />
          <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
        </div>
        <div className="ems-toolbar-actions">
          <ExportButton type="Timesheet" params={{ Project_ID: projectId, Status: status, From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table<Timesheet>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        columns={[
          { title: vi.prj.workDate, dataIndex: 'workDate', width: 110, render: formatDate },
          { title: vi.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
          { title: vi.prj.tasks, dataIndex: 'projectTaskId', render: taskName },
          { title: vi.prj.minutes, dataIndex: 'minutes', width: 90, align: 'right' },
          { title: vi.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions, width: 250,
            render: (_, x) => (
              <Space wrap>
                {x.status === 'Draft' && can(P.timesheet.record) && (
                  <>
                    <ConfirmButton title={`${vi.common.submit}?`} onConfirm={() => act.mutate({ x, action: 'Submit' })}>{vi.common.submit}</ConfirmButton>
                    <ConfirmButton title={`${vi.shared.cancel}?`} danger onConfirm={() => act.mutate({ x, action: 'Cancel' })}>{vi.shared.cancel}</ConfirmButton>
                  </>
                )}
                {x.status === 'Submitted' && can(P.timesheet.approve) && (
                  <>
                    <ConfirmButton title={`${vi.prj.approve}?`} onConfirm={() => act.mutate({ x, action: 'Approve' })}>{vi.prj.approve}</ConfirmButton>
                    <Button size="small" onClick={() => setReturning(x)}>{vi.prj.returnBack}</Button>
                  </>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<{ projectTaskId: string; workDate: Dayjs; minutes: number }>
        open={creating}
        title={vi.prj.timesheets}
        initialValues={{ workDate: dayjs(), minutes: 60 }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Timesheet', { body: { projectTaskId: v.projectTaskId, workDate: toDateOnly(v.workDate) ?? '', minutes: v.minutes } }))}
        invalidate={[['timesheet']]}
        onClose={() => setCreating(false)}
        extra={!projectId ? <Alert type="warning" showIcon message={vi.labels.chonDuAnOBoLoc} style={{ marginBottom: 12 }} /> : undefined}
      >
        <Form.Item name="projectTaskId" label={vi.prj.tasks} rules={required}>
          <Select showSearch optionFilterProp="label" options={(tasks.data ?? []).filter((t) => !['Completed', 'Cancelled'].includes(t.status)).map((t) => ({ value: t.id, label: t.name }))} />
        </Form.Item>
        <Space>
          <Form.Item name="workDate" label={vi.prj.workDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          <Form.Item name="minutes" label={vi.prj.minutes} rules={required}><InputNumber min={1} max={1440} /></Form.Item>
        </Space>
      </FormModal>
      <ReasonModal
        open={returning !== null}
        title={vi.prj.returnBack}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Timesheet/{id}/Return', { params: { path: { id: returning!.id } }, body: { reason }, headers: ifMatch(returning!.rowVersion) }))}
        invalidate={[['timesheet']]}
        onClose={() => setReturning(null)}
      />
    </Card>
  );
}

/** API-PRJ-06 + FR-PRJ-006: báo cáo tiến độ, tải nguồn lực; đơn giá nhân công (quyền riêng). */
export function ProjectReportPage() {
  const { can } = useAuth();
  const positions = usePositionOptions();
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('month'), dayjs().endOf('month')]);
  const [adding, setAdding] = useState(false);
  const [ending, setEnding] = useState<Schemas['ProjectLaborRateDto'] | null>(null);
  const report = useQuery({
    queryKey: ['project', 'report', toDateOnly(range[0]), toDateOnly(range[1])],
    queryFn: () => unwrap(api.GET('/api/v1/Project/Report', { params: { query: { From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '' } } })),
    enabled: can(P.project.report),
  });
  const rates = useQuery({ queryKey: ['laborRate'], queryFn: () => unwrap(api.GET('/api/v1/Project_Labor_Rate', { params: { query: {} } })), enabled: can(P.laborRate.manage) });
  const r = report.data;
  return (
    <Card title={vi.prj.report}>
      <Tabs items={[
        ...(can(P.project.report) ? [{
          key: 'progress', label: vi.prj.report, children: (
            <Space direction="vertical" style={{ width: '100%' }}>
              <Space wrap>
                <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
                <ReportFileButtons path="/api/v1/Project/Report" params={{ From: toDateOnly(range[0]), To: toDateOnly(range[1]) }} name="bao-cao-tien-do-du-an" />
              </Space>
              {report.error && <Alert type="error" showIcon message={errorMessage(report.error)} />}
              <Table rowKey="projectId" size="small" loading={report.isFetching} dataSource={r?.projects ?? []} pagination={false}
                columns={[
                  { title: vi.common.code, dataIndex: 'code', width: 120 },
                  { title: vi.common.name, dataIndex: 'name' },
                  { title: vi.prj.progress, dataIndex: 'progressPercent', width: 180, render: (n: number) => <InlineBar value={n} max={100} text={`${Math.round(n)}%`} /> },
                  { title: vi.prj.tasks, width: 160, render: (_, p) => <InlineBar value={p.completedTasks} max={p.tasks} text={`${p.completedTasks}/${p.tasks}`} /> },
                  { title: vi.prj.overdue, dataIndex: 'overdueTasks', width: 90 },
                  { title: vi.prj.milestones, render: (_, p) => `${p.acceptedMilestones}/${p.milestones}` },
                  { title: vi.prj.openIssues, dataIndex: 'openIssues', width: 110 },
                  { title: vi.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
                ]} />
              <Table rowKey="employeeId" size="small" title={() => vi.prj.resourceLoad} dataSource={r?.resourceLoad ?? []} pagination={false}
                columns={[
                  { title: vi.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> },
                  { title: vi.labels.phutDaDuyet, dataIndex: 'approvedMinutes', width: 220,
                    render: (n: number) => <InlineBar value={n} max={Math.max(...(r?.resourceLoad ?? []).map((x) => x.approvedMinutes), 1)} text={n.toLocaleString('vi-VN')} /> },
                  { title: vi.labels.phutDaTrinh, dataIndex: 'submittedMinutes', align: 'right' },
                  { title: vi.prj.projects, dataIndex: 'projects', align: 'right' },
                ]} />
              {r && <span style={{ color: '#888' }}>{vi.prj.progressBasis}: {r.progressBasis} · {formatDateTime(r.generatedAt)}</span>}
            </Space>
          ),
        }] : []),
        ...(can(P.laborRate.manage) ? [{
          key: 'rates', label: vi.prj.laborRates, children: (
            <>
              <Button type="primary" icon={<PlusOutlined />} style={{ marginBottom: 12 }} onClick={() => setAdding(true)}>{vi.common.create}</Button>
              <Table rowKey="id" size="small" loading={rates.isFetching} dataSource={rates.data ?? []} pagination={false}
                columns={[
                  { title: vi.position.title, dataIndex: 'positionId', render: (id: string) => positions.name(id) },
                  { title: vi.prj.hourlyRate, align: 'right', render: (_, x) => formatAmount(x.hourlyRate, x.currencyCode) },
                  { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', render: formatDate },
                  { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', render: formatDate },
                  { title: '', width: 100, render: (_, x) => !x.effectiveTo && <Button size="small" onClick={() => setEnding(x)}>{vi.common.end}</Button> },
                ]} />
            </>
          ),
        }] : []),
      ]} />
      <FormModal<{ positionId: string; hourlyRate: number; currencyCode: string; effectiveFrom: Dayjs }>
        open={adding}
        title={vi.prj.laborRates}
        initialValues={{ currencyCode: 'VND', effectiveFrom: dayjs() }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Project_Labor_Rate', { body: { ...v, effectiveFrom: toDateOnly(v.effectiveFrom) ?? '' } }))}
        invalidate={[['laborRate']]}
        onClose={() => setAdding(false)}
      >
        <Form.Item name="positionId" label={vi.position.title} rules={required}><Select showSearch filterOption={filterOption} options={positions.options} /></Form.Item>
        <Space>
          <Form.Item name="hourlyRate" label={vi.prj.hourlyRate} rules={required}><InputNumber min={0} style={{ width: 180 }} /></Form.Item>
          <Form.Item name="currencyCode" label={vi.fin.currency} rules={required}><Select options={[{ value: 'VND' }, { value: 'USD' }]} style={{ width: 90 }} /></Form.Item>
          <Form.Item name="effectiveFrom" label={vi.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        </Space>
      </FormModal>
      <FormModal<{ lastDay: Dayjs }>
        open={ending !== null}
        title={vi.common.end}
        initialValues={{ lastDay: dayjs() }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Project_Labor_Rate/{id}/End', { params: { path: { id: ending!.id } }, body: { lastDay: toDateOnly(v.lastDay) ?? '' }, headers: ifMatch(ending!.rowVersion) }))}
        invalidate={[['laborRate']]}
        onClose={() => setEnding(null)}
      >
        <Form.Item name="lastDay" label={vi.inv.lastDay} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </FormModal>
      {!can(P.project.report) && !can(P.laborRate.manage) && <Statistic value="—" />}
    </Card>
  );
}
