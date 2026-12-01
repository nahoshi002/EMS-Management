import { useQuery } from '@tanstack/react-query';
import { Button, Card, Form, Input, InputNumber, Select, Space, Table, Tag, Tooltip } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { filterOption, useDepartmentOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { tx } from '@/i18n';

type Position = Schemas['PositionDto'];
type Values = Schemas['SavePositionRequest'];

/** FR-ORG-004: chức danh theo phòng ban và định biên. */
export function PositionsPage() {
  const { can } = useAuth();
  const list = useListState();
  const [status, setStatus] = useState<'Active' | 'Inactive'>();
  const [departmentId, setDepartmentId] = useState<string>();
  const [editing, setEditing] = useState<Position | null | undefined>(undefined);
  const departments = useDepartmentOptions();

  const q = useQuery({
    queryKey: ['position', 'list', list.query, status, departmentId],
    queryFn: () =>
      unwrap(
        api.GET('/api/v1/Position', {
          params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(departmentId ? { Department_ID: departmentId } : {}) } },
        }),
      ),
  });

  // Chốt 2026-11-28: lãnh đạo đơn vị theo chức danh (Trưởng / Phó) – bảng mở rộng Position_Leadership.
  const leadership = useQuery({
    queryKey: ['position', 'leadership'],
    queryFn: () => unwrap(api.GET('/api/v1/Position/Leadership')),
  });
  const roleOf = (id: string) => leadership.data?.find((l) => l.positionId === id)?.role ?? null;
  const setRole = useApiMutation(
    ({ id, role }: { id: string; role: string | null }) =>
      unwrap(api.PUT('/api/v1/Position/{id}/Leadership', { params: { path: { id } }, body: { role } })),
    { invalidate: [['position', 'leadership']], success: tx.position.leadershipSaved },
  );

  const toggle = useApiMutation(
    (p: Position) =>
      p.status === 'Active'
        ? unwrap(api.POST('/api/v1/Position/{id}/Deactivate', { params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion) }))
        : unwrap(api.POST('/api/v1/Position/{id}/Activate', { params: { path: { id: p.id } }, headers: ifMatch(p.rowVersion) })),
    { invalidate: [['position']] },
  );

  return (
    <Card title={tx.position.title}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        onCreate={can(P.position.create) ? () => setEditing(null) : undefined}
        exportType="Position"
        exportParams={{ ...list.query, Status: status, Department_ID: departmentId }}
        filters={
          <>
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
            <Select
              allowClear
              showSearch
              filterOption={filterOption}
              placeholder={tx.position.department}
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
      <Table<Position>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.common.code, dataIndex: 'code', width: 120 },
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.position.department, dataIndex: 'departmentId', render: (id: string) => departments.name(id) },
          { title: tx.position.headcount, dataIndex: 'headcount', width: 100, align: 'right' },
          {
            title: <Tooltip title={tx.position.leadershipHint}>{tx.position.leadership}</Tooltip>,
            key: 'leadership',
            width: 160,
            render: (_, p) => can(P.position.update)
              ? (
                <Select size="small" style={{ width: 130 }} value={roleOf(p.id) ?? ''} aria-label={`${tx.position.leadership} ${p.code}`}
                  onChange={(v: string) => setRole.mutate({ id: p.id, role: v || null })}
                  options={[{ value: '', label: tx.position.leadershipNone }, ...Object.entries(tx.position.leadershipRoles).map(([value, label]) => ({ value, label }))]} />
              )
              : roleOf(p.id) && <Tag color={roleOf(p.id) === 'Head' ? 'blue' : 'cyan'}>{tx.position.leadershipRoles[roleOf(p.id)!]}</Tag>,
          },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.common.actions,
            width: 220,
            render: (_, p) =>
              can(P.position.update) && (
                <Space>
                  <Button size="small" onClick={() => setEditing(p)}>
                    {tx.common.edit}
                  </Button>
                  <ConfirmButton
                    title={`${p.status === 'Active' ? tx.common.deactivate : tx.common.activate} ${p.code}?`}
                    danger={p.status === 'Active'}
                    onConfirm={() => toggle.mutate(p)}
                  >
                    {p.status === 'Active' ? tx.common.deactivate : tx.common.activate}
                  </ConfirmButton>
                </Space>
              ),
          },
        ], q.data)}
      />
      <EntityFormModal<Position, Values>
        open={editing !== undefined}
        title={editing ? `${tx.common.edit} ${editing.code}` : `${tx.common.create} ${tx.position.title.toLowerCase()}`}
        entity={editing}
        defaults={{ headcount: 1, departmentId: departmentId }}
        toValues={(p) => ({ departmentId: p.departmentId, code: p.code, name: p.name, headcount: p.headcount, description: p.description })}
        create={(v) => unwrap(api.POST('/api/v1/Position', { body: v }))}
        update={(p, v, rv) => unwrap(api.PATCH('/api/v1/Position/{id}', { params: { path: { id: p.id } }, body: v, headers: ifMatch(rv) }))}
        reload={(id) => unwrap(api.GET('/api/v1/Position/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'departmentId', label: tx.position.department, format: (v) => departments.name(v as string) },
          { name: 'code', label: tx.common.code },
          { name: 'name', label: tx.common.name },
          { name: 'headcount', label: tx.position.headcount },
          { name: 'description', label: tx.position.description },
        ]}
        invalidate={[['position']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Form.Item name="departmentId" label={tx.position.department} rules={[{ required: true, message: tx.common.required }]}>
              <Select showSearch filterOption={filterOption} options={departments.options} />
            </Form.Item>
            <Form.Item name="code" label={tx.common.code} rules={[{ required: true, message: tx.common.required }, { max: 50 }]}>
              <Input />
            </Form.Item>
            <Form.Item name="name" label={tx.common.name} rules={[{ required: true, message: tx.common.required }, { max: 255 }]}>
              <Input />
            </Form.Item>
            <Form.Item name="headcount" label={tx.position.headcount} rules={[{ required: true, message: tx.common.required }]}>
              <InputNumber min={0} precision={0} style={{ width: 160 }} />
            </Form.Item>
            <Form.Item name="description" label={tx.position.description} normalize={(v: string) => v || null}>
              <Input.TextArea rows={3} />
            </Form.Item>
          </>
        )}
      </EntityFormModal>
    </Card>
  );
}
