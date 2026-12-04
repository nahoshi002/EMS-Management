import { useQuery } from '@tanstack/react-query';
import { Button, Card, Checkbox, Form, Input, Select, Table } from 'antd';
import { useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useCustomerOptions, useUserOptions } from '@/shared/lookups';
import { ListToolbar, useOpenParamEffect } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { CaseDrawer } from './CaseDrawer';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Row = Schemas['CaseListItemDto'];
type CaseStatus = 'Draft' | 'Received' | 'In_Progress' | 'Waiting_Info' | 'Pending_Approval' | 'Resolved' | 'Closed';
export const classificationOptions = Object.entries(tx.cs.classifications).map(([value, label]) => ({ value, label }));

/** Loại / ưu tiên / phân loại bảo mật – loại và ưu tiên theo danh mục cấu hình máy chủ (FR-CASE-001). */
export function CaseClassFields() {
  return (
    <>
      <Form.Item name="type" label={tx.cs.type} rules={required} extra={tx.cs.configuredHint}><Input /></Form.Item>
      <Form.Item name="priority" label={tx.cs.priority} rules={required}><Input /></Form.Item>
      <Form.Item name="classification" label={tx.cs.classification}><Select allowClear options={classificationOptions} /></Form.Item>
    </>
  );
}

/** UI-CASE-01, FR-CASE-001..003: hồ sơ khiếu nại/phản ánh – nội bộ (người gửi) hoặc bên ngoài (ghi thay khách hàng). */
export function CasesPage() {
  const { can, canAny } = useAuth();
  const list = useListState();
  const customers = useCustomerOptions();
  const users = useUserOptions();
  const [status, setStatus] = useState<CaseStatus>();
  const url = useUrlFilters();
  const [mine, setMine] = useState(() => url.flag('Mine'));
  const [openOnly, setOpenOnly] = useState(() => url.flag('Open_Only'));
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  useOpenParamEffect((id) => setViewing(id));
  const q = useQuery({
    queryKey: ['case', 'list', list.query, status, mine, openOnly],
    queryFn: () => unwrap(api.GET('/api/v1/Case', {
      params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(mine ? { Mine: true } : {}), ...(openOnly ? { Open_Only: true } : {}) } },
    })),
  });
  return (
    <Card title={tx.cs.cases}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Case" exportParams={{ ...list.query, Status: status, Mine: mine || undefined, Open_Only: openOnly || undefined }}
        onCreate={canAny([P.caseFile.create, P.caseFile.receive]) ? () => setCreating(true) : undefined}
        filters={(
          <>
            <Select allowClear placeholder={tx.common.status} style={{ width: 170 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
              options={statusOptions(['Draft', 'Received', 'In_Progress', 'Waiting_Info', 'Pending_Approval', 'Resolved', 'Closed'])} />
            <Checkbox checked={mine} onChange={(e) => { setMine(e.target.checked); list.resetPage(); }}>{tx.cs.mine}</Checkbox>
            <ViewFilterTag view={openOnly ? 'Open' : undefined} onClear={() => { setOpenOnly(false); url.clear('Open_Only'); list.resetPage(); }} />
          </>
        )}
      />
      <Table<Row> rowKey={(r) => r.case.id} loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.cs.number, width: 150, render: (_, r) => r.case.number },
          { title: tx.cs.type, width: 120, render: (_, r) => r.case.type },
          { title: tx.cs.priority, width: 100, render: (_, r) => r.case.priority },
          { title: tx.crm.customers, render: (_, r) => (r.case.customerId ? (r.customerName ?? customers.name(r.case.customerId)) : tx.shared.internal) },
          { title: tx.cs.owner, render: (_, r) => r.ownerName ?? users.name(r.case.ownerUserId) },
          { title: tx.cs.classification, width: 100, render: (_, r) => tx.cs.classifications[r.case.classification] ?? r.case.classification },
          { title: tx.common.status, width: 150, render: (_, r) => <StatusTag status={r.case.status} /> },
          { title: tx.labels.taoLuc, width: 140, render: (_, r) => formatDateTime(r.case.createdAt) },
          { title: '', width: 90, render: (_, r) => <Button size="small" onClick={() => setViewing(r.case.id)}>{tx.common.detail}</Button> },
        ], q.data)} />
      <FormModal<Schemas['CreateCaseRequest']>
        open={creating}
        width={680}
        title={`${tx.common.create} ${tx.cs.cases.toLowerCase()}`}
        initialValues={{ classification: 'Normal' }}
        onSubmit={async (v) => {
          const r = await unwrap(api.POST('/api/v1/Case', {
            body: { customerId: v.customerId ?? null, type: v.type, priority: v.priority, classification: v.classification ?? null, content: v.content },
          }));
          setViewing(r.case.id);
        }}
        invalidate={[['case']]}
        onClose={() => setCreating(false)}
      >
        {can(P.caseFile.receive) && (
          <Form.Item name="customerId" label={tx.cs.customer}><Select allowClear showSearch filterOption={filterOption} options={customers.options} /></Form.Item>
        )}
        <CaseClassFields />
        <Form.Item name="content" label={tx.cs.content} rules={required}><Input.TextArea rows={4} /></Form.Item>
      </FormModal>
      <CaseDrawer caseId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}
