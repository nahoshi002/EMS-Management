import { useQuery } from '@tanstack/react-query';
import { Button, Card, Form, Input, Select, Space, Table } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { ConfirmButton, ListToolbar } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { RolePermissionsDrawer } from './RolePermissionsDrawer';

type Role = Schemas['RoleDto'];
type Values = Schemas['SaveRoleRequest'];

/** FR-IAM-002: vai trò và tập quyền của vai trò. */
export function RolesPage() {
  const { can } = useAuth();
  const list = useListState();
  const [status, setStatus] = useState<'Active' | 'Inactive'>();
  const [editing, setEditing] = useState<Role | null | undefined>(undefined);
  const [permissionsOf, setPermissionsOf] = useState<Role | null>(null);

  const q = useQuery({
    queryKey: ['role', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Role', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });

  const toggle = useApiMutation(
    (r: Role) =>
      r.status === 'Active'
        ? unwrap(api.POST('/api/v1/Role/{id}/Deactivate', { params: { path: { id: r.id } }, headers: ifMatch(r.rowVersion) }))
        : unwrap(api.POST('/api/v1/Role/{id}/Activate', { params: { path: { id: r.id } }, headers: ifMatch(r.rowVersion) })),
    { invalidate: [['role']] },
  );

  return (
    <Card title={vi.role.title}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        onCreate={can(P.role.create) ? () => setEditing(null) : undefined}
        exportType="Role"
        exportParams={{ ...list.query, Status: status }}
        filters={
          <Select
            allowClear
            placeholder={vi.common.status}
            style={{ width: 170 }}
            options={statusOptions(['Active', 'Inactive'])}
            value={status}
            onChange={(v) => {
              setStatus(v);
              list.resetPage();
            }}
          />
        }
      />
      <Table<Role>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 180 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions,
            width: 320,
            render: (_, r) => (
              <Space wrap>
                {can(P.role.update) && (
                  <Button size="small" onClick={() => setEditing(r)}>
                    {vi.common.edit}
                  </Button>
                )}
                <Button size="small" onClick={() => setPermissionsOf(r)}>
                  {vi.role.permissions}
                </Button>
                {can(P.role.update) && (
                  <ConfirmButton
                    title={`${r.status === 'Active' ? vi.common.deactivate : vi.common.activate} ${r.code}?`}
                    danger={r.status === 'Active'}
                    onConfirm={() => toggle.mutate(r)}
                  >
                    {r.status === 'Active' ? vi.common.deactivate : vi.common.activate}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ], q.data)}
      />
      <EntityFormModal<Role, Values>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.role.title.toLowerCase()}`}
        entity={editing}
        toValues={(r) => ({ code: r.code, name: r.name })}
        create={(v) => unwrap(api.POST('/api/v1/Role', { body: v }))}
        update={(r, v, rv) => unwrap(api.PATCH('/api/v1/Role/{id}', { params: { path: { id: r.id } }, body: v, headers: ifMatch(rv) }))}
        reload={(id) => unwrap(api.GET('/api/v1/Role/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'code', label: vi.common.code },
          { name: 'name', label: vi.common.name },
        ]}
        invalidate={[['role']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Form.Item name="code" label={vi.common.code} rules={[{ required: true, message: vi.common.required }, { max: 50 }]}>
              <Input />
            </Form.Item>
            <Form.Item name="name" label={vi.common.name} rules={[{ required: true, message: vi.common.required }, { max: 255 }]}>
              <Input />
            </Form.Item>
          </>
        )}
      </EntityFormModal>
      <RolePermissionsDrawer role={permissionsOf} onClose={() => setPermissionsOf(null)} />
    </Card>
  );
}
