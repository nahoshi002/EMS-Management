import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Card, Col, DatePicker, Drawer, Form, Input, InputNumber, Row, Select, Space, Table } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, downloadFile, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, fromDateOnly, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useDepartmentOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, ReportFileButtons, useOpenParamEffect } from '@/shared/PageParts';
import { uuidRule } from '@/shared/pickers';
import { ResourceSelect } from '@/shared/ResourceSelect';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Budget = Schemas['BudgetDto'];
type BudgetDetail = Schemas['BudgetDetailDto'];
type LineFigure = Schemas['BudgetLineFigureDto'];
type BudgetStatus = 'Draft' | 'Active' | 'Superseded' | 'Closed';

interface BudgetValues {
  code: string;
  departmentId: string | null;
  projectId: string | null;
  range: [Dayjs, Dayjs];
  currencyCode: string;
  lines: { categoryCode: string; approvedAmount: number; adjustmentAmount: number }[];
}


/** API-FIN-01..06: ngân sách có phiên bản – gốc, điều chỉnh, cam kết, đã chi, khả dụng; so sánh thực hiện. */
export function BudgetsPage() {
  const { can } = useAuth();
  const list = useListState();
  const departments = useDepartmentOptions();
  const [status, setStatus] = useState<BudgetStatus>();
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  useOpenParamEffect((id) => setViewing(id));

  const q = useQuery({
    queryKey: ['budget', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Budget', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });

  return (
    <Card title={tx.fin.budgets}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Budget" exportParams={{ ...list.query, Status: status }}
        onCreate={can(P.budget.manage) ? () => setCreating(true) : undefined}
        filters={<Select allowClear placeholder={tx.common.status} style={{ width: 170 }} options={statusOptions(['Draft', 'Active', 'Superseded', 'Closed'])}
          value={status} onChange={(v) => { setStatus(v); list.resetPage(); }} />}
      />
      <Table<Budget>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.common.code, dataIndex: 'code', width: 150 },
          { title: tx.time.version, dataIndex: 'versionNumber', width: 90 },
          { title: tx.pur.department, dataIndex: 'departmentId', render: (id: string | null) => departments.name(id) },
          { title: tx.time.startDate, dataIndex: 'startDate', width: 110, render: formatDate },
          { title: tx.time.endDate, dataIndex: 'endDate', width: 110, render: formatDate },
          { title: tx.fin.currency, dataIndex: 'currencyCode', width: 80 },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, b) => <Button size="small" onClick={() => setViewing(b.id)}>{tx.common.detail}</Button> },
        ], q.data)}
      />
      <BudgetFormModal open={creating} onClose={() => setCreating(false)} onSaved={setViewing} />
      <BudgetDrawer budgetId={viewing} onClose={() => setViewing(null)} onOpen={setViewing} />
    </Card>
  );
}

const budgetValues = (x: BudgetDetail): Partial<BudgetValues> => ({
  code: x.budget.code, departmentId: x.budget.departmentId, projectId: x.budget.projectId, currencyCode: x.budget.currencyCode,
  range: [fromDateOnly(x.budget.startDate) ?? dayjs(), fromDateOnly(x.budget.endDate) ?? dayjs()],
  lines: x.lines.map((l) => ({ categoryCode: l.categoryCode, approvedAmount: l.approvedAmount, adjustmentAmount: l.adjustmentAmount })),
});

function BudgetFormModal({ open, detail, onClose, onSaved }: { open: boolean; detail?: BudgetDetail; onClose: () => void; onSaved?: (id: string) => void }) {
  const departments = useDepartmentOptions();
  const b = detail?.budget;
  const isRevision = !!b && b.versionNumber > 1;
  return (
    <FormModal<BudgetValues>
      open={open}
      width={860}
      title={b ? `${tx.common.edit} ${b.code} v${b.versionNumber}` : `${tx.common.create} ${tx.fin.budgets.toLowerCase()}`}
      initialValues={
        b && detail
          ? budgetValues(detail)
          : { currencyCode: 'VND', range: [dayjs().startOf('year'), dayjs().endOf('year')], lines: [{ categoryCode: '', approvedAmount: 0, adjustmentAmount: 0 }] }
      }
      extra={isRevision ? <Alert type="info" showIcon message={tx.fin.reviseHint} style={{ marginBottom: 12 }} /> : undefined}
      versioned={b ? {
        rowVersion: b.rowVersion,
        reload: async () => {
          const x = await unwrap(api.GET('/api/v1/Budget/{id}', { params: { path: { id: b.id } } }));
          return { values: budgetValues(x), rowVersion: x.budget.rowVersion };
        },
        compare: [
          { name: 'departmentId', label: tx.pur.department, format: (v) => departments.name(v as string | null) || '—' },
          { name: 'range', label: tx.time.dateRange, format: (v) => (Array.isArray(v) ? v.map((d: Dayjs) => d.format('DD/MM/YYYY')).join(' – ') : '—') },
          { name: 'currencyCode', label: tx.fin.currency },
          { name: 'lines', label: tx.pur.lines },
        ],
      } : undefined}
      onSubmit={async (v, rv) => {
        const common = {
          departmentId: v.departmentId ?? null,
          startDate: toDateOnly(v.range[0]) ?? '',
          endDate: toDateOnly(v.range[1]) ?? '',
          currencyCode: v.currencyCode.trim().toUpperCase(),
          lines: v.lines.map((l) => ({ categoryCode: l.categoryCode, approvedAmount: l.approvedAmount ?? 0, adjustmentAmount: l.adjustmentAmount ?? 0 })),
        };
        const saved = b
          ? await unwrap(api.PATCH('/api/v1/Budget/{id}', { params: { path: { id: b.id } }, body: common, headers: ifMatch(rv ?? b.rowVersion) }))
          : await unwrap(api.POST('/api/v1/Budget', { body: { ...common, code: v.code, projectId: v.projectId || null } }));
        onSaved?.(saved.budget.id);
      }}
      invalidate={[['budget']]}
      onClose={onClose}
    >
      <Row gutter={12}>
        <Col span={6}><Form.Item name="code" label={tx.common.code} rules={required}><Input disabled={!!b} /></Form.Item></Col>
        <Col span={10}><Form.Item name="departmentId" label={tx.pur.department}><Select allowClear showSearch filterOption={filterOption} options={departments.options} /></Form.Item></Col>
        <Col span={8}><Form.Item name="projectId" label={tx.fin.project} rules={[uuidRule]}><ResourceSelect type="Project" disabled={!!b} /></Form.Item></Col>
      </Row>
      <Row gutter={12}>
        <Col span={16}><Form.Item name="range" label={tx.time.dateRange} rules={required}><DatePicker.RangePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item></Col>
        <Col span={8}><Form.Item name="currencyCode" label={tx.fin.currency} rules={[...required, { len: 3, message: 'ISO 4217' }]}><Input maxLength={3} /></Form.Item></Col>
      </Row>
      <Form.List name="lines">
        {(fields, { add, remove }) => (
          <>
            {fields.map((field) => (
              <Space key={field.key} align="start">
                <Form.Item name={[field.name, 'categoryCode']} rules={required}><Input placeholder={tx.fin.category} style={{ width: 200 }} disabled={isRevision} /></Form.Item>
                <Form.Item name={[field.name, 'approvedAmount']} rules={required}><InputNumber placeholder={tx.fin.approved} min={0} style={{ width: 200 }} disabled={isRevision} /></Form.Item>
                <Form.Item name={[field.name, 'adjustmentAmount']}><InputNumber placeholder={tx.fin.adjustment} style={{ width: 200 }} /></Form.Item>
                {!isRevision && <Button danger onClick={() => remove(field.name)} disabled={fields.length === 1}>−</Button>}
              </Space>
            ))}
            {!isRevision && <Button onClick={() => add({ categoryCode: '', approvedAmount: 0, adjustmentAmount: 0 })}>{tx.fin.addLine}</Button>}
          </>
        )}
      </Form.List>
    </FormModal>
  );
}

function BudgetDrawer({ budgetId, onClose, onOpen }: { budgetId: string | null; onClose: () => void; onOpen: (id: string) => void }) {
  const { can } = useAuth();
  const { message } = App.useApp();
  const departments = useDepartmentOptions();
  const [editing, setEditing] = useState(false);
  const q = useQuery({
    queryKey: ['budget', 'detail', budgetId],
    queryFn: () => unwrap(api.GET('/api/v1/Budget/{id}', { params: { path: { id: budgetId! } } })),
    enabled: budgetId !== null,
  });
  const d = q.data;
  const b = d?.budget;

  const submit = useApiMutation((id: string) => unwrap(api.POST('/api/v1/Budget/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [['budget'], ['workflowTask'], ['workflowProgress']], success: tx.common.submitted });
  const revise = useApiMutation((id: string) => unwrap(api.POST('/api/v1/Budget/{id}/Revise', { params: { path: { id } } })),
    { invalidate: [['budget']], onSuccess: (x) => onOpen(x.budget.id) });
  const close = useApiMutation((x: Budget) => unwrap(api.POST('/api/v1/Budget/{id}/Close', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['budget']] });

  const report = async () => {
    try {
      await downloadFile(`/api/v1/Budget/Report?Budget_ID=${budgetId}&Format=csv`, `ngan-sach-${b?.code ?? ''}.csv`);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  const money = (n: number) => formatAmount(n);
  const sum = (k: keyof LineFigure) => (d?.lines ?? []).reduce((s, l) => s + (l[k] as number), 0);

  return (
    <Drawer open={budgetId !== null} onClose={onClose} width={1040} destroyOnHidden title={b ? `${b.code} v${b.versionNumber}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {b && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Space wrap>
            <StatusTag status={b.status} />
            <WorkflowProgressButton resourceType="Budget" resourceId={b.id} />
            <span>{departments.name(b.departmentId)}</span>
            <span>{formatDate(b.startDate)} → {formatDate(b.endDate)}</span>
            <span>{b.currencyCode}</span>
          </Space>
          <Space wrap>
            {b.status === 'Draft' && can(P.budget.manage) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
            {b.status === 'Draft' && can(P.budget.submit) && (
              <SubmitButton resourceType="Budget" onConfirm={() => submit.mutate(b.id)} />
            )}
            {b.status === 'Active' && can(P.budget.manage) && (
              <>
                <ConfirmButton title={`${tx.fin.revise}?`} onConfirm={() => revise.mutate(b.id)}>{tx.fin.revise}</ConfirmButton>
                <ConfirmButton title={`${tx.fin.closeBudget}?`} danger onConfirm={() => close.mutate(b)}>{tx.fin.closeBudget}</ConfirmButton>
              </>
            )}
            {can(P.budget.report) && <Button size="small" icon={<DownloadOutlined />} onClick={() => void report()}>{tx.shared.downloadCsv}</Button>}
            {can(P.budget.report) && <ReportFileButtons path="/api/v1/Budget/Report" params={{ Budget_ID: budgetId }} name={`ngan-sach-${b?.code ?? ''}`} />}
          </Space>
          <Table<LineFigure>
            rowKey="id"
            size="small"
            dataSource={d.lines}
            pagination={false}
            summary={() => (
              <Table.Summary.Row>
                <Table.Summary.Cell index={0}><strong>{tx.fin.total}</strong></Table.Summary.Cell>
                {(['approvedAmount', 'adjustmentAmount', 'totalAmount', 'committedAmount', 'actualAmount', 'availableAmount'] as const).map((k, i) => (
                  <Table.Summary.Cell key={k} index={i + 1} align="right"><strong>{money(sum(k))}</strong></Table.Summary.Cell>
                ))}
              </Table.Summary.Row>
            )}
            columns={[
              { title: tx.fin.category, dataIndex: 'categoryCode' },
              { title: tx.fin.approved, dataIndex: 'approvedAmount', align: 'right', render: money },
              { title: tx.fin.adjustment, dataIndex: 'adjustmentAmount', align: 'right', render: money },
              { title: tx.fin.total, dataIndex: 'totalAmount', align: 'right', render: money },
              { title: tx.fin.committed, dataIndex: 'committedAmount', align: 'right', render: money },
              { title: tx.fin.actual, dataIndex: 'actualAmount', align: 'right', render: money },
              { title: tx.fin.available, dataIndex: 'availableAmount', align: 'right', render: (n: number) => <strong style={{ color: n < 0 ? 'var(--ems-danger)' : undefined }}>{money(n)}</strong> },
            ]}
          />
          <BudgetFormModal open={editing} detail={d} onClose={() => setEditing(false)} />
        </Space>
      )}
    </Drawer>
  );
}
