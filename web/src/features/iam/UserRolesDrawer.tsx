import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Checkbox, DatePicker, Drawer, Form, Modal, Select, Space, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDateTime, toIsoOffset } from '@/shared/dates';
import { filterOption, useDepartmentOptions, useRoleOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { onValid } from '@/shared/forms';
import { useApiMutation } from '@/shared/useApiMutation';
import { EffectivePermissionsDrawer } from './EffectivePermissionsDrawer';
import { ClientTable } from '@/shared/ClientTable';
import { tx } from '@/i18n';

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
      title={user ? `${tx.user.roles} · ${user.loginName}` : ''}
      extra={
        <Space>
          <Button onClick={() => setEffectiveOpen(true)}>{tx.role.effective}</Button>
          {canAssign && (
            <Button type="primary" onClick={() => setAssigning(true)}>
              {tx.user.assignRole}
            </Button>
          )}
        </Space>
      }
    >
      <Space style={{ marginBottom: 12 }}>
        <Checkbox checked={includeEnded} onChange={(e) => setIncludeEnded(e.target.checked)}>
          {tx.user.includeEnded}
        </Checkbox>
      </Space>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 16 }} />}
      <ClientTable<UserRole>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        columns={[
          { title: tx.user.role, dataIndex: 'roleCode' },
          { title: tx.user.scopeType, dataIndex: 'scopeType', render: (s: string) => tx.user.scopeTypes[s] ?? s },
          {
            title: tx.user.scopeId,
            dataIndex: 'scopeId',
            render: (id: string | null, r) => (r.scopeType === 'Department' ? departments.name(id) : id ? id.slice(0, 8) : ''),
          },
          { title: tx.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 140, render: formatDateTime },
          { title: tx.common.effectiveTo, dataIndex: 'effectiveTo', width: 140, render: formatDateTime },
          {
            title: tx.common.status,
            dataIndex: 'isEffective',
            width: 120,
            render: (v: boolean) => (v ? <Tag color="green">{tx.user.effective}</Tag> : <Tag>{tx.common.end}</Tag>),
          },
          {
            title: tx.common.actions,
            width: 110,
            render: (_, r) =>
              canAssign &&
              r.isEffective && (
                <ConfirmButton title={`${tx.common.end} ${r.roleCode}?`} danger onConfirm={() => end.mutate(r)}>
                  {tx.common.end}
                </ConfirmButton>
              ),
          },
        ]}
      />

      <Modal
        open={assigning}
        title={tx.user.assignRole}
        onCancel={() => setAssigning(false)}
        okButtonProps={{ loading: assign.isPending }}
        destroyOnHidden
        afterOpenChange={(open) => open && form.setFieldsValue({ scopeType: 'Company', effectiveFrom: dayjs() })}
        onOk={onValid(form, (v) => assign.mutate(v))}
      >
        <Form form={form} layout="vertical" preserve={false}>
          <Form.Item name="roleId" label={tx.user.role} rules={[{ required: true, message: tx.common.required }]}>
            <Select showSearch filterOption={filterOption} options={roles.options} />
          </Form.Item>
          <Form.Item name="scopeType" label={tx.user.scopeType} rules={[{ required: true, message: tx.common.required }]}>
            <Select options={SCOPES.map((s) => ({ value: s, label: tx.user.scopeTypes[s] }))} />
          </Form.Item>
          <Form.Item noStyle shouldUpdate={(a: AssignValues, b: AssignValues) => a.scopeType !== b.scopeType}>
            {({ getFieldValue }) =>
              getFieldValue('scopeType') === 'Department' && (
                <Form.Item name="scopeId" label={tx.user.scopeId} rules={[{ required: true, message: tx.common.required }]}>
                  <Select showSearch filterOption={filterOption} options={departments.options} />
                </Form.Item>
              )
            }
          </Form.Item>
          <Space>
            <Form.Item name="effectiveFrom" label={tx.common.effectiveFrom}>
              <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" />
            </Form.Item>
            <Form.Item name="effectiveTo" label={tx.common.effectiveTo}>
              <DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" />
            </Form.Item>
          </Space>
        </Form>
      </Modal>
      <EffectivePermissionsDrawer user={effectiveOpen ? user : null} onClose={() => setEffectiveOpen(false)} />
    </Drawer>
  );
}
