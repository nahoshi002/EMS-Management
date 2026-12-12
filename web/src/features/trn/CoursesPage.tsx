import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, Col, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Row, Select, Space, Tabs, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDateTime, toDateOnly, toIsoOffset } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useCredentialTypeOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, useOpenParamEffect } from '@/shared/PageParts';
import { DocumentSelect, EmployeeSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { WorkflowProgressButton, WorkflowProgressLine } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Course = Schemas['TrainingCourseDto'];
type CourseView = Schemas['TrainingCourseViewDto'];
type Enrollment = Schemas['TrainingEnrollmentViewDto'];
type CourseStatus = 'Draft' | 'Pending_Approval' | 'Approved' | 'In_Progress' | 'Completed' | 'Cancelled';


interface CourseValues {
  code: string;
  name: string;
  range: [Dayjs, Dayjs] | null;
  budgetAmount: number | null;
  currencyCode: string | null;
  instructor: string | null;
  location: string | null;
  credentialTypeId: string | null;
}

/** API-TRN-01..05: kế hoạch khóa học (lịch, dự toán, giảng viên, chứng chỉ cấp), trình duyệt, bắt đầu, kết thúc. */
export function CoursesPage() {
  const { can } = useAuth();
  const url = useUrlFilters();
  const [status, setStatus] = useState<CourseStatus | undefined>(() => url.get('Status') as CourseStatus | undefined);
  const [startingWithin, setStartingWithin] = useState(() => (url.get('Starting_Within_Days') ? Number(url.get('Starting_Within_Days')) : undefined));
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  useOpenParamEffect((id) => setViewing(id));

  const q = useQuery({
    queryKey: ['course', 'list', status, startingWithin],
    queryFn: () => unwrap(api.GET('/api/v1/Training_Course', {
      params: { query: { ...(status ? { Status: status } : {}), ...(startingWithin ? { Starting_Within_Days: startingWithin } : {}) } },
    })),
  });

  return (
    <Card title={tx.nav2.courses}>
      <ClientTable<Course>
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={can(P.course.manage) ? () => setCreating(true) : undefined}
        exportType="Training_Course" exportParams={{ Status: status, Starting_Within_Days: startingWithin }}
        filters={(
          <>
            <ViewFilterTag view={startingWithin ? 'Upcoming' : undefined} onClear={() => { setStartingWithin(undefined); url.clear('Starting_Within_Days'); }} />
            <Select allowClear placeholder={tx.common.status} style={{ width: 180 }} value={status} onChange={setStatus}
              options={statusOptions(['Draft', 'Pending_Approval', 'Approved', 'In_Progress', 'Completed', 'Cancelled'])} />
          </>
        )}
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={20}
        columns={[
          { title: tx.common.code, dataIndex: 'code', width: 130 },
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.trn.startAt, dataIndex: 'startAt', width: 150, render: formatDateTime },
          { title: tx.trn.endAt, dataIndex: 'endAt', width: 150, render: formatDateTime },
          { title: tx.trn.budget, dataIndex: 'budgetAmount', width: 130, render: (n: number | null) => formatAmount(n) },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, c) => <Button size="small" onClick={() => setViewing(c.id)}>{tx.common.detail}</Button> },
        ]}
      />
      <CourseFormModal open={creating} onClose={() => setCreating(false)} />
      <CourseDrawer courseId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

const courseValues = (x: CourseView): Partial<CourseValues> => ({
  code: x.course.code, name: x.course.name, range: [dayjs(x.course.startAt), dayjs(x.course.endAt)], budgetAmount: x.course.budgetAmount,
  currencyCode: x.detail.currencyCode, instructor: x.detail.instructor, location: x.detail.location, credentialTypeId: x.detail.credentialTypeId,
});

function CourseFormModal({ open, view, onClose }: { open: boolean; view?: CourseView; onClose: () => void }) {
  const types = useCredentialTypeOptions();
  const c = view?.course;
  const d = view?.detail;
  return (
    <FormModal<CourseValues>
      open={open}
      width={720}
      title={c ? `${tx.common.edit} ${c.code}` : `${tx.common.create} ${tx.trn.course.toLowerCase()}`}
      initialValues={
        view && d ? courseValues(view) : { currencyCode: 'VND' }
      }
      versioned={c ? {
        rowVersion: c.rowVersion,
        reload: async () => {
          const x = await unwrap(api.GET('/api/v1/Training_Course/{id}', { params: { path: { id: c.id } } }));
          return { values: courseValues(x), rowVersion: x.course.rowVersion };
        },
        compare: [
          { name: 'name', label: tx.common.name },
          { name: 'range', label: `${tx.trn.startAt} – ${tx.trn.endAt}`, format: (v) => (Array.isArray(v) ? v.map((d: Dayjs) => d.format('DD/MM/YYYY HH:mm')).join(' – ') : '—') },
          { name: 'budgetAmount', label: tx.trn.budget, format: (v) => (v === null || v === undefined ? '—' : formatAmount(v as number)) },
          { name: 'instructor', label: tx.trn.instructor },
          { name: 'location', label: tx.trn.location },
        ],
      } : undefined}
      extra={c && c.status !== 'Draft' ? <Alert type="info" showIcon message={tx.labels.tangDuToanQuaNguongSe} style={{ marginBottom: 12 }} /> : undefined}
      onSubmit={(v, rv) => {
        const body = {
          name: v.name,
          startAt: toIsoOffset(v.range?.[0]) ?? '',
          endAt: toIsoOffset(v.range?.[1]) ?? '',
          budgetAmount: v.budgetAmount ?? null,
          currencyCode: v.currencyCode || null,
          instructor: v.instructor || null,
          location: v.location || null,
          credentialTypeId: v.credentialTypeId ?? null,
        };
        return c
          ? unwrap(api.PATCH('/api/v1/Training_Course/{id}', { params: { path: { id: c.id } }, body, headers: ifMatch(rv ?? c.rowVersion) }))
          : unwrap(api.POST('/api/v1/Training_Course', { body: { code: v.code, ...body } }));
      }}
      invalidate={[['course']]}
      onClose={onClose}
    >
      <Row gutter={12}>
        <Col span={8}><Form.Item name="code" label={tx.common.code} rules={required}><Input disabled={!!c} /></Form.Item></Col>
        <Col span={16}><Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item></Col>
      </Row>
      <Form.Item name="range" label={`${tx.trn.startAt} – ${tx.trn.endAt}`} rules={required}>
        <DatePicker.RangePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" style={{ width: '100%' }} />
      </Form.Item>
      <Row gutter={12}>
        <Col span={12}><Form.Item name="budgetAmount" label={tx.trn.budget}><InputNumber min={0} style={{ width: '100%' }} /></Form.Item></Col>
        <Col span={12}><Form.Item name="currencyCode" label={tx.trn.currency} rules={[{ len: 3, message: 'ISO 4217 (VND, USD…)' }]}><Input maxLength={3} /></Form.Item></Col>
      </Row>
      <Row gutter={12}>
        <Col span={12}><Form.Item name="instructor" label={tx.trn.instructor}><Input /></Form.Item></Col>
        <Col span={12}><Form.Item name="location" label={tx.trn.location}><Input /></Form.Item></Col>
      </Row>
      <Form.Item name="credentialTypeId" label={tx.trn.credentialType}>
        <Select allowClear showSearch filterOption={filterOption} options={types.options} />
      </Form.Item>
    </FormModal>
  );
}

function CourseDrawer({ courseId, onClose }: { courseId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const canManage = can(P.course.manage);
  const types = useCredentialTypeOptions();
  const [editing, setEditing] = useState(false);
  const [completing, setCompleting] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const key = ['course', 'detail', courseId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Training_Course/{id}', { params: { path: { id: courseId! } } })),
    enabled: courseId !== null,
  });
  const view = q.data;
  const c = view?.course;

  const act = useApiMutation(
    async ({ x, action }: { x: Course; action: 'Submit' | 'Start' }): Promise<unknown> =>
      action === 'Submit'
        ? unwrap(api.POST('/api/v1/Training_Course/{id}/Submit', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) }))
        : unwrap(api.POST('/api/v1/Training_Course/{id}/Start', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['course'], ['workflowTask'], ['workflowProgress']] },
  );

  return (
    <Drawer open={courseId !== null} onClose={onClose} width={1040} destroyOnHidden title={c ? `${c.code} · ${c.name}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {c && view && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={tx.common.status}><StatusTag status={c.status} /></Descriptions.Item>
            <Descriptions.Item label={tx.trn.startAt}>{formatDateTime(c.startAt)}</Descriptions.Item>
            <Descriptions.Item label={tx.trn.endAt}>{formatDateTime(c.endAt)}</Descriptions.Item>
            <Descriptions.Item label={tx.trn.budget}>{formatAmount(c.budgetAmount, view.detail.currencyCode)}</Descriptions.Item>
            <Descriptions.Item label={tx.trn.actualCost}>{formatAmount(view.detail.actualCost, view.detail.currencyCode)}</Descriptions.Item>
            <Descriptions.Item label={tx.trn.credentialType}>{types.name(view.detail.credentialTypeId)}</Descriptions.Item>
            <Descriptions.Item label={tx.trn.instructor}>{view.detail.instructor}</Descriptions.Item>
            <Descriptions.Item label={tx.trn.location} span={2}>{view.detail.location}</Descriptions.Item>
          </Descriptions>
          <WorkflowProgressLine resourceType="Training_Course" resourceId={c.id} />
          {canManage && (
            <Space wrap>
              {['Draft', 'Approved'].includes(c.status) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
              {c.status === 'Draft' && can(P.course.submit) && (
                <SubmitButton resourceType="Training_Course" onConfirm={() => act.mutate({ x: c, action: 'Submit' })} />
              )}
              {c.status === 'Approved' && <ConfirmButton title={`${tx.shared.start}?`} onConfirm={() => act.mutate({ x: c, action: 'Start' })}>{tx.shared.start}</ConfirmButton>}
              {c.status === 'In_Progress' && <Button size="small" type="primary" onClick={() => setCompleting(true)}>{tx.shared.complete}</Button>}
              {!['Completed', 'Cancelled'].includes(c.status) && <Button size="small" danger onClick={() => setCancelling(true)}>{tx.shared.cancel}</Button>}
            </Space>
          )}
          <Tabs
            items={[
              { key: 'enrollments', label: `${tx.trn.enrollments} (${view.enrollments.length})`, children: <EnrollmentsTab view={view} /> },
              {
                key: 'needs',
                label: `${tx.trn.needs} (${view.needs.length})`,
                children: (
                  <ClientTable rowKey="id" size="small" dataSource={view.needs}
                    columns={[
                      { title: tx.trn.objective, dataIndex: 'objective' },
                      { title: tx.shared.reason, dataIndex: 'reason' },
                      { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
                    ]} />
                ),
              },
            ]}
          />
          <CourseFormModal open={editing} view={view} onClose={() => setEditing(false)} />
          <FormModal<{ actualCost: number | null }>
            open={completing}
            title={`${tx.shared.complete} ${c.code}`}
            onSubmit={(v) =>
              unwrap(api.POST('/api/v1/Training_Course/{id}/Complete', { params: { path: { id: c.id } }, body: { actualCost: v.actualCost ?? null }, headers: ifMatch(c.rowVersion) }))
            }
            invalidate={[['course']]}
            onClose={() => setCompleting(false)}
          >
            <Form.Item name="actualCost" label={`${tx.trn.actualCost} (${view.detail.currencyCode ?? ''})`}><InputNumber min={0} style={{ width: 240 }} /></Form.Item>
          </FormModal>
          <ReasonModal
            open={cancelling}
            title={`${tx.shared.cancel} ${c.code}`}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Training_Course/{id}/Cancel', { params: { path: { id: c.id } }, body: { reason }, headers: ifMatch(c.rowVersion) }))}
            invalidate={[['course']]}
            onClose={() => setCancelling(false)}
          />
        </Space>
      )}
    </Drawer>
  );
}

interface ResultValues {
  attendance: string | null;
  completion: string | null;
  assessment: string | null;
  assessmentNote: string | null;
}

interface CredentialValues {
  number: string;
  issuer: string;
  validFrom: Dayjs;
  validTo: Dayjs | null;
  noExpiry: boolean;
  documentId: string | null;
}

/** API-TRN-07, FR-TRN-004/005: ghi danh, kết quả, ghi nhận chứng chỉ (hồ sơ CER chờ xác minh – AC06), rút tên. */
function EnrollmentsTab({ view }: { view: CourseView }) {
  const { can } = useAuth();
  const canManage = can(P.enrollment.manage);
  const [enrolling, setEnrolling] = useState(false);
  const [resultOf, setResultOf] = useState<Enrollment | null>(null);
  const [credentialOf, setCredentialOf] = useState<Enrollment | null>(null);
  const [withdrawing, setWithdrawing] = useState<Enrollment | null>(null);
  const key = ['course', 'detail', view.course.id];
  const course = view.course;

  const submit = useApiMutation(
    (e: Enrollment) => unwrap(api.POST('/api/v1/Training_Enrollment/{id}/Submit', { params: { path: { id: e.enrollment.id } }, headers: ifMatch(e.enrollment.rowVersion) })),
    { invalidate: [key, ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );

  const options = (map: Record<string, string>) => Object.entries(map).map(([value, label]) => ({ value, label }));

  return (
    <>
      {canManage && !['Completed', 'Cancelled'].includes(course.status) && (
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setEnrolling(true)}>{tx.trn.enroll}</Button>
      )}
      <ClientTable<Enrollment>
        rowKey={(e) => e.enrollment.id}
        size="small"
        dataSource={view.enrollments}
        columns={[
          { title: tx.cer.employee, render: (_, e) => <EmployeeName id={e.enrollment.employeeId} /> },
          {
            title: tx.trn.state,
            width: 160,
            render: (_, e) => (
              <Space direction="vertical" size={0}>
                <StatusTag status={e.state} />
                <WorkflowProgressButton resourceType="Training_Enrollment" resourceId={e.enrollment.id} />
                {e.withdrawReason && <span style={{ fontSize: 12, color: 'var(--ems-text-secondary)' }}>{e.withdrawReason}</span>}
              </Space>
            ),
          },
          { title: tx.trn.attendance, width: 100, render: (_, e) => tx.trn.attendances[e.enrollment.attendanceResult ?? ''] ?? e.enrollment.attendanceResult },
          { title: tx.trn.completion, width: 120, render: (_, e) => tx.trn.completions[e.enrollment.completionResult ?? ''] ?? e.enrollment.completionResult },
          {
            title: tx.trn.assessment,
            render: (_, e) => {
              const [head, ...rest] = (e.enrollment.assessmentResult ?? '').split(':');
              return head ? [tx.trn.assessments[head] ?? head, ...rest].join(':') : '';
            },
          },
          {
            title: tx.shared.warnings,
            render: (_, e) => <Space size={4} wrap>{e.warnings.map((w) => <Tag key={w} color="orange">{w}</Tag>)}</Space>,
          },
          {
            title: tx.common.actions,
            width: 300,
            render: (_, e) =>
              canManage && e.state !== 'Withdrawn' && (
                <Space wrap>
                  {e.state === 'Pending' && ['Approved', 'In_Progress'].includes(course.status) && (
                    <SubmitButton resourceType="Training_Enrollment" onConfirm={() => submit.mutate(e)} />
                  )}
                  {['In_Progress', 'Completed'].includes(course.status) && (
                    <Button size="small" onClick={() => setResultOf(e)}>{tx.trn.recordResult}</Button>
                  )}
                  {e.enrollment.assessmentResult?.startsWith('Passed') && !e.enrollment.employeeCredentialId && view.detail.credentialTypeId && (
                    <Button size="small" type="primary" onClick={() => setCredentialOf(e)}>{tx.trn.recordCredential}</Button>
                  )}
                  {!['Completed', 'Cancelled'].includes(course.status) && (
                    <Button size="small" danger onClick={() => setWithdrawing(e)}>{tx.trn.withdraw}</Button>
                  )}
                </Space>
              ),
          },
        ]}
      />
      <FormModal<{ employeeId: string }>
        open={enrolling}
        title={tx.trn.enroll}
        onSubmit={async (v) => {
          const result = await unwrap(api.POST('/api/v1/Training_Enrollment', { body: { trainingCourseId: course.id, employeeId: v.employeeId } }));
          return result.warnings.length > 0 ? `${tx.common.saved} ${tx.shared.warnings}: ${result.warnings.join('; ')}` : tx.common.saved;
        }}
        invalidate={[key]}
        onClose={() => setEnrolling(false)}
      >
        <Form.Item name="employeeId" label={tx.cer.employee} rules={required}><EmployeeSelect /></Form.Item>
      </FormModal>
      <FormModal<ResultValues>
        open={resultOf !== null}
        title={tx.trn.recordResult}
        initialValues={
          resultOf
            ? {
                attendance: resultOf.enrollment.attendanceResult,
                completion: resultOf.enrollment.completionResult,
                assessment: resultOf.enrollment.assessmentResult?.split(':')[0] ?? null,
                assessmentNote: resultOf.enrollment.assessmentResult?.split(':').slice(1).join(':').trim() || null,
              }
            : undefined
        }
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Training_Enrollment/{id}/Result', {
            params: { path: { id: resultOf!.enrollment.id } },
            body: { attendance: v.attendance ?? null, completion: v.completion ?? null, assessment: v.assessment ?? null, assessmentNote: v.assessmentNote || null },
            headers: ifMatch(resultOf!.enrollment.rowVersion),
          }))
        }
        invalidate={[key]}
        onClose={() => setResultOf(null)}
      >
        <Form.Item name="attendance" label={tx.trn.attendance}><Select allowClear options={options(tx.trn.attendances)} /></Form.Item>
        <Form.Item name="completion" label={tx.trn.completion}><Select allowClear options={options(tx.trn.completions)} /></Form.Item>
        <Form.Item name="assessment" label={tx.trn.assessment}><Select allowClear options={options(tx.trn.assessments)} /></Form.Item>
        <Form.Item name="assessmentNote" label={tx.trn.assessmentNote}><Input /></Form.Item>
      </FormModal>
      <FormModal<CredentialValues>
        open={credentialOf !== null}
        title={tx.trn.recordCredential}
        initialValues={{ validFrom: dayjs(course.endAt), noExpiry: false }}
        extra={<Alert type="info" showIcon message={tx.trn.credentialHint} style={{ marginBottom: 12 }} />}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Training_Enrollment/{id}/Credential', {
            params: { path: { id: credentialOf!.enrollment.id } },
            body: {
              number: v.number, issuer: v.issuer, validFrom: toDateOnly(v.validFrom) ?? '',
              validTo: v.noExpiry ? null : toDateOnly(v.validTo), noExpiry: v.noExpiry, documentId: v.documentId ?? null,
            },
            headers: ifMatch(credentialOf!.enrollment.rowVersion),
          }))
        }
        invalidate={[key, ['credential']]}
        onClose={() => setCredentialOf(null)}
      >
        <Form.Item name="number" label={tx.shared.number} rules={required}><Input /></Form.Item>
        <Form.Item name="issuer" label={tx.shared.issuer} rules={required}><Input /></Form.Item>
        <Space>
          <Form.Item name="validFrom" label={tx.shared.validFrom} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          <Form.Item name="validTo" label={tx.shared.validTo}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          <Form.Item name="noExpiry" valuePropName="checked" label=" "><Checkbox>{tx.shared.noExpiry}</Checkbox></Form.Item>
        </Space>
        <Form.Item name="documentId" label={tx.shared.document}>
          <DocumentSelect context="TRN.CourseResult" subject={credentialOf ? { employeeId: credentialOf.enrollment.employeeId } : undefined} />
        </Form.Item>
      </FormModal>
      <ReasonModal
        open={withdrawing !== null}
        title={tx.trn.withdraw}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Training_Enrollment/{id}/Withdraw', {
            params: { path: { id: withdrawing!.enrollment.id } }, body: { reason }, headers: ifMatch(withdrawing!.enrollment.rowVersion),
          }))
        }
        invalidate={[key]}
        onClose={() => setWithdrawing(null)}
      />
    </>
  );
}
