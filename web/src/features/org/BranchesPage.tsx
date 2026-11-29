import { useQuery } from '@tanstack/react-query';
import { Button, Card, Form, Input, Modal, Select, Space, Table } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { EmployeeSelect } from '@/shared/pickers';
import { ConfirmButton, ListToolbar } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';

type Branch = Schemas['BranchDto'];
type Values = Schemas['SaveBranchRequest'];

export function BranchesPage() {
  const { can } = useAuth();
  const list = useListState();
  const [status, setStatus] = useState<'Active' | 'Inactive'>();
  const [editing, setEditing] = useState<Branch | null | undefined>(undefined);
  const [managerOf, setManagerOf] = useState<Branch | null>(null);

  const q = useQuery({
    queryKey: ['branch', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Branch', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });

  const toggle = useApiMutation(
    (b: Branch) =>
      b.status === 'Active'
        ? unwrap(api.POST('/api/v1/Branch/{id}/Deactivate', { params: { path: { id: b.id } }, headers: ifMatch(b.rowVersion) }))
        : unwrap(api.POST('/api/v1/Branch/{id}/Activate', { params: { path: { id: b.id } }, headers: ifMatch(b.rowVersion) })),
    { invalidate: [['branch']] },
  );

  return (
    <Card title={vi.branch.title}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        onCreate={can(P.branch.create) ? () => setEditing(null) : undefined}
        exportType="Branch"
        exportParams={{ ...list.query, Status: status }}
        filters={
          <Select
            allowClear
            placeholder={vi.common.status}
            style={{ width: 180 }}
            options={statusOptions(['Active', 'Inactive'])}
            value={status}
            onChange={(v) => {
              setStatus(v);
              list.resetPage();
            }}
          />
        }
      />
      <Table<Branch>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 140 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.branch.address, dataIndex: 'address' },
          { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          {
            title: vi.common.actions,
            width: 320,
            render: (_, b) =>
              can(P.branch.update) && (
                <Space>
                  <Button size="small" onClick={() => setEditing(b)}>
                    {vi.common.edit}
                  </Button>
                  <Button size="small" onClick={() => setManagerOf(b)}>
                    {vi.branch.manager}
                  </Button>
                  <ConfirmButton
                    title={`${b.status === 'Active' ? vi.common.deactivate : vi.common.activate} ${b.code}?`}
                    danger={b.status === 'Active'}
                    onConfirm={() => toggle.mutate(b)}
                  >
                    {b.status === 'Active' ? vi.common.deactivate : vi.common.activate}
                  </ConfirmButton>
                </Space>
              ),
          },
        ], q.data)}
      />
      <EntityFormModal<Branch, Values>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${vi.branch.title.toLowerCase()} ${editing.code}` : `${vi.common.create} ${vi.branch.title.toLowerCase()}`}
        entity={editing}
        toValues={(b) => ({ code: b.code, name: b.name, address: b.address })}
        create={(v) => unwrap(api.POST('/api/v1/Branch', { body: v }))}
        update={(b, v, rv) => unwrap(api.PATCH('/api/v1/Branch/{id}', { params: { path: { id: b.id } }, body: v, headers: ifMatch(rv) }))}
        reload={(id) => unwrap(api.GET('/api/v1/Branch/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'code', label: vi.common.code },
          { name: 'name', label: vi.common.name },
          { name: 'address', label: vi.branch.address },
        ]}
        invalidate={[['branch']]}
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
            <Form.Item name="address" label={vi.branch.address} normalize={(v: string) => v || null}>
              <Input.TextArea rows={2} />
            </Form.Item>
          </>
        )}
      </EntityFormModal>
      {managerOf && <BranchManagerModal branch={managerOf} onClose={() => setManagerOf(null)} />}
    </Card>
  );
}

/** Người phụ trách chi nhánh (bảng mở rộng Branch_Manager, 2026-11-28) – nguồn người duyệt cấp chi nhánh. */
function BranchManagerModal({ branch, onClose }: { branch: Branch; onClose: () => void }) {
  const [form] = Form.useForm<{ employeeId?: string | null }>();
  const q = useQuery({
    queryKey: ['branch', 'manager', branch.id],
    queryFn: () => unwrap(api.GET('/api/v1/Branch/{id}/Manager', { params: { path: { id: branch.id } } })),
  });
  const save = useApiMutation(
    (v: { employeeId?: string | null }) =>
      unwrap(api.PUT('/api/v1/Branch/{id}/Manager', { params: { path: { id: branch.id } }, body: { employeeId: v.employeeId ?? null } })),
    { invalidate: [['branch', 'manager']], success: vi.branch.managerSaved, onSuccess: onClose },
  );
  return (
    <Modal open title={vi.branch.managerTitle(branch.code)} onCancel={onClose} onOk={() => form.submit()} confirmLoading={save.isPending} destroyOnHidden>
      {q.data && (
        <Form form={form} layout="vertical" initialValues={{ employeeId: q.data.employeeId ?? null }} onFinish={(v) => save.mutate(v)}>
          <Form.Item name="employeeId" label={vi.branch.manager} extra={vi.branch.managerHint}>
            <EmployeeSelect />
          </Form.Item>
        </Form>
      )}
    </Modal>
  );
}
