import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Checkbox, DatePicker, Form, Modal, Select, Space, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, toDateOnly } from '@/shared/dates';
import { filterOption, useDepartmentOptions, usePositionOptions } from '@/shared/lookups';
import { onValid } from '@/shared/forms';
import { useApiMutation } from '@/shared/useApiMutation';
import { ClientTable } from '@/shared/ClientTable';

type Employee = Schemas['EmployeeDto'];
type Assignment = Schemas['EmployeeAssignmentDto'];

interface AddValues {
  departmentId: string;
  positionId: string;
  isPrimary: boolean;
  effectiveFrom: Dayjs;
  effectiveTo: Dayjs | null;
}

/** FR-HR-002: phân công công tác (phòng ban + chức danh, có hiệu lực theo ngày). */
export function AssignmentsPanel({ employee }: { employee: Employee }) {
  const { can } = useAuth();
  const canManage = can(P.assignment.manage);
  const departments = useDepartmentOptions();
  const positions = usePositionOptions();
  const [adding, setAdding] = useState(false);
  const [ending, setEnding] = useState<Assignment | null>(null);
  const [addForm] = Form.useForm<AddValues>();
  const [endForm] = Form.useForm<{ effectiveTo: Dayjs }>();

  const q = useQuery({
    queryKey: ['employee', 'assignments', employee?.id],
    queryFn: () => unwrap(api.GET('/api/v1/Employee/{id}/Assignments', { params: { path: { id: employee.id } } })),
  });

  const add = useApiMutation(
    (v: AddValues) =>
      unwrap(
        api.POST('/api/v1/Employee/{id}/Assignments', {
          params: { path: { id: employee.id } },
          body: {
            departmentId: v.departmentId,
            positionId: v.positionId,
            isPrimary: v.isPrimary,
            effectiveFrom: toDateOnly(v.effectiveFrom) ?? '',
            effectiveTo: toDateOnly(v.effectiveTo),
          },
        }),
      ),
    { invalidate: [['employee', 'assignments']], onSuccess: () => setAdding(false) },
  );

  const end = useApiMutation(
    (v: { a: Assignment; effectiveTo: string }) =>
      unwrap(
        api.POST('/api/v1/Employee/{id}/Assignments/{assignmentId}/End', {
          params: { path: { id: v.a.employeeId, assignmentId: v.a.id } },
          body: { effectiveTo: v.effectiveTo },
          headers: ifMatch(v.a.rowVersion),
        }),
      ),
    { invalidate: [['employee', 'assignments']], onSuccess: () => setEnding(null) },
  );

  return (
    <>
      {canManage && (
        <Button type="primary" style={{ marginBottom: 12 }} onClick={() => setAdding(true)}>
          {vi.employee.addAssignment}
        </Button>
      )}
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 16 }} />}
      <ClientTable<Assignment>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: vi.employee.department, dataIndex: 'departmentId', render: (id: string) => departments.name(id) },
          { title: vi.employee.position, dataIndex: 'positionId', render: (id: string) => positions.name(id) },
          { title: vi.employee.isPrimary, dataIndex: 'isPrimary', width: 80, render: (v: boolean) => (v ? <Tag color="blue">{vi.employee.isPrimary}</Tag> : null) },
          { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 110, render: formatDate },
          { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', width: 110, render: formatDate },
          {
            title: vi.common.actions,
            width: 120,
            render: (_, a) =>
              canManage &&
              !a.effectiveTo && (
                <Button size="small" onClick={() => setEnding(a)}>
                  {vi.common.end}
                </Button>
              ),
          },
        ]}
      />

      <Modal
        open={adding}
        title={vi.employee.addAssignment}
        onCancel={() => setAdding(false)}
        okButtonProps={{ loading: add.isPending }}
        destroyOnHidden
        afterOpenChange={(open) => open && addForm.setFieldsValue({ isPrimary: (q.data ?? []).length === 0, effectiveFrom: dayjs() })}
        onOk={onValid(addForm, (v) => add.mutate(v))}
      >
        <Form form={addForm} layout="vertical" preserve={false}>
          <DepartmentPositionFields departmentOptions={departments.options} />

          <Form.Item name="isPrimary" valuePropName="checked">
            <Checkbox>{vi.employee.isPrimary}</Checkbox>
          </Form.Item>
          <Space>
            <Form.Item name="effectiveFrom" label={vi.common.effectiveFrom} rules={[{ required: true, message: vi.common.required }]}>
              <DatePicker format="DD/MM/YYYY" />
            </Form.Item>
            <Form.Item name="effectiveTo" label={vi.common.effectiveTo}>
              <DatePicker format="DD/MM/YYYY" />
            </Form.Item>
          </Space>
        </Form>
      </Modal>

      <Modal
        open={ending !== null}
        title={vi.employee.endAssignment}
        onCancel={() => setEnding(null)}
        okButtonProps={{ loading: end.isPending }}
        destroyOnHidden
        afterOpenChange={(open) => open && endForm.setFieldsValue({ effectiveTo: dayjs() })}
        onOk={onValid(endForm, (v) => {
          if (ending) end.mutate({ a: ending, effectiveTo: toDateOnly(v.effectiveTo) ?? '' });
        })}
      >
        <Form form={endForm} layout="vertical" preserve={false}>
          <Form.Item name="effectiveTo" label={vi.employee.endDate} rules={[{ required: true, message: vi.common.required }]}>
            <DatePicker format="DD/MM/YYYY" />
          </Form.Item>
        </Form>
      </Modal>
    </>
  );
}

/** Phòng ban → chức danh của phòng ban đó (theo dõi giá trị trong chính Form để không cảnh báo form chưa gắn). */
function DepartmentPositionFields({ departmentOptions }: { departmentOptions: { value: string; label: string }[] }) {
  const form = Form.useFormInstance<AddValues>();
  const departmentId = Form.useWatch('departmentId', form);
  const positions = usePositionOptions(departmentId);
  return (
    <>
      <Form.Item name="departmentId" label={vi.employee.department} rules={[{ required: true, message: vi.common.required }]}>
        <Select showSearch filterOption={filterOption} options={departmentOptions} onChange={() => form.setFieldValue('positionId', undefined)} />
      </Form.Item>
      <Form.Item name="positionId" label={vi.employee.position} rules={[{ required: true, message: vi.common.required }]}>
        <Select showSearch filterOption={filterOption} options={positions.options} disabled={!departmentId} />
      </Form.Item>
    </>
  );
}