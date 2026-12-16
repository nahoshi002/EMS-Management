import { useQuery } from '@tanstack/react-query';
import { Button, Card, Form, Input, Select, Space, Table } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { ConfirmButton, ListToolbar } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { RolePermissionsDrawer } from './RolePermissionsDrawer';
import { tx } from '@/i18n';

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

  // Bộ vai trò chuẩn theo ma trận sổ 06 (chốt 2026-12-10) – chạy lại an toàn, bỏ qua mã đã có.
  const standard = useApiMutation(() => unwrap(api.POST('/api/v1/Role_Template/Create_Standard_Roles')), {
    invalidate: [['role']],
    success: (r) => tx.role.standardDone(r.created.length, r.skipped.length),
  });

  return (
    <Card title={tx.role.title}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        onCreate={can(P.role.create) ? () => setEditing(null) : undefined}
        exportType="Role"
        exportParams={{ ...list.query, Status: status }}
        filters={
          <>
          {can(P.role.create) && can(P.role.update) && (
            <ConfirmButton title={tx.role.standardConfirm} onConfirm={() => standard.mutate(undefined)}>{tx.role.standard}</ConfirmButton>
          )}
          <Select
            allowClear
            placeholder={tx.common.status}
            style={{ width: 170 }}
            options={statusOptions(['Active', 'Inactive'])}
            value={status}
            onChange={(v) => {
              setStatus(v);
              list.resetPage();
            }}
          />
          </>
        }
      />
      <Table<Role>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.common.code, dataIndex: 'code', width: 180 },
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.common.actions,
            width: 320,
            render: (_, r) => (
              <Space wrap>
                {can(P.role.update) && (
                  <Button size="small" onClick={() => setEditing(r)}>
                    {tx.common.edit}
                  </Button>
                )}
                <Button size="small" onClick={() => setPermissionsOf(r)}>
                  {tx.role.permissions}
                </Button>
                {can(P.role.update) && (
                  <ConfirmButton
                    title={`${r.status === 'Active' ? tx.common.deactivate : tx.common.activate} ${r.code}?`}
                    danger={r.status === 'Active'}
                    onConfirm={() => toggle.mutate(r)}
                  >
                    {r.status === 'Active' ? tx.common.deactivate : tx.common.activate}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ], q.data)}
      />
      <EntityFormModal<Role, Values>
        open={editing !== undefined}
        title={editing ? `${tx.common.edit} ${editing.code}` : `${tx.common.create} ${tx.role.title.toLowerCase()}`}
        entity={editing}
        toValues={(r) => ({ code: r.code, name: r.name })}
        create={(v) => unwrap(api.POST('/api/v1/Role', { body: v }))}
        update={(r, v, rv) => unwrap(api.PATCH('/api/v1/Role/{id}', { params: { path: { id: r.id } }, body: v, headers: ifMatch(rv) }))}
        reload={(id) => unwrap(api.GET('/api/v1/Role/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'code', label: tx.common.code },
          { name: 'name', label: tx.common.name },
        ]}
        invalidate={[['role']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Form.Item name="code" label={tx.common.code} rules={[{ required: true, message: tx.common.required }, { max: 50 }]}>
              <Input />
            </Form.Item>
            <Form.Item name="name" label={tx.common.name} rules={[{ required: true, message: tx.common.required }, { max: 255 }]}>
              <Input />
            </Form.Item>
          </>
        )}
      </EntityFormModal>
      <RolePermissionsDrawer role={permissionsOf} onClose={() => setPermissionsOf(null)} />
    </Card>
  );
}
