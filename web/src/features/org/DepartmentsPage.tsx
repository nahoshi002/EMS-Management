import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, Col, DatePicker, Form, Input, Row, Select, Space, Table, Tabs, Tree, type TreeDataNode } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, fromDateOnly, toDateOnly } from '@/shared/dates';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { filterOption, useBranchOptions, useDepartmentOptions, useEmployeeOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, useOpenParam } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { EmployeeSelect } from '@/shared/pickers';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { tx } from '@/i18n';
import { ChangePlanList, ChangePlanModal } from './OrgChangePlans';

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
  const list = useListState();
  const [status, setStatus] = useState<DeptStatus>();
  const [branchId, setBranchId] = useState<string>();
  const [editing, setEditing] = useState<Department | null | undefined>(undefined);
  const [includeInactive, setIncludeInactive] = useState(false);
  const [planFor, setPlanFor] = useState<Department | null>(null);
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
    { invalidate: [['department'], ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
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
              placeholder={tx.common.status}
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
              placeholder={tx.department.branch}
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
          { title: tx.common.code, dataIndex: 'code', width: 120 },
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.department.branch, dataIndex: 'branchId', render: (id: string | null) => branches.name(id) },
          { title: tx.department.parent, dataIndex: 'parentDepartmentId', render: (id: string | null) => departments.name(id) },
          { title: tx.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 120, render: formatDate },
          { title: tx.common.effectiveTo, dataIndex: 'effectiveTo', width: 120, render: formatDate },
          { title: tx.common.status, dataIndex: 'status', width: 170, render: (s: string, d) => <><StatusTag status={s} />{s === 'Draft' && <WorkflowProgressButton resourceType="Department" resourceId={d.id} />}</> },
          {
            title: tx.common.actions,
            width: 260,
            render: (_, d) => (
              <Space wrap>
                {can(P.department.update) && (
                  <Button size="small" onClick={() => setEditing(d)}>
                    {tx.common.edit}
                  </Button>
                )}
                {d.status === 'Draft' && can(P.department.submit) && (
                  <SubmitButton resourceType="Department" onConfirm={() => submit.mutate(d)} />
                )}
                {/* C4: đơn vị đang hoạt động chỉ đổi cấp trên/tên/ngừng qua phương án thay đổi có duyệt. */}
                {d.status === 'Active' && can(P.department.update) && (
                  <Button size="small" onClick={() => setPlanFor(d)}>
                    {tx.department.changePlan}
                  </Button>
                )}
                {d.status === 'Inactive' && can(P.department.update) && (
                  <ConfirmButton title={`${tx.common.activate} ${d.code}?`} onConfirm={() => toggle.mutate(d)}>
                    {tx.common.activate}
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
          {tx.department.includeInactive}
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
        !tree.isFetching && <Alert type="info" message={tx.common.empty} />
      )}
    </>
  );

  return (
    <Card title={tx.department.title}>
      <Tabs
        items={[
          { key: 'list', label: tx.department.list, children: listView },
          { key: 'tree', label: tx.department.tree, children: treeView },
          { key: 'plans', label: tx.department.changePlans, children: <ChangePlanList /> },
        ]}
      />
      <ChangePlanModal department={planFor} onClose={() => setPlanFor(null)} />
      <EntityFormModal<Department, Values>
        open={editing !== undefined}
        title={editing ? `${tx.common.edit} ${editing.code}` : `${tx.common.create} ${tx.department.title.toLowerCase()}`}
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
          { name: 'code', label: tx.common.code },
          { name: 'name', label: tx.common.name },
          { name: 'branchId', label: tx.department.branch, format: (v) => branches.name(v as string | null) || '—' },
          { name: 'parentDepartmentId', label: tx.department.parent, format: (v) => departments.name(v as string | null) || '—' },
          { name: 'effectiveFrom', label: tx.common.effectiveFrom },
          { name: 'effectiveTo', label: tx.common.effectiveTo },
          { name: 'managerEmployeeId', label: tx.department.manager, format: (v) => employees.name(v as string | null) || '—' },
        ]}
        invalidate={[['department']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Row gutter={12}>
              <Col span={8}>
                <Form.Item name="code" label={tx.common.code} rules={[{ required: true, message: tx.common.required }, { max: 50 }]}>
                  <Input />
                </Form.Item>
              </Col>
              <Col span={16}>
                <Form.Item name="name" label={tx.common.name} rules={[{ required: true, message: tx.common.required }, { max: 255 }]}>
                  <Input />
                </Form.Item>
              </Col>
            </Row>
            <Form.Item name="branchId" label={tx.department.branch}>
              <Select allowClear showSearch filterOption={filterOption} options={branches.options} />
            </Form.Item>
            <Form.Item name="parentDepartmentId" label={tx.department.parent}>
              <Select
                allowClear
                showSearch
                filterOption={filterOption}
                options={departments.options.filter((o) => o.value !== editing?.id)}
              />
            </Form.Item>
            <Row gutter={12}>
              <Col span={12}>
                <Form.Item name="effectiveFrom" label={tx.common.effectiveFrom} rules={[{ required: true, message: tx.common.required }]}>
                  <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
                </Form.Item>
              </Col>
              <Col span={12}>
                <Form.Item name="effectiveTo" label={tx.common.effectiveTo}>
                  <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
                </Form.Item>
              </Col>
            </Row>
            <Form.Item name="managerEmployeeId" label={tx.department.manager} extra={canPickManager ? undefined : tx.department.managerHint}>
              <EmployeeSelect disabled={!canPickManager} />
            </Form.Item>
          </>
        )}
      </EntityFormModal>
    </Card>
  );
}
