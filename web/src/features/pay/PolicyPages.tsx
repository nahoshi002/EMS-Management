import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Drawer, Form, Input, InputNumber, Space, Table, Tag, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, formatDateTime, fromDateOnly, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal } from '@/shared/FormModal';
import { ConfirmButton, useOpenParam } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';

type Policy = Schemas['SalaryPolicyDto'];
type TestRun = Schemas['PolicyTestRunDto'];
type Component = Schemas['PayComponentDto'];
const required = [{ required: true, message: vi.common.required }];

/** Khung công thức theo các thành phần khai báo của PayrollFormula (giá trị mặc định của máy chủ); bậc lương phải tự khai. */
const FORMULA_TEMPLATE = JSON.stringify(
  {
    standardDays: 26,
    standardHoursPerDay: 8,
    baseSalaryByPosition: {},
    paidLeaveTypes: ['Annual', 'Sick'],
    allowances: [],
    overtimeMultiplier: 1.5,
    deductions: [],
    anomalyChangeRatio: 0.2,
  },
  null,
  2,
);

const pretty = (raw: string) => {
  try {
    return JSON.stringify(JSON.parse(raw), null, 2);
  } catch {
    return raw;
  }
};

const jsonRule = {
  validator: async (_: unknown, value: string | undefined) => {
    if (!value) return;
    const parsed: unknown = JSON.parse(value);
    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) throw new Error();
  },
  message: 'JSON object',
};

export function ComponentsTable({ rows }: { rows: Component[] }) {
  return (
    <Table
      rowKey="code"
      size="small"
      pagination={false}
      dataSource={rows}
      columns={[
        { title: vi.pay.components, dataIndex: 'code' },
        { title: '', dataIndex: 'kind', width: 110, render: (k: string) => (k === 'Deduction' ? <Tag color="red">{vi.pay.deduction}</Tag> : <Tag color="green">{vi.pay.earning}</Tag>) },
        { title: vi.pay.amount, dataIndex: 'amount', align: 'right', render: (n: number) => formatAmount(n) },
      ]}
    />
  );
}

/** FR-PAY-001/002: chính sách lương có phiên bản, công thức khai báo, chạy thử trước khi trình kích hoạt. */
export function SalaryPoliciesPage() {
  const { can } = useAuth();
  const [code, setCode] = useState('');
  const [creating, setCreating] = useState<{ code?: string } | null>(null);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();

  useEffect(() => {
    if (!openId) return;
    setViewing(openId);
    clearOpen();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const q = useQuery({
    queryKey: ['salaryPolicy', 'list', code],
    queryFn: () => unwrap(api.GET('/api/v1/Salary_Policy', { params: { query: code ? { Code: code } : {} } })),
  });

  return (
    <Card title={vi.pay.policies} extra={can(P.salaryPolicy.manage) && <Button type="primary" onClick={() => setCreating({})}>{vi.common.create}</Button>}>
      <Space style={{ marginBottom: 12 }}>
        <Input.Search allowClear placeholder={vi.common.code} onSearch={(v) => setCode(v.trim())} style={{ width: 220 }} />
        <Button onClick={() => void q.refetch()}>{vi.common.reload}</Button>
      </Space>
      <Table<Policy>
        rowKey="id"
        loading={q.isFetching}
        dataSource={[...(q.data ?? [])].sort((a, b) => a.code.localeCompare(b.code) || b.versionNumber - a.versionNumber)}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: vi.common.code, dataIndex: 'code', width: 160 },
          { title: vi.time.version, dataIndex: 'versionNumber', width: 90 },
          { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 120, render: formatDate },
          { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', width: 120, render: formatDate },
          { title: vi.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions,
            render: (_, p) => (
              <Space>
                <Button size="small" onClick={() => setViewing(p.id)}>{vi.common.detail}</Button>
                {can(P.salaryPolicy.manage) && p.status === 'Active' && (
                  <Button size="small" onClick={() => setCreating({ code: p.code })}>{vi.pay.newVersion}</Button>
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
    <FormModal<{ code: string; effectiveFrom: Dayjs; formula: string }>
      open={open}
      width={760}
      title={policy ? `${vi.common.edit} ${policy.code} v${policy.versionNumber}` : code ? `${vi.pay.newVersion} ${code}` : `${vi.common.create} ${vi.pay.policies.toLowerCase()}`}
      initialValues={
        policy
          ? { code: policy.code, effectiveFrom: fromDateOnly(policy.effectiveFrom) ?? dayjs(), formula: pretty(policy.formulaDefinition) }
          : { code, effectiveFrom: dayjs().add(1, 'month').startOf('month'), formula: FORMULA_TEMPLATE }
      }
      extra={<Alert type="info" showIcon message={vi.pay.formulaHint} style={{ marginBottom: 12 }} />}
      onSubmit={(v) => {
        const body = { code: v.code, effectiveFrom: toDateOnly(v.effectiveFrom) ?? '', formulaDefinition: JSON.parse(v.formula) as unknown };
        return policy
          ? unwrap(api.PATCH('/api/v1/Salary_Policy/{id}', { params: { path: { id: policy.id } }, body, headers: ifMatch(policy.rowVersion) }))
          : unwrap(api.POST('/api/v1/Salary_Policy', { body }));
      }}
      invalidate={[['salaryPolicy']]}
      onClose={onClose}
    >
      <Space>
        <Form.Item name="code" label={vi.common.code} rules={required}><Input disabled={!!policy || !!code} /></Form.Item>
        <Form.Item name="effectiveFrom" label={vi.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
      </Space>
      <Form.Item name="formula" label={vi.pay.formula} rules={[...required, jsonRule]}>
        <Input.TextArea rows={18} style={{ fontFamily: 'monospace', fontSize: 12 }} />
      </Form.Item>
    </FormModal>
  );
}

interface CaseValues {
  positionCode: string;
  presentDays: number;
  paidLeaveDays: number;
  unpaidLeaveDays: number;
  approvedOvertimeMinutes: number;
  items: string;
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
    { invalidate: [['salaryPolicy'], ['workflowTask']], success: vi.common.submitted },
  );

  return (
    <Drawer open={policyId !== null} onClose={onClose} width={900} destroyOnHidden title={p ? `${p.code} v${p.versionNumber}` : vi.common.loading}>
      {p && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space wrap>
            <StatusTag status={p.status} />
            <span>{vi.common.effectiveFrom}: {formatDate(p.effectiveFrom)}</span>
            {p.effectiveTo && <span>{vi.common.effectiveTo}: {formatDate(p.effectiveTo)}</span>}
            <span style={{ color: '#888' }}>{vi.common.updatedAt}: {formatDateTime(p.updatedAt ?? p.createdAt)}</span>
          </Space>
          <Space wrap>
            {['Draft', 'Tested'].includes(p.status) && can(P.salaryPolicy.manage) && <Button size="small" onClick={() => setEditing(true)}>{vi.common.edit}</Button>}
            {['Draft', 'Tested'].includes(p.status) && can(P.salaryPolicy.manage) && <Button size="small" type="primary" onClick={() => setTesting(true)}>{vi.pay.test}</Button>}
            {p.status === 'Tested' && can(P.salaryPolicy.submit) && (
              <ConfirmButton title={vi.common.submitConfirm} onConfirm={() => submit.mutate(p.id)}>{vi.common.submit}</ConfirmButton>
            )}
          </Space>
          <pre style={{ background: '#fafafa', padding: 12, maxHeight: 360, overflow: 'auto', margin: 0 }}>{pretty(p.formulaDefinition)}</pre>
          {run && (
            <Space direction="vertical" style={{ width: '100%' }}>
              <Alert type={run.passed ? 'success' : 'error'} showIcon message={run.passed ? vi.pay.passed : vi.pay.failed} />
              <Table
                rowKey="case"
                size="small"
                dataSource={run.cases}
                pagination={false}
                expandable={{ expandedRowRender: (c) => <ComponentsTable rows={c.components} /> }}
                columns={[
                  { title: vi.pay.testCase, dataIndex: 'case', width: 70 },
                  { title: vi.pay.positionCode, dataIndex: 'positionCode' },
                  { title: vi.pay.gross, dataIndex: 'gross', align: 'right', render: (n: number) => formatAmount(n) },
                  { title: vi.pay.deductions, dataIndex: 'deductions', align: 'right', render: (n: number) => formatAmount(n) },
                  { title: vi.pay.net, dataIndex: 'net', align: 'right', render: (n: number) => <strong>{formatAmount(n)}</strong> },
                  { title: vi.pay.errors, dataIndex: 'errors', render: (e: string[]) => e.map((x) => <Typography.Text key={x} type="danger">{x} </Typography.Text>) },
                ]}
              />
            </Space>
          )}
          <PolicyFormModal open={editing} policy={p} onClose={() => setEditing(false)} />
          <FormModal<{ cases: CaseValues[] }>
            open={testing}
            width={900}
            title={`${vi.pay.test} ${p.code} v${p.versionNumber}`}
            okText={vi.pay.test}
            initialValues={{ cases: [{ positionCode: '', presentDays: 26, paidLeaveDays: 0, unpaidLeaveDays: 0, approvedOvertimeMinutes: 0, items: '' }] }}
            extra={<Alert type="info" showIcon message={vi.pay.testHint} style={{ marginBottom: 12 }} />}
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
                    items: c.items ? (JSON.parse(c.items) as Record<string, number>) : null,
                  })),
                },
                headers: ifMatch(p.rowVersion),
              }));
              setRun(result);
              return result.passed ? vi.pay.passed : vi.pay.failed;
            }}
            invalidate={[['salaryPolicy']]}
            onClose={() => setTesting(false)}
          >
            <Form.List name="cases">
              {(fields, { add, remove }) => (
                <>
                  {fields.map((field) => (
                    <Space key={field.key} align="start" wrap>
                      <Form.Item name={[field.name, 'positionCode']} label={vi.pay.positionCode} rules={required}><Input style={{ width: 120 }} /></Form.Item>
                      <Form.Item name={[field.name, 'presentDays']} label={vi.pay.presentDays}><InputNumber min={0} max={31} /></Form.Item>
                      <Form.Item name={[field.name, 'paidLeaveDays']} label={vi.pay.paidLeaveDays}><InputNumber min={0} max={31} /></Form.Item>
                      <Form.Item name={[field.name, 'unpaidLeaveDays']} label={vi.pay.unpaidLeaveDays}><InputNumber min={0} max={31} /></Form.Item>
                      <Form.Item name={[field.name, 'approvedOvertimeMinutes']} label={vi.time.overtime}><InputNumber min={0} /></Form.Item>
                      <Form.Item name={[field.name, 'items']} label={vi.pay.items} rules={[jsonRule]} extra='{"THUONG": 500000}'><Input style={{ width: 180 }} /></Form.Item>
                      <Button style={{ marginTop: 30 }} danger onClick={() => remove(field.name)} disabled={fields.length === 1}>−</Button>
                    </Space>
                  ))}
                  <Button onClick={() => add({ positionCode: '', presentDays: 26, paidLeaveDays: 0, unpaidLeaveDays: 0, approvedOvertimeMinutes: 0, items: '' })}>
                    {vi.pay.addCase}
                  </Button>
                </>
              )}
            </Form.List>
          </FormModal>
        </Space>
      )}
      {!p && policyId && <Alert type="warning" message={errorMessage(new Error(vi.common.notFound))} />}
    </Drawer>
  );
}
