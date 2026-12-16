import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Form, Input, Modal, Select, Space, Table, Typography } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { EntityFormModal } from '@/shared/EntityFormModal';
import { useEmployeeOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ListToolbar } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { onValid } from '@/shared/forms';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { UserRolesDrawer } from './UserRolesDrawer';
import { CreateAccountModal } from './CreateAccountModal';
import { EmployeeSelect } from '@/shared/pickers';
import { useUrlFilters } from '@/shared/urlFilters';
import { tx } from '@/i18n';

type User = Schemas['UserDto'];
type Values = Schemas['SaveUserRequest'];
type UserType = 'Employee' | 'Partner' | 'Service';

const TYPES: UserType[] = ['Employee', 'Partner', 'Service'];
const typeOptions = TYPES.map((t) => ({ value: t, label: tx.user.types[t] }));

/** FR-IAM-001/007: tài khoản, khóa/mở khóa (khóa thu hồi phiên), gán vai trò theo phạm tx. */
export function UsersPage() {
  const { can } = useAuth();
  const list = useListState();
  const url = useUrlFilters();
  const [status, setStatus] = useState<'Active' | 'Locked' | undefined>(() => url.get('Status') as 'Active' | 'Locked' | undefined);
  const [type, setType] = useState<UserType>();
  const [editing, setEditing] = useState<User | null | undefined>(undefined);
  const [locking, setLocking] = useState<User | null>(null);
  const [rolesOf, setRolesOf] = useState<User | null>(null);
  const [issued, setIssued] = useState<Schemas['TemporaryPasswordDto'] | null>(null);
  // Tạo tài khoản nhân viên kèm mật khẩu ban đầu (chốt 2026-12-10); tài khoản dịch vụ / đối tác vẫn tạo bằng form cũ.
  const [creating, setCreating] = useState(false);
  const [lockForm] = Form.useForm<{ reason: string }>();
  const employees = useEmployeeOptions();

  const q = useQuery({
    queryKey: ['user', 'list', list.query, status, type],
    queryFn: () =>
      unwrap(
        api.GET('/api/v1/User', {
          params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(type ? { Type: type } : {}) } },
        }),
      ),
  });

  const lock = useApiMutation(
    (v: { u: User; reason: string }) =>
      unwrap(
        api.POST('/api/v1/User/{id}/Lock', { params: { path: { id: v.u.id } }, body: { reason: v.reason }, headers: ifMatch(v.u.rowVersion) }),
      ),
    { invalidate: [['user']], onSuccess: () => setLocking(null) },
  );

  const unlock = useApiMutation(
    (u: User) => unwrap(api.POST('/api/v1/User/{id}/Unlock', { params: { path: { id: u.id } }, headers: ifMatch(u.rowVersion) })),
    { invalidate: [['user']] },
  );

  // KT-01: mật khẩu tạm chỉ trả về một lần – giữ trong state của modal, không lưu cache truy vấn.
  const issueTempPassword = useApiMutation(
    (u: User) => unwrap(api.POST('/api/v1/User/{id}/Temporary_Password', { params: { path: { id: u.id } } })),
    { onSuccess: (r) => setIssued(r) },
  );

  return (
    <Card title={tx.user.title}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        onCreate={can(P.user.create) ? () => setCreating(true) : undefined}
        exportType="User"
        exportParams={{ ...list.query, Status: status, Type: type }}
        filters={
          <>
            {can(P.user.create) && <Button onClick={() => setEditing(null)}>{tx.user.create.otherTypes}</Button>}
            <Select
              allowClear
              placeholder={tx.common.status}
              style={{ width: 160 }}
              options={statusOptions(['Active', 'Locked'])}
              value={status}
              onChange={(v) => {
                setStatus(v);
                list.resetPage();
              }}
            />
            <Select
              allowClear
              placeholder={tx.user.type}
              style={{ width: 160 }}
              options={typeOptions}
              value={type}
              onChange={(v) => {
                setType(v);
                list.resetPage();
              }}
            />
          </>
        }
      />
      <Table<User>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.user.loginName, dataIndex: 'loginName' },
          { title: tx.user.type, dataIndex: 'type', width: 130, render: (t: string) => tx.user.types[t] ?? t },
          { title: tx.user.employee, dataIndex: 'employeeId', render: (id: string | null) => <EmployeeName id={id} /> },
          { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.common.actions,
            width: 300,
            render: (_, u) => (
              <Space wrap>
                {can(P.user.update) && (
                  <Button size="small" onClick={() => setEditing(u)}>
                    {tx.common.edit}
                  </Button>
                )}
                {can(P.userRole.read) && (
                  <Button size="small" onClick={() => setRolesOf(u)}>
                    {tx.user.roles}
                  </Button>
                )}
                {can(P.user.lock) &&
                  (u.status === 'Locked' ? (
                    <ConfirmButton title={`${tx.user.unlock} ${u.loginName}?`} onConfirm={() => unlock.mutate(u)}>
                      {tx.user.unlock}
                    </ConfirmButton>
                  ) : (
                    <Button size="small" danger onClick={() => setLocking(u)}>
                      {tx.user.lock}
                    </Button>
                  ))}
                {can(P.user.resetPassword) && (
                  <ConfirmButton title={tx.user.tempPasswordConfirm(u.loginName)} onConfirm={() => issueTempPassword.mutate(u)}>
                    {tx.user.tempPassword}
                  </ConfirmButton>
                )}
              </Space>
            ),
          },
        ], q.data)}
      />

      <EntityFormModal<User, Values>
        open={editing !== undefined}
        title={editing ? `${tx.common.edit} ${editing.loginName}` : `${tx.common.create} ${tx.user.title.toLowerCase()}`}
        entity={editing}
        defaults={{ type: 'Employee' }}
        toValues={(u) => ({ loginName: u.loginName, type: u.type, employeeId: u.employeeId, identitySubject: u.identitySubject })}
        create={(v) => unwrap(api.POST('/api/v1/User', { body: { ...v, employeeId: v.employeeId ?? null, identitySubject: v.identitySubject || null } }))}
        update={(u, v, rv) =>
          unwrap(
            api.PATCH('/api/v1/User/{id}', {
              params: { path: { id: u.id } },
              body: { ...v, employeeId: v.employeeId ?? null, identitySubject: v.identitySubject || null },
              headers: ifMatch(rv),
            }),
          )
        }
        reload={(id) => unwrap(api.GET('/api/v1/User/{id}', { params: { path: { id } } }))}
        compare={[
          { name: 'loginName', label: tx.user.loginName },
          { name: 'type', label: tx.user.type, format: (v) => tx.user.types[v as string] ?? String(v) },
          { name: 'employeeId', label: tx.user.employee, format: (v) => employees.name(v as string | null) || '—' },
          { name: 'identitySubject', label: tx.user.identitySubject },
        ]}
        invalidate={[['user']]}
        onClose={() => setEditing(undefined)}
      >
        {() => (
          <>
            <Form.Item name="loginName" label={tx.user.loginName} rules={[{ required: true, message: tx.common.required }, { max: 100 }]}>
              <Input autoComplete="off" />
            </Form.Item>
            <Form.Item name="type" label={tx.user.type} rules={[{ required: true, message: tx.common.required }]}>
              <Select options={typeOptions} />
            </Form.Item>
            <Form.Item name="employeeId" label={tx.user.employee}>
              <EmployeeSelect disabled={!can(P.employee.read)} />
            </Form.Item>
            <Form.Item name="identitySubject" label={tx.user.identitySubject}>
              <Input />
            </Form.Item>
          </>
        )}
      </EntityFormModal>

      <Modal
        open={locking !== null}
        title={`${tx.user.lock} ${locking?.loginName ?? ''}`}
        okText={tx.user.lock}
        okButtonProps={{ danger: true, loading: lock.isPending }}
        onCancel={() => setLocking(null)}
        destroyOnHidden
        onOk={onValid(lockForm, ({ reason }) => {
          if (locking) lock.mutate({ u: locking, reason: reason.trim() });
        })}
      >
        <Form form={lockForm} layout="vertical" preserve={false}>
          <Form.Item name="reason" label={tx.user.lockReason} rules={[{ required: true, whitespace: true, message: tx.common.required }]}>
            <Input.TextArea rows={3} />
          </Form.Item>
        </Form>
      </Modal>

      <Modal
        open={issued !== null}
        title={issued ? tx.user.tempPasswordTitle(issued.loginName) : ''}
        onCancel={() => setIssued(null)}
        footer={<Button onClick={() => setIssued(null)}>{tx.common.close}</Button>}
        destroyOnHidden
      >
        <Alert type="warning" showIcon message={tx.user.tempPasswordOnce} style={{ marginBottom: 16 }} />
        <Typography.Paragraph copyable code style={{ fontSize: 18 }}>
          {issued?.password}
        </Typography.Paragraph>
      </Modal>

      <UserRolesDrawer user={rolesOf} onClose={() => setRolesOf(null)} />
      {/* Tạo xong: lọc danh sách theo tên đăng nhập mới để thấy ngay tài khoản vừa tạo. */}
      <CreateAccountModal open={creating} onClose={() => setCreating(false)} onCreated={(login) => list.setSearch(login)} />
    </Card>
  );
}
