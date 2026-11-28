import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Col, DatePicker, Descriptions, Form, Input, Row, Select, Space, Table, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState, type ReactNode } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDate, formatDateTime, fromDateOnly, toDateOnly } from '@/shared/dates';
import { formatAmount, shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { DocumentSelect, EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';

type Contract = Schemas['EmployeeContractDto'];
type DecisionView = Schemas['EmployeeDecisionViewDto'];
type Task = Schemas['OffboardingTaskDto'];

const required = [{ required: true, message: vi.common.required }];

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
    { invalidate: [key, ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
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
      {canManage && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setEditing(null)}>{vi.hr.newContract}</Button>}
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table<Contract>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={contracts}
        pagination={false}
        columns={[
          { title: vi.shared.number, dataIndex: 'number', width: 140 },
          { title: vi.hr.contractType, dataIndex: 'type' },
          { title: vi.hr.parentContract, dataIndex: 'parentContractId', render: (id: string | null) => (id ? numberOf(id) : '') },
          { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 110, render: formatDate },
          { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', width: 110, render: formatDate },
          { title: vi.common.status, dataIndex: 'status', width: 160, render: (s: string, x) => <><StatusTag status={s} />{s === 'Draft' && <WorkflowProgressButton resourceType="Employee_Contract" resourceId={x.id} />}</> },
          {
            title: vi.common.actions,
            width: 230,
            render: (_, c) => (
              <Space wrap>
                {c.status === 'Draft' && canManage && <Button size="small" onClick={() => setEditing(c)}>{vi.common.edit}</Button>}
                {c.status === 'Draft' && can(P.contract.submit) && (
                  <ConfirmButton title={vi.common.submitConfirm} onConfirm={() => submit.mutate(c)}>{vi.common.submit}</ConfirmButton>
                )}
                {c.status === 'Active' && canManage && <Button size="small" danger onClick={() => setTerminating(c)}>{vi.hr.terminate}</Button>}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<ContractValues>
        open={editing !== undefined}
        width={680}
        title={editing ? `${vi.common.edit} ${editing.number}` : vi.hr.newContract}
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
            { name: 'number', label: vi.shared.number },
            { name: 'type', label: vi.hr.contractType },
            { name: 'effectiveFrom', label: vi.common.effectiveFrom },
            { name: 'effectiveTo', label: vi.common.effectiveTo },
            { name: 'documentId', label: vi.shared.document, format: (v) => (v ? String(v).slice(0, 8) : '—') },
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
        <Form.Item name="parentContractId" label={vi.hr.parentContract}>
          <Select allowClear disabled={!!editing} options={contracts.filter((c) => !c.parentContractId).map((c) => ({ value: c.id, label: `${c.number} · ${c.type}` }))} />
        </Form.Item>
        <Row gutter={12}>
          <Col span={12}><Form.Item name="number" label={vi.shared.number} rules={required}><Input /></Form.Item></Col>
          <Col span={12}><Form.Item name="type" label={vi.hr.contractType} rules={required} extra={vi.shared.configuredHint}><Input /></Form.Item></Col>
        </Row>
        <Row gutter={12}>
          <Col span={12}><Form.Item name="effectiveFrom" label={vi.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item></Col>
          <Col span={12}><Form.Item name="effectiveTo" label={vi.common.effectiveTo}><DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item></Col>
        </Row>
        <Form.Item name="documentId" label={vi.shared.document} extra={vi.labels.trinhDuyetCanVanBanHop}><DocumentSelect /></Form.Item>
      </FormModal>
      <ReasonModal
        open={terminating !== null}
        title={`${vi.hr.terminate} ${terminating?.number ?? ''}`}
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
    { invalidate: [key, ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );

  const toBody = (v: DecisionValues) => ({ type: v.type, number: v.number, effectiveDate: toDateOnly(v.effectiveDate) ?? '', documentId: v.documentId ?? null });

  return (
    <>
      {canManage && <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setEditing(null)}>{vi.hr.newDecision}</Button>}
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table<DecisionView>
        rowKey={(d) => d.decision.id}
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={false}
        expandable={{
          rowExpandable: (d) => d.tasks.length > 0,
          expandedRowRender: (d) => <TasksTable tasks={d.tasks} />,
        }}
        columns={[
          { title: vi.shared.number, render: (_, d) => d.decision.number, width: 140 },
          {
            title: vi.hr.decisionType,
            render: (_, d) => (
              <Space size={4}>
                {d.decision.type}
                {d.restricted && <Tag color="red">{vi.hr.restricted}</Tag>}
                {d.termination && <Tag color="volcano">{vi.hr.termination}</Tag>}
              </Space>
            ),
          },
          { title: vi.hr.effectiveDate, width: 120, render: (_, d) => formatDate(d.decision.effectiveDate) },
          { title: vi.common.status, width: 160, render: (_, d) => <><StatusTag status={d.decision.status} />{d.decision.status === 'Draft' && <WorkflowProgressButton resourceType="Employee_Decision" resourceId={d.decision.id} />}</> },
          {
            title: vi.common.actions,
            width: 230,
            render: (_, d) => (
              <Space wrap>
                {d.decision.status === 'Draft' && canManage && <Button size="small" onClick={() => setEditing(d)}>{vi.common.edit}</Button>}
                {d.decision.status === 'Draft' && can(P.decision.submit) && (
                  <ConfirmButton title={vi.common.submitConfirm} onConfirm={() => submit.mutate(d)}>{vi.common.submit}</ConfirmButton>
                )}
                {d.decision.status !== 'Cancelled' && canManage && (
                  <Button size="small" danger onClick={() => setCancelling(d)}>{vi.shared.cancel}</Button>
                )}
              </Space>
            ),
          },
        ]}
      />
      <FormModal<DecisionValues>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.decision.number}` : vi.hr.newDecision}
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
            { name: 'type', label: vi.hr.decisionType },
            { name: 'number', label: vi.shared.number },
            { name: 'effectiveDate', label: vi.hr.effectiveDate },
            { name: 'documentId', label: vi.shared.document, format: (v) => (v ? String(v).slice(0, 8) : '—') },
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
        <Form.Item name="type" label={vi.hr.decisionType} rules={required} extra={vi.shared.configuredHint}><Input /></Form.Item>
        <Form.Item name="number" label={vi.shared.number} rules={required}><Input /></Form.Item>
        <Form.Item name="effectiveDate" label={vi.hr.effectiveDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        <Form.Item name="documentId" label={vi.shared.document}><DocumentSelect /></Form.Item>
      </FormModal>
      <ReasonModal
        open={cancelling !== null}
        title={`${vi.shared.cancel} ${cancelling?.decision.number ?? ''}`}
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
    <Table<Task>
      rowKey="id"
      size="small"
      dataSource={tasks}
      pagination={false}
      columns={[
        { title: vi.hr.taskType, dataIndex: 'type' },
        { title: vi.shared.owner, dataIndex: 'ownerUserId', render: (id: string) => people?.[id] ?? (users.name(id) || shortId(id)) },
        { title: vi.shared.dueDate, dataIndex: 'dueDate', width: 110, render: formatDate },
        { title: vi.common.status, dataIndex: 'status', width: 110, render: (s: string) => <StatusTag status={s} /> },
        { title: vi.hr.evidence, dataIndex: 'evidenceDocumentId', width: 110, render: (id: string | null) => shortId(id) },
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
            <Descriptions.Item label={vi.hr.checklistComplete}>{o.checklistComplete ? <Tag color="green">{vi.common.yes}</Tag> : <Tag color="orange">{vi.common.no}</Tag>}</Descriptions.Item>
            <Descriptions.Item label={vi.hr.accountActive}>{o.accountActive ? <Tag color="orange">{vi.common.yes}</Tag> : <Tag>{vi.common.no}</Tag>}</Descriptions.Item>
            <Descriptions.Item label={vi.hr.heldEquipment}>
              {o.equipment.length === 0 ? '—' : o.equipment.map((e) => <Tag key={e.equipmentId}>{e.code} · {e.name} ({formatDateTime(e.startAt)})</Tag>)}
            </Descriptions.Item>
            <Descriptions.Item label={vi.hr.advances}>
              {o.advances.length === 0 ? '—' : o.advances.map((a) => <Tag key={a.currencyCode} color="orange">{formatAmount(a.balance, a.currencyCode)}</Tag>)}
            </Descriptions.Item>
          </Descriptions>
          {canManage && <Button type="primary" style={{ alignSelf: 'flex-start' }} onClick={() => setAdding(true)}>{vi.hr.newTask}</Button>}
          <TasksTable
            tasks={o.tasks}
            people={o.people}
            actions={(t) =>
              canManage && t.status === 'Open' && (
                <Space>
                  <Button size="small" type="primary" onClick={() => setCompleting(t)}>{vi.shared.complete}</Button>
                  <Button size="small" onClick={() => setWaiving(t)}>{vi.hr.waive}</Button>
                </Space>
              )
            }
          />
        </>
      )}
      <FormModal<{ type: string; ownerEmployeeId: string; dueDate: Dayjs | null }>
        open={adding}
        title={vi.hr.newTask}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Offboarding_Task', { body: { employeeId, type: v.type, ownerEmployeeId: v.ownerEmployeeId, dueDate: toDateOnly(v.dueDate) } }))
        }
        invalidate={[key]}
        onClose={() => setAdding(false)}
      >
        <Form.Item name="type" label={vi.hr.taskType} rules={required}><Input /></Form.Item>
        <Form.Item name="ownerEmployeeId" label={vi.shared.owner} rules={required} extra={vi.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
        <Form.Item name="dueDate" label={vi.shared.dueDate}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </FormModal>
      <FormModal<{ evidenceDocumentId: string }>
        open={completing !== null}
        title={`${vi.shared.complete} · ${completing?.type ?? ''}`}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Offboarding_Task/{id}/Complete', { params: { path: { id: completing!.id } }, body: v, headers: ifMatch(completing!.rowVersion) }))
        }
        invalidate={[key]}
        onClose={() => setCompleting(null)}
      >
        <Form.Item name="evidenceDocumentId" label={vi.hr.evidence} rules={required}><DocumentSelect /></Form.Item>
      </FormModal>
      <ReasonModal
        open={waiving !== null}
        title={`${vi.hr.waive} · ${waiving?.type ?? ''}`}
        onSubmit={(reason) =>
          unwrap(api.POST('/api/v1/Offboarding_Task/{id}/Waive', { params: { path: { id: waiving!.id } }, body: { reason }, headers: ifMatch(waiving!.rowVersion) }))
        }
        invalidate={[key]}
        onClose={() => setWaiving(null)}
      />
    </Space>
  );
}
