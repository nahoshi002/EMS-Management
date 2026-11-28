import { useQuery } from '@tanstack/react-query';
import { Alert, Button, DatePicker, Descriptions, Form, Input, List, Progress, Radio, Select, Space, Tag, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useDepartmentOptions } from '@/shared/lookups';
import { DepartmentSelect, EmployeeMultiSelect, EmployeeSelect } from '@/shared/pickers';
import { DetailFields, DirectionTag, fromDetail, toDetailRequest, UrgencyTag, type DetailValues } from './RegistryParts';
import { ClientTable, type ClientToolbarProps } from '@/shared/ClientTable';

const t = vi.document;
const required = [{ required: true, message: vi.common.required }];
type Assignment = Schemas['AssignmentViewDto'];

/** Thông tin văn bản đến/đi + sửa (trước khi phát hành; sau khi duyệt khóa loại và đơn vị) hoặc phân loại văn bản cũ. */
export function RegistryBlock({ documentId, status }: { documentId: string; status: string }) {
  const { can } = useAuth();
  const [editing, setEditing] = useState(false);
  const q = useQuery({
    queryKey: ['document', 'entry', documentId],
    queryFn: () => unwrap(api.GET('/api/v1/Document_Registry/{documentId}', { params: { path: { documentId } } })),
  });
  const e = q.data;
  if (!e) return null;
  const d = e.detail;
  const released = ['Published', 'Superseded', 'Archived'].includes(status);
  const canEdit = can(P.document.update) && !released;
  return (
    <>
      {!d && <Alert type="warning" showIcon message={t.unclassifiedHint} style={{ marginBottom: 8 }}
        action={canEdit && <Button size="small" onClick={() => setEditing(true)}>{t.classify}</Button>} />}
      {d && (
        <Descriptions size="small" bordered column={2} style={{ marginBottom: 8 }}
          extra={canEdit && <Button size="small" onClick={() => setEditing(true)}>{t.editDetail}</Button>}>
          <Descriptions.Item label={t.number}>{d.number ?? '—'}</Descriptions.Item>
          <Descriptions.Item label={t.documentDate}>{formatDate(d.documentDate)}</Descriptions.Item>
          <Descriptions.Item label={t.type}>{e.typeName}</Descriptions.Item>
          <Descriptions.Item label={t.department}>{e.departmentName}</Descriptions.Item>
          <Descriptions.Item label={t.direction}><DirectionTag value={d.direction} />{d.receivedDate && ` ${t.receivedDate}: ${formatDate(d.receivedDate)}`}</Descriptions.Item>
          <Descriptions.Item label={t.urgency}><UrgencyTag value={d.urgency} />{d.urgency === 'Normal' && t.urgencies.Normal}</Descriptions.Item>
          <Descriptions.Item label={t.counterparty}>{d.counterparty}</Descriptions.Item>
          <Descriptions.Item label={t.retentionUntil}>
            {d.retentionUntil ? <>{formatDate(d.retentionUntil)} {e.retentionDue && <Tag color="orange">{t.retentionDue}</Tag>}</> : t.forever}
          </Descriptions.Item>
          <Descriptions.Item label={t.summary} span={2}>{d.summary}</Descriptions.Item>
        </Descriptions>
      )}
      <FormModal<DetailValues> open={editing} width={820} title={d ? t.editDetail : t.classify} initialValues={fromDetail(d)}
        extra={status !== 'Draft' && d ? <Alert type="info" showIcon message={t.detailLocked} style={{ marginBottom: 12 }} /> : undefined}
        onSubmit={(v) => unwrap(api.PUT('/api/v1/Document/{id}/Detail', { params: { path: { id: documentId } }, body: toDetailRequest(v) }))}
        invalidate={[['document']]} onClose={() => setEditing(false)}>
        <DetailFields locked={status !== 'Draft' && !!d} />
      </FormModal>
    </>
  );
}

/** FR-DOC-003: giao xử lý cho nhân viên hoặc đơn vị, theo dõi hạn và kết quả. */
export function AssignmentsTab({ documentId }: { documentId: string }) {
  const { can } = useAuth();
  const [assigning, setAssigning] = useState(false);
  const [closing, setClosing] = useState<{ a: Assignment; action: 'complete' | 'cancel' } | null>(null);
  const q = useQuery({
    queryKey: ['document', 'assignments', documentId],
    queryFn: () => unwrap(api.GET('/api/v1/Document/{id}/Assignments', { params: { path: { id: documentId } } })),
  });
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {can(P.document.assignmentManage) && <Button size="small" type="primary" onClick={() => setAssigning(true)}>{t.assign}</Button>}
      <AssignmentTable rows={q.data ?? []} loading={q.isFetching} onAction={(a, action) => setClosing({ a, action })} canCancel={can(P.document.assignmentManage)} />
      <AssignForm open={assigning} documentId={documentId} onClose={() => setAssigning(false)} />
      <CloseAssignmentModal target={closing} onClose={() => setClosing(null)} />
    </Space>
  );
}

export function AssignmentTable({ rows, loading, onAction, canCancel, showDocument = false, onOpen, listProps }: {
  rows: Assignment[];
  /** Thanh công cụ khi bảng là danh sách chính của trang (toolbar="full"…). */
  listProps?: ClientToolbarProps;
  loading?: boolean;
  onAction: (a: Assignment, action: 'complete' | 'cancel') => void;
  canCancel: boolean;
  showDocument?: boolean;
  onOpen?: (documentId: string) => void;
}) {
  return (
    <ClientTable<Assignment> pageSize={10} {...listProps} rowKey={(a) => a.assignment.id} size="small" loading={loading} dataSource={rows}
      columns={[
        ...(showDocument ? [{
          title: t.title, render: (_: unknown, a: Assignment) => <Button type="link" size="small" onClick={() => onOpen?.(a.assignment.documentId)}>{`${a.documentCode} – ${a.documentName}`}</Button>,
        }] : []),
        { title: t.assignTo, render: (_, a) => a.targetName },
        { title: t.instruction, render: (_, a) => a.assignment.instruction, ellipsis: true },
        { title: t.dueDate, width: 110, render: (_, a) => <>{formatDate(a.assignment.dueDate)} {a.overdue && <Tag color="red">{t.overdue}</Tag>}</> },
        {
          title: vi.common.status, width: 200,
          render: (_, a) => (
            <Space direction="vertical" size={0}>
              <Tag color={a.assignment.status === 'Done' ? 'green' : a.assignment.status === 'Cancelled' ? 'default' : 'blue'}>
                {t.assignmentStatuses[a.assignment.status] ?? a.assignment.status}
              </Tag>
              {a.assignment.result && <Typography.Text type="secondary" style={{ fontSize: 12 }}>{a.assignment.result}</Typography.Text>}
              {a.completedByName && <Typography.Text type="secondary" style={{ fontSize: 12 }}>{`${t.completedBy}: ${a.completedByName} · ${formatDateTime(a.assignment.completedAt)}`}</Typography.Text>}
            </Space>
          ),
        },
        {
          title: '', width: 170,
          render: (_, a) => a.assignment.status === 'Open' && (
            <Space>
              <Button size="small" onClick={() => onAction(a, 'complete')}>{t.complete}</Button>
              {canCancel && <Button size="small" danger onClick={() => onAction(a, 'cancel')}>{t.cancelAssignment}</Button>}
            </Space>
          ),
        },
      ]} />
  );
}

function AssignForm({ open, documentId, onClose }: { open: boolean; documentId: string; onClose: () => void }) {
  const [mode, setMode] = useState<'employee' | 'department'>('employee');
  return (
    <FormModal<{ employeeId?: string; departmentId?: string; instruction: string; dueDate?: Dayjs | null }> open={open} title={t.assign}
      onSubmit={(v) => unwrap(api.POST('/api/v1/Document/{id}/Assignments', {
        params: { path: { id: documentId } },
        body: { employeeId: mode === 'employee' ? v.employeeId ?? null : null, departmentId: mode === 'department' ? v.departmentId ?? null : null,
          instruction: v.instruction, dueDate: toDateOnly(v.dueDate) },
      }))}
      invalidate={[['document']]} onClose={onClose}>
      <Form.Item label={t.assignTo}>
        <Radio.Group value={mode} onChange={(e) => setMode(e.target.value)} optionType="button"
          options={[{ value: 'employee', label: t.assignToEmployee }, { value: 'department', label: t.assignToDepartment }]} />
      </Form.Item>
      {mode === 'employee'
        ? <Form.Item name="employeeId" label={t.assignToEmployee} rules={required}><EmployeeSelect /></Form.Item>
        : <Form.Item name="departmentId" label={t.assignToDepartment} rules={required}><DepartmentSelect /></Form.Item>}
      <Form.Item name="instruction" label={t.instruction} rules={required}><Input.TextArea rows={3} maxLength={2000} showCount /></Form.Item>
      <Form.Item name="dueDate" label={t.dueDate}><DatePicker format="DD/MM/YYYY" /></Form.Item>
    </FormModal>
  );
}

export function CloseAssignmentModal({ target, onClose }: { target: { a: Assignment; action: 'complete' | 'cancel' } | null; onClose: () => void }) {
  const complete = target?.action === 'complete';
  return (
    <FormModal<{ text: string }> open={target !== null} title={complete ? t.complete : t.cancelAssignment} danger={!complete}
      onSubmit={(v) => complete
        ? unwrap(api.POST('/api/v1/Document_Assignment/{id}/Complete', { params: { path: { id: target!.a.assignment.id } }, body: { result: v.text } }))
        : unwrap(api.POST('/api/v1/Document_Assignment/{id}/Cancel', { params: { path: { id: target!.a.assignment.id } }, body: { reason: v.text } }))}
      invalidate={[['document']]} onClose={onClose}>
      <Form.Item name="text" label={complete ? t.result : t.reason} rules={required}><Input.TextArea rows={3} maxLength={2000} showCount /></Form.Item>
    </FormModal>
  );
}

/** FR-DOC-008: yêu cầu nhân viên/đơn vị xác nhận đã đọc phiên bản mới nhất; tiến độ theo đúng phiên bản. */
export function ReadRequirementsTab({ documentId, status }: { documentId: string; status: string }) {
  const { can } = useAuth();
  const [requiring, setRequiring] = useState(false);
  const departments = useDepartmentOptions();
  const q = useQuery({
    queryKey: ['document', 'reads', documentId],
    queryFn: () => unwrap(api.GET('/api/v1/Document/{id}/Read_Requirements', { params: { path: { id: documentId } } })),
  });
  const published = status === 'Published';
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {can(P.document.readRequirementManage) && (published
        ? <Button size="small" type="primary" onClick={() => setRequiring(true)}>{t.requireRead}</Button>
        : <Alert type="info" showIcon message={t.publishedOnly} />)}
      <List<Schemas['ReadRequirementViewDto']>
        dataSource={q.data ?? []}
        loading={q.isFetching}
        locale={{ emptyText: t.nothing }}
        renderItem={(r) => (
          <List.Item>
            <Space direction="vertical" style={{ width: '100%' }} size={2}>
              <Space wrap>
                <Typography.Text strong>{r.targetName}</Typography.Text>
                <Typography.Text type="secondary">{`${vi.document.versionNumber} ${r.versionNumber}`}</Typography.Text>
                {r.requirement.dueDate && <Typography.Text type="secondary">{`${t.dueDate}: ${formatDate(r.requirement.dueDate)}`}</Typography.Text>}
              </Space>
              <Progress percent={r.required === 0 ? 0 : Math.round((r.read / r.required) * 100)} format={() => `${r.read}/${r.required}`} size="small" />
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>
                {r.people.map((p) => `${p.name}: ${p.readAt ? formatDateTime(p.readAt) : t.notRead}`).join(' · ')}
              </Typography.Text>
            </Space>
          </List.Item>
        )}
      />
      <FormModal<{ employeeIds?: string[]; departmentIds?: string[]; dueDate?: Dayjs | null }> open={requiring} title={t.requireRead}
        extra={<Alert type="info" showIcon message={t.requireReadHint} style={{ marginBottom: 12 }} />}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Document/{id}/Read_Requirements', {
          params: { path: { id: documentId } }, body: { employeeIds: v.employeeIds ?? [], departmentIds: v.departmentIds ?? [], dueDate: toDateOnly(v.dueDate) },
        }))}
        invalidate={[['document']]} onClose={() => setRequiring(false)}>
        <Form.Item name="employeeIds" label={t.employees}>
          <EmployeeMultiSelect />
        </Form.Item>
        <Form.Item name="departmentIds" label={t.departments}>
          <Select mode="multiple" showSearch filterOption={filterOption} options={departments.options} />
        </Form.Item>
        <Form.Item name="dueDate" label={t.dueDate}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </FormModal>
    </Space>
  );
}
