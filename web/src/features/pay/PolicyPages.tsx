import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Drawer, Form, Input, InputNumber, Space, Tag, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, formatDateTime, fromDateOnly, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal } from '@/shared/FormModal';
import { useOpenParamEffect } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { DEFAULT_FORMULA, summarizeFormula, FormulaFields, FormulaView, fromFormulaValues, ItemAmountsField, itemsToRecord, toFormulaValues, type FormulaValues } from './FormulaEditor';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Policy = Schemas['SalaryPolicyDto'];
type TestRun = Schemas['PolicyTestRunDto'];
type Component = Schemas['PayComponentDto'];


export function ComponentsTable({ rows }: { rows: Component[] }) {
  return (
    <ClientTable
      rowKey="code"
      size="small"
      dataSource={rows}
      columns={[
        { title: tx.pay.components, dataIndex: 'code' },
        { title: '', dataIndex: 'kind', width: 110, render: (k: string) => (k === 'Deduction' ? <Tag color="red">{tx.pay.deduction}</Tag> : <Tag color="green">{tx.pay.earning}</Tag>) },
        { title: tx.pay.amount, dataIndex: 'amount', align: 'right', render: (n: number) => formatAmount(n) },
      ]}
    />
  );
}

/** FR-PAY-001/002: chính sách lương có phiên bản, công thức khai báo, chạy thử trước khi trình kích hoạt. */
export function SalaryPoliciesPage() {
  const { can } = useAuth();
  const [creating, setCreating] = useState<{ code?: string } | null>(null);
  const [viewing, setViewing] = useState<string | null>(null);
  useOpenParamEffect((id) => setViewing(id));

  const q = useQuery({
    queryKey: ['salaryPolicy', 'list'],
    queryFn: () => unwrap(api.GET('/api/v1/Salary_Policy', { params: { query: {} } })),
  });

  return (
    <Card title={tx.pay.policies}>
      <ClientTable<Policy>
        toolbar="full"
        onReload={() => void q.refetch()}
        exportType="Salary_Policy"
        onCreate={can(P.salaryPolicy.manage) ? () => setCreating({}) : undefined}
        rowKey="id"
        loading={q.isFetching}
        dataSource={[...(q.data ?? [])].sort((a, b) => a.code.localeCompare(b.code) || b.versionNumber - a.versionNumber)}
        pageSize={20}
        columns={[
          { title: tx.common.code, dataIndex: 'code', width: 160 },
          { title: tx.time.version, dataIndex: 'versionNumber', width: 90 },
          { title: tx.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 120, render: formatDate },
          { title: tx.common.effectiveTo, dataIndex: 'effectiveTo', width: 120, render: formatDate },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.common.actions,
            render: (_, p) => (
              <Space>
                <Button size="small" onClick={() => setViewing(p.id)}>{tx.common.detail}</Button>
                {can(P.salaryPolicy.manage) && p.status === 'Active' && (
                  <Button size="small" onClick={() => setCreating({ code: p.code })}>{tx.pay.newVersion}</Button>
                )}
              </Space>
            ),
          },
        ]}
      />
      <PolicyFormModal open={creating !== null} code={creating?.code} onClose={() => setCreating(null)} />
      <PolicyDrawer policyId={viewing} policies={q.data ?? []} onClose={() => setViewing(null)} />
    </Card>
  );
}

function PolicyFormModal({ open, code, policy, onClose }: { open: boolean; code?: string; policy?: Policy; onClose: () => void }) {
  return (
    <FormModal<{ code: string; effectiveFrom: Dayjs; formula: FormulaValues }>
      open={open}
      width={980}
      title={policy ? `${tx.common.edit} ${policy.code} v${policy.versionNumber}` : code ? `${tx.pay.newVersion} ${code}` : `${tx.common.create} ${tx.pay.policies.toLowerCase()}`}
      initialValues={
        policy
          ? { code: policy.code, effectiveFrom: fromDateOnly(policy.effectiveFrom) ?? dayjs(), formula: toFormulaValues(policy.formulaDefinition) }
          : { code, effectiveFrom: dayjs().add(1, 'month').startOf('month'), formula: DEFAULT_FORMULA }
      }
      extra={<Alert type="info" showIcon message={tx.pay.formulaHint} style={{ marginBottom: 12 }} />}
      versioned={policy ? {
        rowVersion: policy.rowVersion,
        reload: async () => {
          const x = (await unwrap(api.GET('/api/v1/Salary_Policy'))).find((y) => y.id === policy.id);
          if (!x) throw new Error(tx.common.notFound);
          return { values: { code: x.code, effectiveFrom: fromDateOnly(x.effectiveFrom) ?? dayjs(), formula: toFormulaValues(x.formulaDefinition) }, rowVersion: x.rowVersion };
        },
        compare: [
          { name: 'effectiveFrom', label: tx.common.effectiveFrom },
          { name: 'formula', label: tx.pay.formula, format: summarizeFormula },
        ],
      } : undefined}
      onSubmit={(v, rv) => {
        const body = { code: v.code, effectiveFrom: toDateOnly(v.effectiveFrom) ?? '', formulaDefinition: fromFormulaValues(v.formula) as unknown };
        return policy
          ? unwrap(api.PATCH('/api/v1/Salary_Policy/{id}', { params: { path: { id: policy.id } }, body, headers: ifMatch(rv ?? policy.rowVersion) }))
          : unwrap(api.POST('/api/v1/Salary_Policy', { body }));
      }}
      invalidate={[['salaryPolicy']]}
      onClose={onClose}
    >
      <Space>
        <Form.Item name="code" label={tx.common.code} rules={required}><Input disabled={!!policy || !!code} /></Form.Item>
        <Form.Item name="effectiveFrom" label={tx.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </Space>
      <FormulaFields name="formula" />
    </FormModal>
  );
}

interface CaseValues {
  positionCode: string;
  presentDays: number;
  paidLeaveDays: number;
  unpaidLeaveDays: number;
  approvedOvertimeMinutes: number;
  items?: { code: string; amount: number }[];
}

function PolicyDrawer({ policyId, policies, onClose }: { policyId: string | null; policies: Policy[]; onClose: () => void }) {
  const { can } = useAuth();
  const [editing, setEditing] = useState(false);
  const [testing, setTesting] = useState(false);
  const [run, setRun] = useState<TestRun | null>(null);
  const p = policies.find((x) => x.id === policyId);

  useEffect(() => setRun(null), [policyId]);

  const submit = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Salary_Policy/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [['salaryPolicy'], ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );

  return (
    <Drawer open={policyId !== null} onClose={onClose} width={900} destroyOnHidden title={p ? `${p.code} v${p.versionNumber}` : tx.common.loading}>
      {p && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space wrap>
            <StatusTag status={p.status} />
            <WorkflowProgressButton resourceType="Salary_Policy" resourceId={p.id} />
            <span>{tx.common.effectiveFrom}: {formatDate(p.effectiveFrom)}</span>
            {p.effectiveTo && <span>{tx.common.effectiveTo}: {formatDate(p.effectiveTo)}</span>}
            <span style={{ color: 'var(--ems-text-secondary)' }}>{tx.common.updatedAt}: {formatDateTime(p.updatedAt ?? p.createdAt)}</span>
          </Space>
          <Space wrap>
            {['Draft', 'Tested'].includes(p.status) && can(P.salaryPolicy.manage) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
            {['Draft', 'Tested'].includes(p.status) && can(P.salaryPolicy.manage) && <Button size="small" type="primary" onClick={() => setTesting(true)}>{tx.pay.test}</Button>}
            {p.status === 'Tested' && can(P.salaryPolicy.submit) && (
              <SubmitButton resourceType="Salary_Policy" onConfirm={() => submit.mutate(p.id)} />
            )}
          </Space>
          <FormulaView raw={p.formulaDefinition} />
          {run && (
            <Space direction="vertical" style={{ width: '100%' }}>
              <Alert type={run.passed ? 'success' : 'error'} showIcon message={run.passed ? tx.pay.passed : tx.pay.failed} />
              <ClientTable
                rowKey="case"
                size="small"
                dataSource={run.cases}
                expandable={{ expandedRowRender: (c) => <ComponentsTable rows={c.components} /> }}
                columns={[
                  { title: tx.pay.testCase, dataIndex: 'case', width: 70 },
                  { title: tx.pay.positionCode, dataIndex: 'positionCode' },
                  { title: tx.pay.gross, dataIndex: 'gross', align: 'right', render: (n: number) => formatAmount(n) },
                  { title: tx.pay.deductions, dataIndex: 'deductions', align: 'right', render: (n: number) => formatAmount(n) },
                  { title: tx.pay.net, dataIndex: 'net', align: 'right', render: (n: number) => <strong>{formatAmount(n)}</strong> },
                  { title: tx.pay.errors, dataIndex: 'errors', render: (e: string[]) => e.map((x) => <Typography.Text key={x} type="danger">{x} </Typography.Text>) },
                ]}
              />
            </Space>
          )}
          <PolicyFormModal open={editing} policy={p} onClose={() => setEditing(false)} />
          <FormModal<{ cases: CaseValues[] }>
            open={testing}
            width={900}
            title={`${tx.pay.test} ${p.code} v${p.versionNumber}`}
            okText={tx.pay.test}
            initialValues={{ cases: [{ positionCode: '', presentDays: 26, paidLeaveDays: 0, unpaidLeaveDays: 0, approvedOvertimeMinutes: 0, items: [] }] }}
            extra={<Alert type="info" showIcon message={tx.pay.testHint} style={{ marginBottom: 12 }} />}
            onSubmit={async (v) => {
              const result = await unwrap(api.POST('/api/v1/Salary_Policy/{id}/Test', {
                params: { path: { id: p.id } },
                body: {
                  cases: v.cases.map((c) => ({
                    positionCode: c.positionCode,
                    presentDays: c.presentDays,
                    paidLeaveDays: c.paidLeaveDays,
                    unpaidLeaveDays: c.unpaidLeaveDays,
                    approvedOvertimeMinutes: c.approvedOvertimeMinutes,
                    items: itemsToRecord(c.items),
                  })),
                },
                headers: ifMatch(p.rowVersion),
              }));
              setRun(result);
              return result.passed ? tx.pay.passed : tx.pay.failed;
            }}
            invalidate={[['salaryPolicy']]}
            onClose={() => setTesting(false)}
          >
            <Form.List name="cases">
              {(fields, { add, remove }) => (
                <>
                  {fields.map((field) => (
                    <Space key={field.key} align="start" wrap>
                      <Form.Item name={[field.name, 'positionCode']} label={tx.pay.positionCode} rules={required}><Input style={{ width: 120 }} /></Form.Item>
                      <Form.Item name={[field.name, 'presentDays']} label={tx.pay.presentDays}><InputNumber min={0} max={31} /></Form.Item>
                      <Form.Item name={[field.name, 'paidLeaveDays']} label={tx.pay.paidLeaveDays}><InputNumber min={0} max={31} /></Form.Item>
                      <Form.Item name={[field.name, 'unpaidLeaveDays']} label={tx.pay.unpaidLeaveDays}><InputNumber min={0} max={31} /></Form.Item>
                      <Form.Item name={[field.name, 'approvedOvertimeMinutes']} label={tx.time.overtime}><InputNumber min={0} /></Form.Item>
                      <Form.Item label={tx.pay.items}><ItemAmountsField name={[field.name, 'items']} /></Form.Item>
                      <Button style={{ marginTop: 30 }} danger onClick={() => remove(field.name)} disabled={fields.length === 1}>−</Button>
                    </Space>
                  ))}
                  <Button onClick={() => add({ positionCode: '', presentDays: 26, paidLeaveDays: 0, unpaidLeaveDays: 0, approvedOvertimeMinutes: 0, items: [] })}>
                    {tx.pay.addCase}
                  </Button>
                </>
              )}
            </Form.List>
          </FormModal>
        </Space>
      )}
      {!p && policyId && <Alert type="warning" message={errorMessage(new Error(tx.common.notFound))} />}
    </Drawer>
  );
}
