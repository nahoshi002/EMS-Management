import { useQuery } from '@tanstack/react-query';
import { Button, Card, Checkbox, Form, Input, Select, Table } from 'antd';
import { useEffect, useState } from 'react';
import { api, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useCustomerOptions, useUserOptions } from '@/shared/lookups';
import { ListToolbar, useOpenParam } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { CaseDrawer } from './CaseDrawer';

type Case = Schemas['CaseDto'];
type CaseStatus = 'Draft' | 'Received' | 'In_Progress' | 'Waiting_Info' | 'Pending_Approval' | 'Resolved' | 'Closed';
const required = [{ required: true, message: vi.common.required }];
export const classificationOptions = Object.entries(vi.cs.classifications).map(([value, label]) => ({ value, label }));

/** Loại / ưu tiên / phân loại bảo mật – loại và ưu tiên theo danh mục cấu hình máy chủ (FR-CASE-001). */
export function CaseClassFields() {
  return (
    <>
      <Form.Item name="type" label={vi.cs.type} rules={required} extra={vi.cs.configuredHint}><Input /></Form.Item>
      <Form.Item name="priority" label={vi.cs.priority} rules={required}><Input /></Form.Item>
      <Form.Item name="classification" label={vi.cs.classification}><Select allowClear options={classificationOptions} /></Form.Item>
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
  const [mine, setMine] = useState(false);
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  useEffect(() => { if (openId) { setViewing(openId); clearOpen(); } /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [openId]);
  const q = useQuery({
    queryKey: ['case', 'list', list.query, status, mine],
    queryFn: () => unwrap(api.GET('/api/v1/Case', { params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(mine ? { Mine: true } : {}) } } })),
  });
  return (
    <Card title={vi.cs.cases}>
      <ListToolbar
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        onCreate={canAny([P.caseFile.create, P.caseFile.receive]) ? () => setCreating(true) : undefined}
        filters={(
          <>
            <Select allowClear placeholder={vi.common.status} style={{ width: 170 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
              options={statusOptions(['Draft', 'Received', 'In_Progress', 'Waiting_Info', 'Pending_Approval', 'Resolved', 'Closed'])} />
            <Checkbox checked={mine} onChange={(e) => { setMine(e.target.checked); list.resetPage(); }}>{vi.cs.mine}</Checkbox>
          </>
        )}
      />
      <Table<Case> rowKey="id" loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)}
        columns={[
          { title: vi.cs.number, dataIndex: 'number', width: 150 },
          { title: vi.cs.type, dataIndex: 'type', width: 120 },
          { title: vi.cs.priority, dataIndex: 'priority', width: 100 },
          { title: vi.crm.customers, dataIndex: 'customerId', render: (id: string | null) => (id ? customers.name(id) : 'Nội bộ') },
          { title: vi.cs.owner, dataIndex: 'ownerUserId', render: (id: string | null) => users.name(id) },
          { title: vi.cs.classification, dataIndex: 'classification', width: 100, render: (c: string) => vi.cs.classifications[c] ?? c },
          { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          { title: 'Tạo lúc', dataIndex: 'createdAt', width: 140, render: formatDateTime },
          { title: '', width: 90, render: (_, c) => <Button size="small" onClick={() => setViewing(c.id)}>{vi.common.detail}</Button> },
        ]} />
      <FormModal<Schemas['CreateCaseRequest']>
        open={creating}
        width={680}
        title={`${vi.common.create} ${vi.cs.cases.toLowerCase()}`}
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
          <Form.Item name="customerId" label={vi.cs.customer}><Select allowClear showSearch filterOption={filterOption} options={customers.options} /></Form.Item>
        )}
        <CaseClassFields />
        <Form.Item name="content" label={vi.cs.content} rules={required}><Input.TextArea rows={4} /></Form.Item>
      </FormModal>
      <CaseDrawer caseId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}
