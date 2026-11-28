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

type EquipmentType = Schemas['EquipmentTypeDto'];
type Values = Schemas['SaveEquipmentTypeRequest'];

/** CL07: danh mục nhóm thiết bị (ngừng/dùng lại, không xóa). */
export function EquipmentTypesPage() {
  const { can } = useAuth();
  const canManage = can(P.equipmentType.manage);
  const list = useListState();
  const [status, setStatus] = useState<'Active' | 'Inactive'>();
  const [editing, setEditing] = useState<EquipmentType | null | undefined>(undefined);

  const q = useQuery({
    queryKey: ['equipmentType', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment_Type', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });

  const toggle = useApiMutation(
    (t: EquipmentType) =>
      unwrap(
        api.POST('/api/v1/Equipment_Type/{id}/Status', {
          params: { path: { id: t.id } },
          body: { status: t.policyStatus === 'Active' ? 'Inactive' : 'Active' },
          headers: ifMatch(t.rowVersion),
        }),
      ),
    { invalidate: [['equipmentType']] },
  );

  return (
    <Card title={vi.nav2.equipmentTypes}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Equipment_Type" exportParams={{ ...list.query, Status: status }}
        onCreate={canManage ? () => setEditing(null) : undefined}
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
      <Table<EquipmentType>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 160 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.common.status, dataIndex: 'policyStatus', width: 150, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions,
            width: 220,
            render: (_, t) =>
              canManage && (
                <Space>
                  <Button size="small" onClick={() => setEditing(t)}>
                    {vi.common.edit}
                  </Button>
                  <ConfirmButton
                    title={`${t.policyStatus === 'Active' ? vi.common.deactivate : vi.common.activate} ${t.code}?`}
                    danger={t.policyStatus === 'Active'}
                    onConfirm={() => toggle.mutate(t)}
                  >
                    {t.policyStatus === 'Active' ? vi.common.deactivate : vi.common.activate}
                  </ConfirmButton>
                </Space>
              ),
          },
        ], q.data)}
      />
      <EntityFormModal<EquipmentType, Values>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.nav2.equipmentTypes.toLowerCase()}`}
        entity={editing}
        toValues={(t) => ({ code: t.code, name: t.name })}
        create={(v) => unwrap(api.POST('/api/v1/Equipment_Type', { body: v }))}
        update={(t, v, rv) => unwrap(api.PATCH('/api/v1/Equipment_Type/{id}', { params: { path: { id: t.id } }, body: v, headers: ifMatch(rv) }))}
        reload={(id) => unwrap(api.GET('/api/v1/Equipment_Type/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'code', label: vi.common.code },
          { name: 'name', label: vi.common.name },
        ]}
        invalidate={[['equipmentType']]}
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
    </Card>
  );
}
