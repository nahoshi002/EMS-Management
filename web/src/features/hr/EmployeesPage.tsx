import { useQuery } from '@tanstack/react-query';
import { Button, Card, Col, DatePicker, Form, Input, Row, Select, Space, Table } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDate, fromDateOnly, toDateOnly } from '@/shared/dates';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { filterOption, useDepartmentOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, useOpenParam } from '@/shared/PageParts';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { EmployeeDrawer, type EmployeeTab } from './EmployeeDrawer';
import { WorkflowProgressButton } from '@/shared/WorkflowProgress';
import { useApprovalPolicy } from '@/shared/approvalPolicy';

type Employee = Schemas['EmployeeDto'];

interface Values {
  code: string;
  name: string;
  birthDate: Dayjs | null;
  email: string | null;
  phone: string | null;
  identityNumber: string | null;
  hireDate: Dayjs | null;
}

/** FR-HR-001/002: hồ sơ nhân viên; hồ sơ nháp trình phát hành qua SYS Workflow (API-HR-05). */
export function EmployeesPage() {
  const { can } = useAuth();
  const approval = useApprovalPolicy('Employee'); // ADR-0010: tắt duyệt → nút "Xác nhận"
  const list = useListState();
  const url = useUrlFilters();
  const [status, setStatus] = useState<'Draft' | 'Active' | 'Inactive' | undefined>(() => url.get('Status') as 'Draft' | 'Active' | 'Inactive' | undefined);
  const [departmentId, setDepartmentId] = useState<string>();
  const [contractDays, setContractDays] = useState(() => (url.get('Contract_Expiring_Days') ? Number(url.get('Contract_Expiring_Days')) : undefined));
  const [editing, setEditing] = useState<Employee | null | undefined>(undefined);
  const [profile, setProfile] = useState<{ employee: Employee; tab?: EmployeeTab } | null>(null);
  const [openId, clearOpen] = useOpenParam();
  const [params, setParams] = useSearchParams();
  const departments = useDepartmentOptions();
  const canIdentity = can(P.employee.identity);

  const toRequest = (v: Values): Schemas['SaveEmployeeRequest'] => ({
    code: v.code,
    name: v.name,
    birthDate: toDateOnly(v.birthDate),
    email: v.email || null,
    phone: v.phone || null,
    // Không có quyền HR.Employee.Identity thì không gửi số định danh (API trả lỗi nếu gửi – FR-IAM-005).
    identityNumber: canIdentity ? v.identityNumber || null : null,
    hireDate: toDateOnly(v.hireDate),
  });

  const q = useQuery({
    queryKey: ['employee', 'list', list.query, status, departmentId, contractDays],
    queryFn: () =>
      unwrap(
        api.GET('/api/v1/Employee', {
          params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(departmentId ? { Department_ID: departmentId } : {}),
            ...(contractDays ? { Contract_Expiring_Days: contractDays } : {}) } },
        }),
      ),
  });

  // Liên kết từ hộp việc duyệt/thông báo: ?contract=<id> hoặc ?decision=<id> → mở hồ sơ nhân viên ở đúng tab.
  useEffect(() => {
    const contractId = params.get('contract');
    const decisionId = params.get('decision');
    if (!contractId && !decisionId) return;
    const load = async () => {
      const employeeId = contractId
        ? (await unwrap(api.GET('/api/v1/Employee_Contract/{id}', { params: { path: { id: contractId } } }))).employeeId
        : (await unwrap(api.GET('/api/v1/Employee_Decision/{id}', { params: { path: { id: decisionId! } } }))).decision.employeeId;
      const employee = await unwrap(api.GET('/api/v1/Employee/{id}', { params: { path: { id: employeeId } } }));
      setProfile({ employee, tab: contractId ? 'contracts' : 'decisions' });
    };
    void load().finally(() => setParams({}, { replace: true }));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [params]);

  useEffect(() => {
    if (!openId) return;
    void unwrap(api.GET('/api/v1/Employee/{id}', { params: { path: { id: openId } } }))
      .then((e) => setEditing(e))
      .finally(clearOpen);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [openId]);

  const toggle = useApiMutation(
    (e: Employee) =>
      e.status === 'Active'
        ? unwrap(api.POST('/api/v1/Employee/{id}/Deactivate', { params: { path: { id: e.id } }, headers: ifMatch(e.rowVersion) }))
        : unwrap(api.POST('/api/v1/Employee/{id}/Activate', { params: { path: { id: e.id } }, headers: ifMatch(e.rowVersion) })),
    { invalidate: [['employee']] },
  );

  const submit = useApiMutation(
    (e: Employee) => unwrap(api.POST('/api/v1/Employee/{id}/Submit', { params: { path: { id: e.id } } })),
    { invalidate: [['employee'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );

  return (
    <Card title={vi.employee.title}>
      <ViewFilterTag view={contractDays ? 'Contract_Expiring' : undefined} onClear={() => { setContractDays(undefined); url.clear('Contract_Expiring_Days'); list.resetPage(); }} />
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        onCreate={can(P.employee.create) ? () => setEditing(null) : undefined}
        exportType="Employee"
        exportParams={{ ...list.query, Status: status, Department_ID: departmentId, Contract_Expiring_Days: contractDays }}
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
              placeholder={vi.employee.department}
              style={{ width: 240 }}
              options={departments.options}
              value={departmentId}
              onChange={(v) => {
                setDepartmentId(v);
                list.resetPage();
              }}
            />
          </>
        }
      />
      <Table<Employee>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        scroll={{ x: 1000 }}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 110 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.employee.birthDate, dataIndex: 'birthDate', width: 110, render: formatDate },
          { title: vi.employee.email, dataIndex: 'email' },
          { title: vi.employee.phone, dataIndex: 'phone', width: 130 },
          { title: vi.employee.hireDate, dataIndex: 'hireDate', width: 120, render: formatDate },
          { title: vi.common.status, dataIndex: 'status', width: 170, render: (s: string, e) => <><StatusTag status={s} />{s === 'Draft' && <WorkflowProgressButton resourceType="Employee" resourceId={e.id} />}</> },
          {
            title: vi.common.actions,
            width: 320,
            render: (_, e) => (
              <Space wrap>
                {can(P.employee.update) && (
                  <Button size="small" onClick={() => setEditing(e)}>
                    {vi.common.edit}
                  </Button>
                )}
                <Button size="small" onClick={() => setProfile({ employee: e })}>
                  {vi.hr.detail}
                </Button>
                {e.status === 'Draft' && can(P.employee.submit) && (
                  <ConfirmButton title={approval.approvalEnabled ? vi.common.submitConfirm : vi.approvalMode.confirmHint} onConfirm={() => submit.mutate(e)}>
                    {approval.approvalEnabled ? vi.common.submit : vi.approvalMode.confirm}
                  </ConfirmButton>
                )}
                {e.status !== 'Draft' && can(P.employee.update) && (
                  <ConfirmButton
                    title={`${e.status === 'Active' ? vi.common.deactivate : vi.common.activate} ${e.code}?`}
                    danger={e.status === 'Active'}
                    onConfirm={() => toggle.mutate(e)}
                  >
                    {e.status === 'Active' ? vi.common.deactivate : vi.common.activate}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ], q.data)}
      />
      <EntityFormModal<Employee, Values>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.employee.title.toLowerCase()}`}
        entity={editing}
        toValues={(e) => ({
          code: e.code,
          name: e.name,
          birthDate: fromDateOnly(e.birthDate),
          email: e.email,
          phone: e.phone,
          identityNumber: e.identityNumber,
          hireDate: fromDateOnly(e.hireDate),
        })}
        create={(v) => unwrap(api.POST('/api/v1/Employee', { body: toRequest(v) }))}
        update={(e, v, rv) =>
          unwrap(api.PATCH('/api/v1/Employee/{id}', { params: { path: { id: e.id } }, body: toRequest(v), headers: ifMatch(rv) }))
        }
        reload={(id) => unwrap(api.GET('/api/v1/Employee/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'code', label: vi.common.code },
          { name: 'name', label: vi.common.name },
          { name: 'birthDate', label: vi.employee.birthDate },
          { name: 'email', label: vi.employee.email },
          { name: 'phone', label: vi.employee.phone },
          ...(canIdentity ? [{ name: 'identityNumber' as const, label: vi.employee.identityNumber }] : []),
          { name: 'hireDate', label: vi.employee.hireDate },
        ]}
        invalidate={[['employee']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Row gutter={12}>
              <Col span={12}>
                <Form.Item name="code" label={vi.common.code} rules={[{ required: true, message: vi.common.required }, { max: 50 }]}>
                  <Input />
                </Form.Item>
              </Col>
              <Col span={12}>
                <Form.Item name="name" label={vi.common.name} rules={[{ required: true, message: vi.common.required }, { max: 255 }]}>
                  <Input />
                </Form.Item>
              </Col>
            </Row>
            <Row gutter={12}>
              <Col span={12}>
                <Form.Item name="birthDate" label={vi.employee.birthDate}>
                  <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
                </Form.Item>
              </Col>
              <Col span={12}>
                <Form.Item name="hireDate" label={vi.employee.hireDate}>
                  <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} />
                </Form.Item>
              </Col>
            </Row>
            <Row gutter={12}>
              <Col span={12}>
                <Form.Item name="email" label={vi.employee.email} rules={[{ type: 'email' }]}>
                  <Input />
                </Form.Item>
              </Col>
              <Col span={12}>
                <Form.Item name="phone" label={vi.employee.phone}>
                  <Input />
                </Form.Item>
              </Col>
            </Row>
            {canIdentity && (
              <Form.Item name="identityNumber" label={vi.employee.identityNumber} rules={[{ max: 50 }]}>
                <Input />
              </Form.Item>
            )}
          </>
        )}
      </EntityFormModal>
      <EmployeeDrawer employee={profile?.employee ?? null} tab={profile?.tab} onClose={() => setProfile(null)} />
    </Card>
  );
}
