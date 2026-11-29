import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Checkbox, DatePicker, Drawer, Form, Modal, Select, Space, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDateTime, toIsoOffset } from '@/shared/dates';
import { filterOption, useDepartmentOptions, useRoleOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { onValid } from '@/shared/forms';
import { useApiMutation } from '@/shared/useApiMutation';
import { EffectivePermissionsDrawer } from './EffectivePermissionsDrawer';
import { ClientTable } from '@/shared/ClientTable';

type User = Schemas['UserDto'];
type UserRole = Schemas['UserRoleDto'];

/** Giá trị RoleScopeType phía API. */
// KT-01 (chốt 2026-11-22): ẩn "Hồ sơ được giao" (Assigned_Record) – form chưa có ô chọn hồ sơ; vai trò cũ vẫn hiển thị đúng nhãn.
const SCOPES = ['Company', 'Department', 'Self'] as const;

interface AssignValues {
  roleId: string;
  scopeType: (typeof SCOPES)[number];
  scopeId: string | null;
  effectiveFrom: Dayjs | null;
  effectiveTo: Dayjs | null;
}

/** FR-IAM-002/003: vai trò của tài khoản theo phạm vi và thời hạn hiệu lực. */
export function UserRolesDrawer({ user, onClose }: { user: User | null; onClose: () => void }) {
  const { can } = useAuth();
  const canAssign = can(P.userRole.assign);
  const roles = useRoleOptions();
  const departments = useDepartmentOptions();
  const [includeEnded, setIncludeEnded] = useState(false);
  const [assigning, setAssigning] = useState(false);
  const [effectiveOpen, setEffectiveOpen] = useState(false);
  const [form] = Form.useForm<AssignValues>();

  const q = useQuery({
    queryKey: ['user', 'roles', user?.id, includeEnded],
    queryFn: () =>
      unwrap(api.GET('/api/v1/User/{id}/Roles', { params: { path: { id: user!.id }, query: { Include_Ended: includeEnded } } })),
    enabled: user !== null,
  });

  const assign = useApiMutation(
    (v: AssignValues) =>
      unwrap(
        api.POST('/api/v1/User/{id}/Roles', {
          params: { path: { id: user!.id } },
          body: {
            roleId: v.roleId,
            scopeType: v.scopeType,
            scopeId: v.scopeType === 'Department' ? v.scopeId : null,
            effectiveFrom: toIsoOffset(v.effectiveFrom),
            effectiveTo: toIsoOffset(v.effectiveTo),
          },
        }),
      ),
    { invalidate: [['user', 'roles']], onSuccess: () => setAssigning(false) },
  );

  const end = useApiMutation(
    (r: UserRole) =>
      unwrap(
        api.POST('/api/v1/User/{id}/Roles/{userRoleId}/End', {
          params: { path: { id: r.userId, userRoleId: r.id } },
          headers: ifMatch(r.rowVersion),
        }),
      ),
    { invalidate: [['user', 'roles']] },
  );

  return (
    <Drawer
      open={user !== null}
      onClose={onClose}
      width={860}
      title={user ? `${vi.user.roles} · ${user.loginName}` : ''}
      extra={
        <Space>
          <Button onClick={() => setEffectiveOpen(true)}>{vi.role.effective}</Button>
          {canAssign && (
            <Button type="primary" onClick={() => setAssigning(true)}>
              {vi.user.assignRole}
            </Button>
          )}
        </Space>
      }
    >
      <Space style={{ marginBottom: 12 }}>
        <Checkbox checked={includeEnded} onChange={(e) => setIncludeEnded(e.target.checked)}>
          {vi.user.includeEnded}
        </Checkbox>
      </Space>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 16 }} />}
      <ClientTable<UserRole>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: vi.user.role, dataIndex: 'roleCode' },
          { title: vi.user.scopeType, dataIndex: 'scopeType', render: (s: string) => vi.user.scopeTypes[s] ?? s },
          {
            title: vi.user.scopeId,
            dataIndex: 'scopeId',
            render: (id: string | null, r) => (r.scopeType === 'Department' ? departments.name(id) : id ? id.slice(0, 8) : ''),
          },
          { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 140, render: formatDateTime },
          { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', width: 140, render: formatDateTime },
          {
            title: vi.common.status,
            dataIndex: 'isEffective',
            width: 120,
            render: (v: boolean) => (v ? <Tag color="green">{vi.user.effective}</Tag> : <Tag>{vi.common.end}</Tag>),
          },
          {
            title: vi.common.actions,
            width: 110,
            render: (_, r) =>
              canAssign &&
              r.isEffective && (
                <ConfirmButton title={`${vi.common.end} ${r.roleCode}?`} danger onConfirm={() => end.mutate(r)}>
                  {vi.common.end}
                </ConfirmButton>
              ),
          },
        ]}
      />

      <Modal
        open={assigning}
        title={vi.user.assignRole}
        onCancel={() => setAssigning(false)}
        okButtonProps={{ loading: assign.isPending }}
        destroyOnHidden
        afterOpenChange={(open) => open && form.setFieldsValue({ scopeType: 'Company', effectiveFrom: dayjs() })}
        onOk={onValid(form, (v) => assign.mutate(v))}
      >
        <Form form={form} layout="vertical" preserve={false}>
          <Form.Item name="roleId" label={vi.user.role} rules={[{ required: true, message: vi.common.required }]}>
            <Select showSearch filterOption={filterOption} options={roles.options} />
          </Form.Item>
          <Form.Item name="scopeType" label={vi.user.scopeType} rules={[{ required: true, message: vi.common.required }]}>
            <Select options={SCOPES.map((s) => ({ value: s, label: vi.user.scopeTypes[s] }))} />
          </Form.Item>
          <Form.Item noStyle shouldUpdate={(a: AssignValues, b: AssignValues) => a.scopeType !== b.scopeType}>
            {({ getFieldValue }) =>
              getFieldValue('scopeType') === 'Department' && (
                <Form.Item name="scopeId" label={vi.user.scopeId} rules={[{ required: true, message: vi.common.required }]}>
                  <Select showSearch filterOption={filterOption} options={departments.options} />
                </Form.Item>
              )
            }
          </Form.Item>
          <Space>
            <Form.Item name="effectiveFrom" label={vi.common.effectiveFrom}>
              <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" />
            </Form.Item>
            <Form.Item name="effectiveTo" label={vi.common.effectiveTo}>
              <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" />
            </Form.Item>
          </Space>
        </Form>
      </Modal>
      <EffectivePermissionsDrawer user={effectiveOpen ? user : null} onClose={() => setEffectiveOpen(false)} />
    </Drawer>
  );
}
