import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, Col, DatePicker, Form, Input, Row, Select, Space, Table, Tabs, Tree, type TreeDataNode } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDate, fromDateOnly, toDateOnly } from '@/shared/dates';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { filterOption, useBranchOptions, useDepartmentOptions, useEmployeeOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, useOpenParam } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { EmployeeSelect } from '@/shared/pickers';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { useApprovalPolicy } from '@/shared/approvalPolicy';

type Department = Schemas['DepartmentDto'];
type TreeNode = Schemas['DepartmentTreeNode'];
type DeptStatus = 'Active' | 'Inactive' | 'Draft';

interface Values {
  code: string;
  name: string;
  branchId: string | null;
  parentDepartmentId: string | null;
  effectiveFrom: Dayjs | null;
  effectiveTo: Dayjs | null;
  managerEmployeeId: string | null;
}

const toRequest = (v: Values): Schemas['SaveDepartmentRequest'] => ({
  code: v.code,
  name: v.name,
  branchId: v.branchId ?? null,
  parentDepartmentId: v.parentDepartmentId ?? null,
  effectiveFrom: toDateOnly(v.effectiveFrom) ?? '',
  effectiveTo: toDateOnly(v.effectiveTo),
  managerEmployeeId: v.managerEmployeeId ?? null,
});

function toTreeData(nodes: TreeNode[]): TreeDataNode[] {
  return nodes.map((n) => ({
    key: n.id,
    title: (
      <Space size={6}>
        <span>
          {n.code} · {n.name}
        </span>
        <StatusTag status={n.status} />
      </Space>
    ),
    children: toTreeData(n.children),
  }));
}

/** FR-ORG-002/003: danh sách + sơ đồ phòng ban; phương án (Draft) trình duyệt qua SYS Workflow. */
export function DepartmentsPage() {
  const { can } = useAuth();
  const approval = useApprovalPolicy('Department'); // ADR-0010: tắt duyệt → nút "Xác nhận"
  const list = useListState();
  const [status, setStatus] = useState<DeptStatus>();
  const [branchId, setBranchId] = useState<string>();
  const [editing, setEditing] = useState<Department | null | undefined>(undefined);
  const [includeInactive, setIncludeInactive] = useState(false);
  const [openId, clearOpen] = useOpenParam();
  const branches = useBranchOptions();
  const departments = useDepartmentOptions();
  const employees = useEmployeeOptions();
  const canPickManager = can(P.employee.read);

  const q = useQuery({
    queryKey: ['department', 'list', list.query, status, branchId],
    queryFn: () =>
      unwrap(
        api.GET('/api/v1/Department', {
          params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(branchId ? { Branch_ID: branchId } : {}) } },
        }),
      ),
  });

  const tree = useQuery({
    queryKey: ['department', 'tree', includeInactive],
    queryFn: () => unwrap(api.GET('/api/v1/Department/Tree', { params: { query: { Include_Inactive: includeInactive } } })),
  });

  useEffect(() => {
    if (!openId) return;
    void unwrap(api.GET('/api/v1/Department/{id}', { params: { path: { id: openId } } }))
      .then((d) => setEditing(d))
      .finally(clearOpen);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const toggle = useApiMutation(
    (d: Department) =>
      d.status === 'Active'
        ? unwrap(api.POST('/api/v1/Department/{id}/Deactivate', { params: { path: { id: d.id } }, headers: ifMatch(d.rowVersion) }))
        : unwrap(api.POST('/api/v1/Department/{id}/Activate', { params: { path: { id: d.id } }, headers: ifMatch(d.rowVersion) })),
    { invalidate: [['department']] },
  );

  const submit = useApiMutation(
    (d: Department) => unwrap(api.POST('/api/v1/Department/{id}/Submit', { params: { path: { id: d.id } } })),
    { invalidate: [['department'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );

  const listView = (
    <>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        onCreate={can(P.department.create) ? () => setEditing(null) : undefined}
        exportType="Department"
        exportParams={{ ...list.query, Status: status, Branch_ID: branchId }}
        filters={
          <>
            <Select
              allowClear
              placeholder={vi.common.status}
              style={{ width: 170 }}
              options={statusOptions(['Draft', 'Active', 'Inactive'])}
              value={status}
              onChange={(v) => {
                setStatus(v);
                list.resetPage();
              }}
            />
            <Select
              allowClear
              showSearch
              filterOption={filterOption}
              placeholder={vi.department.branch}
              style={{ width: 220 }}
              options={branches.options}
              value={branchId}
              onChange={(v) => {
                setBranchId(v);
                list.resetPage();
              }}
            />
          </>
        }
      />
      <Table<Department>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        scroll={{ x: 900 }}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 120 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.department.branch, dataIndex: 'branchId', render: (id: string | null) => branches.name(id) },
          { title: vi.department.parent, dataIndex: 'parentDepartmentId', render: (id: string | null) => departments.name(id) },
          { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 120, render: formatDate },
          { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', width: 120, render: formatDate },
          { title: vi.common.status, dataIndex: 'status', width: 170, render: (s: string, d) => <><StatusTag status={s} />{s === 'Draft' && <WorkflowProgressButton resourceType="Department" resourceId={d.id} />}</> },
          {
            title: vi.common.actions,
            width: 260,
            render: (_, d) => (
              <Space wrap>
                {can(P.department.update) && (
                  <Button size="small" onClick={() => setEditing(d)}>
                    {vi.common.edit}
                  </Button>
                )}
                {d.status === 'Draft' && can(P.department.submit) && (
                  <ConfirmButton title={approval.approvalEnabled ? vi.common.submitConfirm : vi.approvalMode.confirmHint} onConfirm={() => submit.mutate(d)}>
                    {approval.approvalEnabled ? vi.common.submit : vi.approvalMode.confirm}
                  </ConfirmButton>
                )}
                {d.status !== 'Draft' && can(P.department.update) && (
                  <ConfirmButton
                    title={`${d.status === 'Active' ? vi.common.deactivate : vi.common.activate} ${d.code}?`}
                    danger={d.status === 'Active'}
                    onConfirm={() => toggle.mutate(d)}
                  >
                    {d.status === 'Active' ? vi.common.deactivate : vi.common.activate}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ], q.data)}
      />
    </>
  );

  const treeView = (
    <>
      <Space style={{ marginBottom: 16 }}>
        <Checkbox checked={includeInactive} onChange={(e) => setIncludeInactive(e.target.checked)}>
          {vi.department.includeInactive}
        </Checkbox>
      </Space>
      {tree.data && tree.data.length > 0 ? (
        <Tree showLine defaultExpandAll treeData={toTreeData(tree.data)} onSelect={(keys) => {
          const id = keys[0] as string | undefined;
          if (id && can(P.department.update)) {
            void unwrap(api.GET('/api/v1/Department/{id}', { params: { path: { id } } })).then(setEditing);
          }
        }} />
      ) : (
        !tree.isFetching && <Alert type="info" message={vi.common.empty} />
      )}
    </>
  );

  return (
    <Card title={vi.department.title}>
      <Tabs
        items={[
          { key: 'list', label: vi.department.list, children: listView },
          { key: 'tree', label: vi.department.tree, children: treeView },
        ]}
      />
      <EntityFormModal<Department, Values>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.department.title.toLowerCase()}`}
        entity={editing}
        defaults={{ effectiveFrom: null }}
        toValues={(d) => ({
          code: d.code,
          name: d.name,
          branchId: d.branchId,
          parentDepartmentId: d.parentDepartmentId,
          effectiveFrom: fromDateOnly(d.effectiveFrom),
          effectiveTo: fromDateOnly(d.effectiveTo),
          managerEmployeeId: d.managerEmployeeId,
        })}
        create={(v) => unwrap(api.POST('/api/v1/Department', { body: toRequest(v) }))}
        update={(d, v, rv) =>
          unwrap(api.PATCH('/api/v1/Department/{id}', { params: { path: { id: d.id } }, body: toRequest(v), headers: ifMatch(rv) }))
        }
        reload={(id) => unwrap(api.GET('/api/v1/Department/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'code', label: vi.common.code },
          { name: 'name', label: vi.common.name },
          { name: 'branchId', label: vi.department.branch, format: (v) => branches.name(v as string | null) || '—' },
          { name: 'parentDepartmentId', label: vi.department.parent, format: (v) => departments.name(v as string | null) || '—' },
          { name: 'effectiveFrom', label: vi.common.effectiveFrom },
          { name: 'effectiveTo', label: vi.common.effectiveTo },
          { name: 'managerEmployeeId', label: vi.department.manager, format: (v) => employees.name(v as string | null) || '—' },
        ]}
        invalidate={[['department']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Row gutter={12}>
              <Col span={8}>
                <Form.Item name="code" label={vi.common.code} rules={[{ required: true, message: vi.common.required }, { max: 50 }]}>
                  <Input />
                </Form.Item>
              </Col>
              <Col span={16}>
                <Form.Item name="name" label={vi.common.name} rules={[{ required: true, message: vi.common.required }, { max: 255 }]}>
                  <Input />
                </Form.Item>
              </Col>
            </Row>
            <Form.Item name="branchId" label={vi.department.branch}>
              <Select allowClear showSearch filterOption={filterOption} options={branches.options} />
            </Form.Item>
            <Form.Item name="parentDepartmentId" label={vi.department.parent}>
              <Select
                allowClear
                showSearch
                filterOption={filterOption}
                options={departments.options.filter((o) => o.value !== editing?.id)}
              />
            </Form.Item>
            <Row gutter={12}>
              <Col span={12}>
                <Form.Item name="effectiveFrom" label={vi.common.effectiveFrom} rules={[{ required: true, message: vi.common.required }]}>
                  <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
                </Form.Item>
              </Col>
              <Col span={12}>
                <Form.Item name="effectiveTo" label={vi.common.effectiveTo}>
                  <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
                </Form.Item>
              </Col>
            </Row>
            <Form.Item name="managerEmployeeId" label={vi.department.manager} extra={canPickManager ? undefined : vi.department.managerHint}>
              <EmployeeSelect disabled={!canPickManager} />
            </Form.Item>
          </>
        )}
      </EntityFormModal>
    </Card>
  );
}
