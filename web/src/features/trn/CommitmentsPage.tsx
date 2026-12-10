import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Descriptions, Form, Input, InputNumber, Select, Space, Typography } from 'antd';
import type { FormInstance } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useCourseOptions, useEmployeeOptions } from '@/shared/lookups';
import { useOpenParam } from '@/shared/PageParts';
import { DocumentSelect, EmployeeSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useUrlFilters } from '@/shared/urlFilters';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { useSubmitLabel } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type View = Schemas['TrainingCommitmentViewDto'];
type Repayment = Schemas['TrainingRepaymentDto'];
type Status = 'Draft' | 'Active' | 'Fulfilled' | 'Breached' | 'Waived';
const t = tx.trn.commitment;
const commitmentValues = (x: Schemas['TrainingCommitmentViewDto']) => ({
  trainingEnrollmentId: x.commitment.trainingEnrollmentId, serviceMonths: x.commitment.serviceMonths, amount: x.commitment.amount,
  currencyCode: x.commitment.currencyCode, startDate: dayjs(x.commitment.startDate), signedDocumentId: x.commitment.signedDocumentId,
});

interface CommitmentForm {
  trainingCourseId?: string;
  trainingEnrollmentId: string;
  serviceMonths: number;
  amount: number;
  currencyCode: string;
  startDate: Dayjs;
  signedDocumentId?: string | null;
}

/**
 * FR-TRN-006 (chốt 2026-11-13): cam kết theo ghi danh đã duyệt; số tiền do nhân sự nhập (gợi ý chỉ hiển thị, bấm mới áp);
 * nghỉ việc trước hạn → Worker lập khoản hoàn trả nháp theo tỷ lệ thời gian còn lại; điều chỉnh/miễn, trình SYS, ghi nhận đã thu.
 */
export function CommitmentsPage() {
  const { can } = useAuth();
  const canManage = can(P.commitment.manage);
  const url = useUrlFilters();
  const [status, setStatus] = useState<Status | undefined>(() => url.get('Status') as Status | undefined);
  const [employeeId, setEmployeeId] = useState<string>();
  const [highlight, setHighlight] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  useEffect(() => { if (openId) { setHighlight(openId); setStatus(undefined); clearOpen(); } }, [openId]);
  const [editing, setEditing] = useState<View | 'new' | null>(null);
  const [waiving, setWaiving] = useState<View | null>(null);
  const [adjusting, setAdjusting] = useState<Repayment | null>(null);
  const [cancelling, setCancelling] = useState<Repayment | null>(null);
  const [collecting, setCollecting] = useState<Repayment | null>(null);

  const q = useQuery({
    queryKey: ['commitment', 'list', status, employeeId],
    queryFn: () => unwrap(api.GET('/api/v1/Training_Commitment', {
      params: { query: { ...(status ? { Status: status } : {}), ...(employeeId ? { Employee_ID: employeeId } : {}) } },
    })),
  });
  const rows = (q.data ?? []).filter((r) => !highlight || r.commitment.id === highlight || r.repayment?.id === highlight);

  const activate = useApiMutation(
    (v: View) => unwrap(api.POST('/api/v1/Training_Commitment/{id}/Activate', { params: { path: { id: v.commitment.id } }, headers: ifMatch(v.commitment.rowVersion) })),
    { invalidate: [['commitment']] },
  );
  const submit = useApiMutation(
    (r: Repayment) => unwrap(api.POST('/api/v1/Training_Repayment/{id}/Submit', { params: { path: { id: r.id } } })),
    { invalidate: [['commitment']], success: tx.common.submitted },
  );

  return (
    <Card title={t.title}>
      <Alert type="info" showIcon style={{ marginBottom: 12 }} message={t.hint} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <ClientTable<View>
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={canManage ? () => setEditing('new') : undefined} createLabel={t.create}
        exportType="Training_Commitment" exportParams={{ Status: status, Employee_ID: employeeId }}
        filters={(
          <>
            <Select allowClear placeholder={tx.common.status} style={{ width: 190 }} value={status} onChange={(v) => { setStatus(v); setHighlight(null); }}
              options={statusOptions(['Draft', 'Active', 'Fulfilled', 'Breached', 'Waived'])} />
            <div style={{ width: 280 }}><EmployeeSelect value={employeeId} onChange={(v) => { setEmployeeId(v ?? undefined); setHighlight(null); }} /></div>
            {highlight && <Button onClick={() => setHighlight(null)}>{t.showAll}</Button>}
          </>
        )}
        rowKey={(r) => r.commitment.id}
        loading={q.isFetching}
        dataSource={rows}
        pageSize={20}
        expandable={{ rowExpandable: (r) => !!r.repayment, expandedRowRender: (r) => r.repayment && (
          <RepaymentPanel repayment={r.repayment} canManage={canManage} onAdjust={setAdjusting} onSubmit={(x) => submit.mutate(x)}
            onCancel={setCancelling} onCollect={setCollecting} submitting={submit.isPending} />
        ) }}
        columns={[
          { title: tx.cer.employee, render: (_, r) => `${r.employeeCode} – ${r.employeeName}` },
          { title: tx.trn.course, render: (_, r) => `${r.courseCode} · ${r.courseName}` },
          { title: t.months, dataIndex: ['commitment', 'serviceMonths'], width: 90 },
          { title: t.amount, width: 160, render: (_, r) => formatAmount(r.commitment.amount, r.commitment.currencyCode) },
          { title: t.period, width: 200, render: (_, r) => `${formatDate(r.commitment.startDate)} → ${formatDate(r.commitment.endDate)}` },
          { title: tx.common.status, width: 150, render: (_, r) => <StatusTag status={r.commitment.status} /> },
          {
            title: tx.common.actions,
            width: 220,
            render: (_, r) => canManage && (
              <Space wrap>
                {r.commitment.status === 'Draft' && <Button size="small" onClick={() => setEditing(r)}>{tx.common.edit}</Button>}
                {r.commitment.status === 'Draft' && (
                  <Button size="small" type="primary" loading={activate.isPending} onClick={() => activate.mutate(r)}>{t.activate}</Button>
                )}
                {(['Draft', 'Active'].includes(r.commitment.status) || (r.commitment.status === 'Breached' && r.repayment?.status === 'Draft')) && (
                  <Button size="small" danger onClick={() => setWaiving(r)}>{t.waive}</Button>
                )}
              </Space>
            ),
          },
        ]}
      />
      <CommitmentModal editing={editing} onClose={() => setEditing(null)} />
      <ReasonModal
        open={waiving !== null}
        title={t.waive}
        danger
        extra={waiving?.commitment.status === 'Breached' ? t.waiveBreached : undefined}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Training_Commitment/{id}/Waive', {
          params: { path: { id: waiving!.commitment.id } }, body: { reason }, headers: ifMatch(waiving!.commitment.rowVersion),
        }))}
        invalidate={[['commitment']]}
        onClose={() => setWaiving(null)}
      />
      <FormModal<{ amount: number; note?: string }>
        open={adjusting !== null}
        title={t.adjust}
        initialValues={{ amount: adjusting?.amount, note: adjusting?.note ?? undefined }}
        onSubmit={(v) => unwrap(api.PATCH('/api/v1/Training_Repayment/{id}', {
          params: { path: { id: adjusting!.id } }, body: { amount: v.amount, note: v.note || null }, headers: ifMatch(adjusting!.rowVersion),
        }))}
        invalidate={[['commitment']]}
        onClose={() => setAdjusting(null)}
      >
        <Typography.Paragraph type="secondary">
          {t.calculated}: {adjusting && formatAmount(adjusting.calculatedAmount, adjusting.currencyCode)}
        </Typography.Paragraph>
        <Form.Item name="amount" label={t.amount} rules={required}><InputNumber min={0} style={{ width: '100%' }} /></Form.Item>
        <Form.Item name="note" label={t.adjustReason} extra={t.adjustReasonHint}><Input.TextArea rows={2} maxLength={1000} /></Form.Item>
      </FormModal>
      <ReasonModal
        open={cancelling !== null}
        title={t.cancelRepayment}
        danger
        extra={t.cancelRepaymentHint}
        onSubmit={(reason) => unwrap(api.POST('/api/v1/Training_Repayment/{id}/Cancel', {
          params: { path: { id: cancelling!.id } }, body: { reason }, headers: ifMatch(cancelling!.rowVersion),
        }))}
        invalidate={[['commitment']]}
        onClose={() => setCancelling(null)}
      />
      <FormModal<{ collectedOn: Dayjs; evidenceDocumentId: string }>
        open={collecting !== null}
        title={t.collect}
        initialValues={{ collectedOn: dayjs() }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Training_Repayment/{id}/Collect', {
          params: { path: { id: collecting!.id } }, body: { collectedOn: toDateOnly(v.collectedOn)!, evidenceDocumentId: v.evidenceDocumentId },
          headers: ifMatch(collecting!.rowVersion),
        }))}
        invalidate={[['commitment']]}
        onClose={() => setCollecting(null)}
      >
        <Form.Item name="collectedOn" label={t.collectedOn} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        <Form.Item name="evidenceDocumentId" label={t.evidence} rules={required}><DocumentSelect context="TRN.CommitmentCollection" /></Form.Item>
      </FormModal>
    </Card>
  );
}

function RepaymentPanel({ repayment: r, canManage, onAdjust, onSubmit, onCancel, onCollect, submitting }: {
  repayment: Repayment; canManage: boolean; submitting: boolean;
  onAdjust: (r: Repayment) => void; onSubmit: (r: Repayment) => void; onCancel: (r: Repayment) => void; onCollect: (r: Repayment) => void;
}) {
  const submitLabel = useSubmitLabel('Training_Repayment'); // ADR-0010: tắt duyệt → "Xác nhận"
  return (
    <Descriptions size="small" bordered column={3} title={t.repayment} extra={canManage && (
      <Space wrap>
        {r.status === 'Draft' && <Button size="small" onClick={() => onAdjust(r)}>{t.adjust}</Button>}
        {r.status === 'Draft' && <Button size="small" type="primary" loading={submitting} onClick={() => onSubmit(r)}>{submitLabel.label}</Button>}
        {r.status === 'Draft' && <Button size="small" danger onClick={() => onCancel(r)}>{t.cancelRepayment}</Button>}
        {r.status === 'Approved' && <Button size="small" type="primary" onClick={() => onCollect(r)}>{t.collect}</Button>}
      </Space>
    )}>
      <Descriptions.Item label={t.basisDate}>{formatDate(r.basisDate)}</Descriptions.Item>
      <Descriptions.Item label={t.calculated}>{formatAmount(r.calculatedAmount, r.currencyCode)}</Descriptions.Item>
      <Descriptions.Item label={t.finalAmount}>{formatAmount(r.amount, r.currencyCode)}</Descriptions.Item>
      <Descriptions.Item label={tx.common.status}><StatusTag status={r.status} /><WorkflowProgressButton resourceType="Training_Repayment" resourceId={r.id} /></Descriptions.Item>
      <Descriptions.Item label={t.collectedOn}>{formatDate(r.collectedOn)}</Descriptions.Item>
      <Descriptions.Item label={tx.shared.note}>{r.note}</Descriptions.Item>
    </Descriptions>
  );
}

/** Lập/sửa cam kết nháp. Lập mới: chọn khóa học rồi học viên đã được duyệt cử đi học. */
function CommitmentModal({ editing, onClose }: { editing: View | 'new' | null; onClose: () => void }) {
  const isNew = editing === 'new';
  const current = editing && editing !== 'new' ? editing : null;
  return (
    <FormModal<CommitmentForm>
      open={editing !== null}
      title={isNew ? t.create : t.edit}
      width={640}
      initialValues={current ? commitmentValues(current) : { currencyCode: 'VND', serviceMonths: 12 }}
      versioned={current ? {
        rowVersion: current.commitment.rowVersion,
        reload: async () => {
          const x = await unwrap(api.GET('/api/v1/Training_Commitment/{id}', { params: { path: { id: current.commitment.id } } }));
          return { values: commitmentValues(x), rowVersion: x.commitment.rowVersion };
        },
        compare: [
          { name: 'serviceMonths', label: t.months },
          { name: 'amount', label: t.amount, format: (v) => (v === null || v === undefined ? '—' : formatAmount(v as number)) },
          { name: 'currencyCode', label: tx.trn.currency },
          { name: 'startDate', label: t.startDate },
          { name: 'signedDocumentId', label: t.signedDocument, format: (v) => (v ? String(v).slice(0, 8) : '—') },
        ],
      } : undefined}
      onSubmit={(v, rv) => {
        const body = { serviceMonths: v.serviceMonths, amount: v.amount, currencyCode: v.currencyCode, startDate: toDateOnly(v.startDate)!,
          signedDocumentId: v.signedDocumentId ?? null };
        return current
          ? unwrap(api.PATCH('/api/v1/Training_Commitment/{id}', { params: { path: { id: current.commitment.id } }, body, headers: ifMatch(rv ?? current.commitment.rowVersion) }))
          : unwrap(api.POST('/api/v1/Training_Commitment', { body: { ...body, trainingEnrollmentId: v.trainingEnrollmentId } }));
      }}
      invalidate={[['commitment']]}
      onClose={onClose}
    >
      {(form) => (
        <>
          {isNew ? <EnrollmentFields form={form} /> : current && (
            <Typography.Paragraph strong>{current.employeeCode} – {current.employeeName} · {current.courseCode}</Typography.Paragraph>
          )}
          <Space size="middle" style={{ display: 'flex' }} align="start">
            <Form.Item name="serviceMonths" label={t.months} rules={required}><InputNumber min={1} max={240} /></Form.Item>
            <Form.Item name="amount" label={t.amount} rules={required}><InputNumber min={0} style={{ width: 200 }} /></Form.Item>
            <Form.Item name="currencyCode" label={tx.trn.currency} rules={required}><Input maxLength={3} style={{ width: 80 }} /></Form.Item>
            <Form.Item name="startDate" label={t.startDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          </Space>
          <Form.Item name="signedDocumentId" label={t.signedDocument} extra={t.signedDocumentHint}>
            <DocumentSelect context="TRN.CommitmentSigned"
              subject={current ? { employeeId: current.employeeId, employeeCode: current.employeeCode, employeeName: current.employeeName } : undefined} />
          </Form.Item>
        </>
      )}
    </FormModal>
  );
}

function EnrollmentFields({ form }: { form: FormInstance<CommitmentForm> }) {
  const courses = useCourseOptions();
  const employees = useEmployeeOptions();
  const courseId = Form.useWatch('trainingCourseId', form);
  const enrollmentId = Form.useWatch('trainingEnrollmentId', form);
  const course = useQuery({
    queryKey: ['course', 'detail', courseId],
    queryFn: () => unwrap(api.GET('/api/v1/Training_Course/{id}', { params: { path: { id: courseId! } } })),
    enabled: !!courseId,
  });
  const suggestion = useQuery({
    queryKey: ['commitment', 'suggestion', enrollmentId],
    queryFn: () => unwrap(api.GET('/api/v1/Training_Commitment/Suggestion', { params: { query: { Training_Enrollment_ID: enrollmentId! } } })),
    enabled: !!enrollmentId,
  });
  const s = suggestion.data;
  const approved = (course.data?.enrollments ?? []).filter((e) => e.state === 'Approved');
  return (
    <>
      <Form.Item name="trainingCourseId" label={tx.trn.course} rules={required}>
        <Select showSearch filterOption={filterOption} options={courses.options} onChange={() => form.setFieldValue('trainingEnrollmentId', undefined)} />
      </Form.Item>
      <Form.Item name="trainingEnrollmentId" label={t.learner} rules={required} extra={t.learnerHint}>
        <Select showSearch filterOption={filterOption} loading={course.isFetching} disabled={!courseId}
          options={approved.map((e) => ({ value: e.enrollment.id, label: employees.name(e.enrollment.employeeId) || e.enrollment.employeeId }))} />
      </Form.Item>
      {s && (
        <Alert type="info" showIcon style={{ marginBottom: 16 }}
          message={s.suggestedAmount != null
            ? `${t.suggestion}: ${formatAmount(s.suggestedAmount, s.currencyCode)} (${formatAmount(s.actualCost, s.currencyCode)} ÷ ${s.attendees} ${t.attendees}), ${t.startDate.toLowerCase()} ${formatDate(s.suggestedStartDate)}`
            : `${t.noSuggestion} ${t.startDate.toLowerCase()} ${formatDate(s.suggestedStartDate)}`}
          action={(
            <Button size="small" onClick={() => form.setFieldsValue({
              ...(s.suggestedAmount != null ? { amount: s.suggestedAmount } : {}),
              ...(s.currencyCode ? { currencyCode: s.currencyCode } : {}),
              startDate: dayjs(s.suggestedStartDate),
            })}>{t.useSuggestion}</Button>
          )} />
      )}
    </>
  );
}
