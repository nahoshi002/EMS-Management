import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Col, DatePicker, Descriptions, Form, Input, Row, Select, Space, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState, type ReactNode } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, formatDateTime, fromDateOnly, toDateOnly } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useDocumentTitles, useUserOptions } from '@/shared/lookups';
import { DocumentSelect, EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Contract = Schemas['EmployeeContractDto'];
type DecisionView = Schemas['EmployeeDecisionViewDto'];
type Task = Schemas['OffboardingTaskDto'];


const contractValues = (c: Schemas['EmployeeContractDto']) => ({
  parentContractId: c.parentContractId, number: c.number, type: c.type, effectiveFrom: fromDateOnly(c.effectiveFrom), effectiveTo: fromDateOnly(c.effectiveTo), documentId: c.documentId,
});

interface ContractValues {
  parentContractId: string | null;
  number: string;
  type: string;
  effectiveFrom: Dayjs | null;
  effectiveTo: Dayjs | null;
  documentId: string | null;
}

/** FR-HR-003, API-HR-07, SQ01: hợp đồng, phụ lục/gia hạn – nháp, trình duyệt (cần văn bản ký), chấm dứt có lý do. */
export function ContractsPanel({ employeeId }: { employeeId: string }) {
  const docTitle = useDocumentTitles(); // tên văn bản thay cho GUID ở màn so sánh (2026-12-10)
  const { can } = useAuth();
  const canManage = can(P.contract.manage);
  const [editing, setEditing] = useState<Contract | null | undefined>(undefined);
  const [terminating, setTerminating] = useState<Contract | null>(null);
  const key = ['employee', 'contracts', employeeId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Employee/{id}/Contracts', { params: { path: { id: employeeId } } })),
  });
  const contracts = q.data ?? [];
  const numberOf = (id: string | null) => contracts.find((c) => c.id === id)?.number ?? shortId(id);

  const submit = useApiMutation(
    (c: Contract) => unwrap(api.POST('/api/v1/Employee_Contract/{id}/Submit', { params: { path: { id: c.id } } })),
    { invalidate: [key, ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );

  const toBody = (v: ContractValues) => ({
    number: v.number,
    type: v.type,
    effectiveFrom: toDateOnly(v.effectiveFrom) ?? '',
    effectiveTo: toDateOnly(v.effectiveTo),
    documentId: v.documentId ?? null,
  });

  return (
    <>
      {canManage && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setEditing(null)}>{tx.hr.newContract}</Button>}
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <ClientTable<Contract>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={contracts}
        columns={[
          { title: tx.shared.number, dataIndex: 'number', width: 140 },
          { title: tx.hr.contractType, dataIndex: 'type' },
          { title: tx.hr.parentContract, dataIndex: 'parentContractId', render: (id: string | null) => (id ? numberOf(id) : '') },
          { title: tx.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 110, render: formatDate },
          { title: tx.common.effectiveTo, dataIndex: 'effectiveTo', width: 110, render: formatDate },
          { title: tx.common.status, dataIndex: 'status', width: 160, render: (s: string, x) => <><StatusTag status={s} />{s === 'Draft' && <WorkflowProgressButton resourceType="Employee_Contract" resourceId={x.id} />}</> },
          {
            title: tx.common.actions,
            width: 230,
            render: (_, c) => (
              <Space wrap>
                {c.status === 'Draft' && canManage && <Button size="small" onClick={() => setEditing(c)}>{tx.common.edit}</Button>}
                {c.status === 'Draft' && can(P.contract.submit) && (
                  <SubmitButton resourceType="Employee_Contract" onConfirm={() => submit.mutate(c)} />
                )}
                {c.status === 'Active' && canManage && <Button size="small" danger onClick={() => setTerminating(c)}>{tx.hr.terminate}</Button>}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<ContractValues>
        open={editing !== undefined}
        width={680}
        title={editing ? `${tx.common.edit} ${editing.number}` : tx.hr.newContract}
        initialValues={
          editing
            ? contractValues(editing)
            : {}
        }
        versioned={editing ? {
          rowVersion: editing.rowVersion,
          reload: async () => {
            const x = await unwrap(api.GET('/api/v1/Employee_Contract/{id}', { params: { path: { id: editing.id } } }));
            return { values: contractValues(x), rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'number', label: tx.shared.number },
            { name: 'type', label: tx.hr.contractType },
            { name: 'effectiveFrom', label: tx.common.effectiveFrom },
            { name: 'effectiveTo', label: tx.common.effectiveTo },
            { name: 'documentId', label: tx.shared.document, format: docTitle },
          ],
        } : undefined}
        onSubmit={(v, rv) =>
          editing
            ? unwrap(api.PATCH('/api/v1/Employee_Contract/{id}', { params: { path: { id: editing.id } }, body: toBody(v), headers: ifMatch(rv ?? editing.rowVersion) }))
            : unwrap(api.POST('/api/v1/Employee_Contract', { body: { employeeId, parentContractId: v.parentContractId ?? null, ...toBody(v) } }))
        }
        invalidate={[key]}
        onClose={() => setEditing(undefined)}
      >
        <Form.Item name="parentContractId" label={tx.hr.parentContract}>
          <Select allowClear disabled={!!editing} options={contracts.filter((c) => !c.parentContractId).map((c) => ({ value: c.id, label: `${c.number} · ${c.type}` }))} />
        </Form.Item>
        <Row gutter={12}>
          <Col span={12}><Form.Item name="number" label={tx.shared.number} rules={required}><Input /></Form.Item></Col>
          <Col span={12}><Form.Item name="type" label={tx.hr.contractType} rules={required} extra={tx.shared.configuredHint}><Input /></Form.Item></Col>
        </Row>
        <Row gutter={12}>
          <Col span={12}><Form.Item name="effectiveFrom" label={tx.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item></Col>
          <Col span={12}><Form.Item name="effectiveTo" label={tx.common.effectiveTo}><DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item></Col>
        </Row>
        <Form.Item name="documentId" label={tx.shared.document} extra={tx.labels.trinhDuyetCanVanBanHop}><DocumentSelect context="HR.Contract" subject={{ employeeId }} /></Form.Item>
      </FormModal>
      <ReasonModal
        open={terminating !== null}
        title={`${tx.hr.terminate} ${terminating?.number ?? ''}`}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Employee_Contract/{id}/Terminate', { params: { path: { id: terminating!.id } }, body: { reason }, headers: ifMatch(terminating!.rowVersion) }))
        }
        invalidate={[key]}
        onClose={() => setTerminating(null)}
      />
    </>
  );
}

const decisionValues = (d: Schemas['EmployeeDecisionViewDto']) => ({
  type: d.decision.type, number: d.decision.number, effectiveDate: fromDateOnly(d.decision.effectiveDate), documentId: d.decision.documentId,
});

interface DecisionValues {
  type: string;
  number: string;
  effectiveDate: Dayjs | null;
  documentId: string | null;
}

/** FR-HR-002/006, SQ02: quyết định (khen thưởng/kỷ luật là hồ sơ hạn chế); nghỉ việc được duyệt sinh checklist bàn giao. */
export function DecisionsPanel({ employeeId }: { employeeId: string }) {
  const docTitle = useDocumentTitles(); // tên văn bản thay cho GUID ở màn so sánh (2026-12-10)
  const { can } = useAuth();
  const canManage = can(P.decision.manage);
  const [editing, setEditing] = useState<DecisionView | null | undefined>(undefined);
  const [cancelling, setCancelling] = useState<DecisionView | null>(null);
  const key = ['employee', 'decisions', employeeId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Employee/{id}/Decisions', { params: { path: { id: employeeId } } })),
  });

  const submit = useApiMutation(
    (d: DecisionView) => unwrap(api.POST('/api/v1/Employee_Decision/{id}/Submit', { params: { path: { id: d.decision.id } } })),
    { invalidate: [key, ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );

  const toBody = (v: DecisionValues) => ({ type: v.type, number: v.number, effectiveDate: toDateOnly(v.effectiveDate) ?? '', documentId: v.documentId ?? null });

  return (
    <>
      {canManage && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setEditing(null)}>{tx.hr.newDecision}</Button>}
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <ClientTable<DecisionView>
        rowKey={(d) => d.decision.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        expandable={{
          rowExpandable: (d) => d.tasks.length > 0,
          expandedRowRender: (d) => <TasksTable tasks={d.tasks} />,
        }}
        columns={[
          { title: tx.shared.number, render: (_, d) => d.decision.number, width: 140 },
          {
            title: tx.hr.decisionType,
            render: (_, d) => (
              <Space size={4}>
                {d.decision.type}
                {d.restricted && <Tag color="red">{tx.hr.restricted}</Tag>}
                {d.termination && <Tag color="volcano">{tx.hr.termination}</Tag>}
              </Space>
            ),
          },
          { title: tx.hr.effectiveDate, width: 120, render: (_, d) => formatDate(d.decision.effectiveDate) },
          { title: tx.common.status, width: 160, render: (_, d) => <><StatusTag status={d.decision.status} />{d.decision.status === 'Draft' && <WorkflowProgressButton resourceType="Employee_Decision" resourceId={d.decision.id} />}</> },
          {
            title: tx.common.actions,
            width: 230,
            render: (_, d) => (
              <Space wrap>
                {d.decision.status === 'Draft' && canManage && <Button size="small" onClick={() => setEditing(d)}>{tx.common.edit}</Button>}
                {d.decision.status === 'Draft' && can(P.decision.submit) && (
                  <SubmitButton resourceType="Employee_Decision" onConfirm={() => submit.mutate(d)} />
                )}
                {d.decision.status !== 'Cancelled' && canManage && (
                  <Button size="small" danger onClick={() => setCancelling(d)}>{tx.shared.cancel}</Button>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<DecisionValues>
        open={editing !== undefined}
        title={editing ? `${tx.common.edit} ${editing.decision.number}` : tx.hr.newDecision}
        initialValues={
          editing
            ? decisionValues(editing)
            : {}
        }
        versioned={editing ? {
          rowVersion: editing.decision.rowVersion,
          reload: async () => {
            const x = await unwrap(api.GET('/api/v1/Employee_Decision/{id}', { params: { path: { id: editing.decision.id } } }));
            return { values: decisionValues(x), rowVersion: x.decision.rowVersion };
          },
          compare: [
            { name: 'type', label: tx.hr.decisionType },
            { name: 'number', label: tx.shared.number },
            { name: 'effectiveDate', label: tx.hr.effectiveDate },
            { name: 'documentId', label: tx.shared.document, format: docTitle },
          ],
        } : undefined}
        onSubmit={(v, rv) =>
          editing
            ? unwrap(api.PATCH('/api/v1/Employee_Decision/{id}', { params: { path: { id: editing.decision.id } }, body: toBody(v), headers: ifMatch(rv ?? editing.decision.rowVersion) }))
            : unwrap(api.POST('/api/v1/Employee_Decision', { body: { employeeId, ...toBody(v) } }))
        }
        invalidate={[key]}
        onClose={() => setEditing(undefined)}
      >
        <Form.Item name="type" label={tx.hr.decisionType} rules={required} extra={tx.shared.configuredHint}><Input /></Form.Item>
        <Form.Item name="number" label={tx.shared.number} rules={required}><Input /></Form.Item>
        <Form.Item name="effectiveDate" label={tx.hr.effectiveDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        <Form.Item name="documentId" label={tx.shared.document}><DocumentSelect context="HR.Decision" subject={{ employeeId }} /></Form.Item>
      </FormModal>
      <ReasonModal
        open={cancelling !== null}
        title={`${tx.shared.cancel} ${cancelling?.decision.number ?? ''}`}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Employee_Decision/{id}/Cancel', {
            params: { path: { id: cancelling!.decision.id } }, body: { reason }, headers: ifMatch(cancelling!.decision.rowVersion),
          }))
        }
        invalidate={[key]}
        onClose={() => setCancelling(null)}
      />
    </>
  );
}

function TasksTable({ tasks, actions, people }: { tasks: Task[]; actions?: (t: Task) => ReactNode; people?: Record<string, string> }) {
  const users = useUserOptions();
  return (
    <ClientTable<Task>
      rowKey="id"
      size="small"
      dataSource={tasks}
      columns={[
        { title: tx.hr.taskType, dataIndex: 'type' },
        { title: tx.shared.owner, dataIndex: 'ownerUserId', render: (id: string) => people?.[id] ?? (users.name(id) || shortId(id)) },
        { title: tx.shared.dueDate, dataIndex: 'dueDate', width: 110, render: formatDate },
        { title: tx.common.status, dataIndex: 'status', width: 110, render: (s: string) => <StatusTag status={s} /> },
        { title: tx.hr.evidence, dataIndex: 'evidenceDocumentId', width: 110, render: (id: string | null) => shortId(id) },
        ...(actions ? [{ title: '', width: 170, render: (_: unknown, t: Task) => actions(t) }] : []),
      ]}
    />
  );
}

/** FR-HR-007: checklist bàn giao và khoản còn treo ở AST, FIN, IAM. */
export function OffboardingPanel({ employeeId }: { employeeId: string }) {
  const { can } = useAuth();
  const canManage = can(P.offboarding.manage);
  const [adding, setAdding] = useState(false);
  const [completing, setCompleting] = useState<Task | null>(null);
  const [waiving, setWaiving] = useState<Task | null>(null);
  const [closing, setClosing] = useState(false);
  const key = ['employee', 'offboarding', employeeId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Employee/{id}/Offboarding', { params: { path: { id: employeeId } } })),
  });
  const o = q.data;

  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {o && (
        <>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={tx.hr.checklistComplete}>{o.checklistComplete ? <Tag color="green">{tx.common.yes}</Tag> : <Tag color="orange">{tx.common.no}</Tag>}</Descriptions.Item>
            <Descriptions.Item label={tx.hr.accountActive}>{o.accountActive ? <Tag color="orange">{tx.common.yes}</Tag> : <Tag>{tx.common.no}</Tag>}</Descriptions.Item>
            <Descriptions.Item label={tx.hr.heldEquipment}>
              {o.equipment.length === 0 ? '—' : o.equipment.map((e) => <Tag key={e.equipmentId}>{e.code} · {e.name} ({formatDateTime(e.startAt)})</Tag>)}
            </Descriptions.Item>
            <Descriptions.Item label={tx.hr.advances}>
              {o.advances.length === 0 ? '—' : o.advances.map((a) => <Tag key={a.currencyCode} color="orange">{formatAmount(a.balance, a.currencyCode)}</Tag>)}
            </Descriptions.Item>
          </Descriptions>
          {/* C3 (chốt 2026-12-12): đóng hồ sơ nghỉ việc – chặn khi còn việc mở, thiết bị chưa thu, tạm ứng chưa quyết toán; tự khóa tài khoản. */}
          {o.closure ? (
            <Alert type="success" showIcon message={tx.hr.offboardingClosed}
              description={<>{tx.hr.offboardingClosedAt(formatDateTime(o.closure.closedAt))}{o.closure.note && <div>{o.closure.note}</div>}</>} />
          ) : (
            canManage && !o.canClose && <Alert type="info" showIcon message={tx.hr.cannotClose} />
          )}
          {canManage && !o.closure && (
            <Space wrap>
              <Button type="primary" onClick={() => setAdding(true)}>{tx.hr.newTask}</Button>
              <Button danger disabled={!o.canClose} onClick={() => setClosing(true)}>{tx.hr.closeOffboarding}</Button>
            </Space>
          )}
          <TasksTable
            tasks={o.tasks}
            people={o.people}
            actions={(t) =>
              canManage && t.status === 'Open' && (
                <Space>
                  <Button size="small" type="primary" onClick={() => setCompleting(t)}>{tx.shared.complete}</Button>
                  <Button size="small" onClick={() => setWaiving(t)}>{tx.hr.waive}</Button>
                </Space>
              )
            }
          />
        </>
      )}
      <FormModal<{ type: string; ownerEmployeeId: string; dueDate: Dayjs | null }>
        open={adding}
        title={tx.hr.newTask}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Offboarding_Task', { body: { employeeId, type: v.type, ownerEmployeeId: v.ownerEmployeeId, dueDate: toDateOnly(v.dueDate) } }))
        }
        invalidate={[key]}
        onClose={() => setAdding(false)}
      >
        <Form.Item name="type" label={tx.hr.taskType} rules={required}><Input /></Form.Item>
        <Form.Item name="ownerEmployeeId" label={tx.shared.owner} rules={required} extra={tx.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
        <Form.Item name="dueDate" label={tx.shared.dueDate}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </FormModal>
      <FormModal<{ evidenceDocumentId: string }>
        open={completing !== null}
        title={`${tx.shared.complete} · ${completing?.type ?? ''}`}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Offboarding_Task/{id}/Complete', { params: { path: { id: completing!.id } }, body: v, headers: ifMatch(completing!.rowVersion) }))
        }
        invalidate={[key]}
        onClose={() => setCompleting(null)}
      >
        <Form.Item name="evidenceDocumentId" label={tx.hr.evidence} rules={required}><DocumentSelect context="HR.OffboardingTask" subject={{ employeeId }} /></Form.Item>
      </FormModal>
      <ReasonModal
        open={waiving !== null}
        title={`${tx.hr.waive} · ${waiving?.type ?? ''}`}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Offboarding_Task/{id}/Waive', { params: { path: { id: waiving!.id } }, body: { reason }, headers: ifMatch(waiving!.rowVersion) }))
        }
        invalidate={[key]}
        onClose={() => setWaiving(null)}
      />
      <FormModal<{ note?: string }>
        open={closing}
        title={tx.hr.closeOffboarding}
        okText={tx.hr.closeOffboarding}
        danger
        success={tx.hr.closedDone}
        extra={<Alert type="warning" showIcon message={tx.hr.closeOffboardingHint} style={{ marginBottom: 12 }} />}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Employee/{id}/Offboarding/Close', { params: { path: { id: employeeId } }, body: { note: v.note?.trim() || null } }))
        }
        invalidate={[key, ['employee']]}
        onClose={() => setClosing(false)}
      >
        <Form.Item name="note" label={tx.shared.note} rules={[{ max: 1000 }]}><Input.TextArea rows={3} /></Form.Item>
      </FormModal>
    </Space>
  );
}
