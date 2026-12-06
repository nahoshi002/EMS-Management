import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Col, DatePicker, Form, Input, Row, Select, Space, Statistic } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDateTime, toDateOnly } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useCourseOptions, useCredentialTypeOptions, useEmployeeOptions, usePositionOptions } from '@/shared/lookups';
import { EmployeeSelect } from '@/shared/pickers';
import { ReportFileButtons } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useUrlFilters } from '@/shared/urlFilters';
import { BarList, ChartCard, countItems, RateMeter } from '@/shared/charts';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Need = Schemas['TrainingNeedDto'];
type NeedStatus = 'Open' | 'Planned' | 'Closed' | 'Rejected';

/** FR-TRN-001, UI-TRN-01: đề nghị đào tạo – gắn khóa học đáp ứng, đóng hoặc từ chối có lý do. */
export function NeedsPage() {
  const { can } = useAuth();
  const canManage = can(P.need.manage);
  const employees = useEmployeeOptions();
  const positions = usePositionOptions();
  const types = useCredentialTypeOptions();
  const courses = useCourseOptions();
  const url = useUrlFilters();
  const [status, setStatus] = useState<NeedStatus | undefined>(() => url.get('Status') as NeedStatus | undefined);
  const [creating, setCreating] = useState(false);
  const [planning, setPlanning] = useState<Need | null>(null);
  const [closing, setClosing] = useState<{ need: Need; rejected: boolean } | null>(null);

  const q = useQuery({
    queryKey: ['need', 'list', status],
    queryFn: () => unwrap(api.GET('/api/v1/Training_Need', { params: { query: status ? { Status: status } : {} } })),
  });

  const target = (n: Need) =>
    [n.employeeId && employees.name(n.employeeId), n.positionId && positions.name(n.positionId), n.credentialTypeId && types.name(n.credentialTypeId)]
      .filter(Boolean)
      .join(' · ');

  return (
    <Card title={tx.trn.needs}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <ClientTable<Need>
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={can(P.need.create) ? () => setCreating(true) : undefined} createLabel={tx.trn.newNeed}
        exportType="Training_Need" exportParams={{ Status: status }}
        filters={<Select allowClear placeholder={tx.common.status} style={{ width: 170 }} value={status} onChange={setStatus}
          options={statusOptions(['Open', 'Planned', 'Closed', 'Rejected'])} />}
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={20}
        columns={[
          { title: tx.trn.objective, dataIndex: 'objective' },
          { title: tx.trn.target, render: (_, n) => target(n) },
          { title: tx.shared.reason, dataIndex: 'reason', ellipsis: true },
          { title: tx.trn.course, dataIndex: 'trainingCourseId', render: (id: string | null) => (id ? courses.name(id) || shortId(id) : '') },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          { title: tx.common.createdAt, dataIndex: 'createdAt', width: 150, render: formatDateTime },
          {
            title: tx.common.actions,
            width: 240,
            render: (_, n) =>
              canManage && ['Open', 'Planned'].includes(n.status) && (
                <Space wrap>
                  <Button size="small" onClick={() => setPlanning(n)}>{tx.trn.plan}</Button>
                  <Button size="small" onClick={() => setClosing({ need: n, rejected: false })}>{tx.trn.close}</Button>
                  <Button size="small" danger onClick={() => setClosing({ need: n, rejected: true })}>{tx.trn.reject}</Button>
                </Space>
              ),
          },
        ]}
      />
      <FormModal<Schemas['CreateTrainingNeedRequest']>
        open={creating}
        title={tx.trn.newNeed}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Training_Need', {
            body: { employeeId: v.employeeId ?? null, positionId: v.positionId ?? null, credentialTypeId: v.credentialTypeId ?? null, objective: v.objective, reason: v.reason },
          }))
        }
        invalidate={[['need']]}
        onClose={() => setCreating(false)}
      >
        <Form.Item name="objective" label={tx.trn.objective} rules={required}><Input.TextArea rows={2} /></Form.Item>
        <Form.Item name="employeeId" label={tx.cer.employee}><EmployeeSelect /></Form.Item>
        <Form.Item name="positionId" label={tx.cer.position}><Select allowClear showSearch filterOption={filterOption} options={positions.options} /></Form.Item>
        <Form.Item name="credentialTypeId" label={tx.cer.credentialType}><Select allowClear showSearch filterOption={filterOption} options={types.options} /></Form.Item>
        <Form.Item name="reason" label={tx.shared.reason} rules={required}><Input.TextArea rows={2} /></Form.Item>
      </FormModal>
      <FormModal<{ trainingCourseId: string }>
        open={planning !== null}
        title={tx.trn.plan}
        initialValues={{ trainingCourseId: planning?.trainingCourseId ?? undefined }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Training_Need/{id}/Plan', { params: { path: { id: planning!.id } }, body: v, headers: ifMatch(planning!.rowVersion) }))
        }
        invalidate={[['need'], ['course']]}
        onClose={() => setPlanning(null)}
      >
        <Form.Item name="trainingCourseId" label={tx.trn.course} rules={required}>
          <Select showSearch filterOption={filterOption} options={courses.options} />
        </Form.Item>
      </FormModal>
      <ReasonModal
        open={closing !== null}
        title={closing?.rejected ? tx.trn.reject : tx.trn.close}
        danger={!!closing?.rejected}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Training_Need/{id}/Close', {
            params: { path: { id: closing!.need.id }, query: { Rejected: closing!.rejected } }, body: { reason }, headers: ifMatch(closing!.need.rowVersion),
          }))
        }
        invalidate={[['need']]}
        onClose={() => setClosing(null)}
      />
    </Card>
  );
}

/** API-TRN-06: khóa học, tham gia/hoàn thành/đạt/chứng chỉ, dự toán và thực chi theo tiền tệ. */
export function TrainingReportPage() {
  const [range, setRange] = useState<[Dayjs, Dayjs]>([dayjs().startOf('year'), dayjs().endOf('year')]);
  const q = useQuery({
    queryKey: ['course', 'report', toDateOnly(range[0]), toDateOnly(range[1])],
    queryFn: () => unwrap(api.GET('/api/v1/Training_Course/Report', { params: { query: { From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '' } } })),
  });
  const r = q.data;
  return (
    <Card title={tx.trn.report}>
      <Space style={{ marginBottom: 16 }}>
        {tx.shared.period}
        <DatePicker.RangePicker format="DD/MM/YYYY" value={range} allowClear={false} onChange={(v) => v && v[0] && v[1] && setRange([v[0], v[1]])} />
        <ReportFileButtons path="/api/v1/Training_Course/Report" params={{ From: toDateOnly(range[0]) ?? '', To: toDateOnly(range[1]) ?? '' }} name="bao-cao-dao-tao" />
      </Space>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && (
        <Space direction="vertical" size="large" style={{ width: '100%' }}>
          <Row gutter={16}>
            {([
              [tx.trn.enrolled, r.enrolled],
              [tx.trn.attended, r.attended],
              [tx.trn.completed, r.completed],
              [tx.trn.passed, r.passed],
              [tx.trn.credentialsRecorded, r.credentialsRecorded],
              [tx.trn.openNeeds, r.openNeeds],
            ] as const).map(([title, value]) => (
              <Col key={title} xs={12} md={4}><Statistic title={title} value={value} /></Col>
            ))}
          </Row>
          <Row gutter={16}>
            <Col xs={24} md={12}>
              {/* Phễu đào tạo: thứ tự cố định (không sắp xếp) để thấy hao hụt từng bước. */}
              <ChartCard title={tx.charts.trainingFunnel}>
                <BarList sort={false} items={[
                  { key: 'enrolled', label: tx.trn.enrolled, value: r.enrolled },
                  { key: 'attended', label: tx.trn.attended, value: r.attended },
                  { key: 'completed', label: tx.trn.completed, value: r.completed },
                  { key: 'passed', label: tx.trn.passed, value: r.passed },
                ]} />
              </ChartCard>
            </Col>
            <Col xs={24} md={12}>
              <ChartCard title={tx.nav2.courses}><BarList items={countItems(r.coursesByStatus)} /></ChartCard>
            </Col>
            <Col xs={24}>
              {r.costs.map((c) => (
                <RateMeter key={c.currencyCode} label={tx.charts.budgetUsed(c.currencyCode)} part={c.actual} total={c.budget} format={(n) => formatAmount(n)} />
              ))}
              <ClientTable rowKey="currencyCode" size="small" title={() => tx.trn.costs} dataSource={r.costs}
                columns={[
                  { title: tx.trn.currency, dataIndex: 'currencyCode', width: 90 },
                  { title: tx.trn.budget, dataIndex: 'budget', render: (n: number) => formatAmount(n) },
                  { title: tx.trn.actualCost, dataIndex: 'actual', render: (n: number) => formatAmount(n) },
                ]} />
            </Col>
          </Row>
          <span style={{ color: 'var(--ems-text-secondary)' }}>{tx.cer.basis}: {r.basis} · {formatDateTime(r.generatedAt)}</span>
        </Space>
      )}
    </Card>
  );
}
