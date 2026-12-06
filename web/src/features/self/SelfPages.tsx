import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Descriptions, Select, Space, Tabs } from 'antd';
import { useEffect, useState } from 'react';
import { api, unwrap } from '@/api/client';
import { ApiError, errorMessage } from '@/api/problem';
import { formatDate } from '@/shared/dates';
import { useDepartmentOptions, usePositionOptions } from '@/shared/lookups';
import { useOpenParam } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { ChangeRequestModal, ChangeRequestTable, type ChangeRequestView } from './ChangeRequests';
import { IdentityCheckModal } from './IdentityCheck';
import { MyBankAccounts } from './BankAccount';
import { PhotoEditor } from '@/shared/EmployeePhotoEditor';
import { ClientTable } from '@/shared/ClientTable';
import { tx } from '@/i18n';

/** FR-HR-008 (chốt 2026-11-13): hồ sơ của tôi – theo tài khoản gắn nhân viên, không cần quyền HR; đề nghị sửa thông tin duyệt qua SYS. */
export function MyProfilePage() {
  const departments = useDepartmentOptions();
  const positions = usePositionOptions();
  const [editing, setEditing] = useState<ChangeRequestView | 'new' | null>(null);
  const [identity, setIdentity] = useState(false);
  const q = useQuery({ queryKey: ['myProfile'], queryFn: () => unwrap(api.GET('/api/v1/My_Profile')) });
  const p = q.data;
  const open = p?.changeRequests.some((r) => r.request.status === 'Draft' || r.request.status === 'Pending_Approval');
  return (
    <Card title={tx.self.myProfile} extra={p && !open && <Space>
      <Button onClick={() => setIdentity(true)}>{tx.self.identity.title}</Button>
      <Button type="primary" onClick={() => setEditing('new')}>{tx.self.newRequest}</Button>
    </Space>}>
      <IdentityCheckModal open={identity} onClose={() => setIdentity(false)} />
      {q.error && (q.error instanceof ApiError && q.error.problem.errorCode === 'HR_NO_LINKED_EMPLOYEE'
        ? <Alert type="info" showIcon message={tx.self.noEmployee} />
        : <Alert type="error" showIcon message={errorMessage(q.error)} />)}
      {p && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          {/* Ảnh đại diện (chốt 2026-11-14): tự đổi, áp dụng ngay – không qua đề nghị sửa thông tin. */}
          <PhotoEditor photoPath="/api/v1/My_Profile/Photo" uploadPath="/api/v1/My_Profile/Photo" removePath="/api/v1/My_Profile/Photo/Remove" />
          <Descriptions size="small" bordered column={2} title={tx.self.personal}>
            <Descriptions.Item label={tx.common.code}>{p.employee.code}</Descriptions.Item>
            <Descriptions.Item label={tx.self.fields.Name}>{p.employee.name}</Descriptions.Item>
            <Descriptions.Item label={tx.self.fields.BirthDate}>{formatDate(p.employee.birthDate)}</Descriptions.Item>
            <Descriptions.Item label={tx.self.fields.IdentityNumber}>{p.employee.identityNumber}</Descriptions.Item>
            <Descriptions.Item label={tx.self.fields.Email}>{p.employee.email}</Descriptions.Item>
            <Descriptions.Item label={tx.self.fields.Phone}>{p.employee.phone}</Descriptions.Item>
            <Descriptions.Item label={tx.labels.ngayVaoLam}>{formatDate(p.employee.hireDate)}</Descriptions.Item>
            <Descriptions.Item label={tx.common.status}><StatusTag status={p.employee.status} /></Descriptions.Item>
          </Descriptions>
          <Tabs items={[
            {
              key: 'requests', label: `${tx.self.requests} (${p.changeRequests.length})`,
              children: <ChangeRequestTable rows={p.changeRequests} own onEdit={(r) => setEditing(r)} />,
            },
            {
              key: 'bank', label: tx.self.bank.title, children: <MyBankAccounts canDeclare={!open} />,
            },
            {
              key: 'assignments', label: tx.self.assignments, children: (
                <ClientTable size="small" rowKey="id" dataSource={p.assignments} columns={[
                  { title: tx.labels.donVi, dataIndex: 'departmentId', render: (id: string) => departments.name(id) },
                  { title: tx.labels.viTri, dataIndex: 'positionId', render: (id: string) => positions.name(id) },
                  { title: tx.labels.chinh, dataIndex: 'isPrimary', width: 80, render: (b: boolean) => (b ? '✓' : '') },
                  { title: tx.labels.tu, dataIndex: 'effectiveFrom', width: 120, render: formatDate },
                  { title: tx.labels.den, dataIndex: 'effectiveTo', width: 120, render: formatDate },
                ]} />
              ),
            },
            {
              key: 'contracts', label: tx.self.contracts, children: (
                <ClientTable size="small" rowKey="id" dataSource={p.contracts} columns={[
                  { title: tx.labels.so, dataIndex: 'number' }, { title: tx.labels.loai, dataIndex: 'type' },
                  { title: tx.labels.tu, dataIndex: 'effectiveFrom', width: 120, render: formatDate },
                  { title: tx.labels.den, dataIndex: 'effectiveTo', width: 120, render: formatDate },
                  { title: tx.common.status, dataIndex: 'status', width: 130, render: (s: string) => <StatusTag status={s} /> },
                ]} />
              ),
            },
            {
              key: 'decisions', label: tx.self.decisions, children: (
                <ClientTable size="small" rowKey="id" dataSource={p.decisions} columns={[
                  { title: tx.labels.so, dataIndex: 'number' }, { title: tx.labels.loai, dataIndex: 'type' },
                  { title: tx.labels.hieuLuc, dataIndex: 'effectiveDate', width: 120, render: formatDate },
                ]} />
              ),
            },
            {
              key: 'credentials', label: tx.self.credentials, children: (
                <ClientTable size="small" rowKey="id" dataSource={p.credentials} columns={[
                  { title: tx.labels.so, dataIndex: 'number' }, { title: tx.labels.noiCap, dataIndex: 'issuer' },
                  { title: tx.labels.tu, dataIndex: 'validFrom', width: 120, render: formatDate },
                  { title: tx.labels.den, dataIndex: 'validTo', width: 120, render: formatDate },
                  { title: tx.labels.xacMinh, dataIndex: 'verificationStatus', width: 130, render: (s: string) => <StatusTag status={s} /> },
                ]} />
              ),
            },
            {
              key: 'probations', label: tx.self.probations, children: (
                <ClientTable size="small" rowKey="id" dataSource={p.probations} columns={[
                  { title: tx.labels.batDau, dataIndex: 'startDate', width: 120, render: formatDate },
                  { title: tx.labels.duKienKetThuc, dataIndex: 'plannedEndDate', width: 140, render: formatDate },
                  { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
                ]} />
              ),
            },
          ]} />
          <ChangeRequestModal open={editing !== null} employee={p.employee} editing={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />
        </Space>
      )}
    </Card>
  );
}

type Status = 'Draft' | 'Pending_Approval' | 'Approved' | 'Cancelled';

/** Nhân sự xem đề nghị sửa thông tin của nhân viên trong phạm vi HR.Employee.Read; duyệt ở hộp việc SYS. */
export function ChangeRequestsPage() {
  const [status, setStatus] = useState<Status | undefined>('Pending_Approval');
  const [highlight, setHighlight] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  useEffect(() => { if (openId) { setHighlight(openId); setStatus(undefined); clearOpen(); } }, [openId]);
  const q = useQuery({
    queryKey: ['changeRequest', 'list', status],
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Change_Request', { params: { query: status ? { Status: status } : {} } })),
  });
  const rows = (q.data ?? []).filter((r) => !highlight || r.request.id === highlight);
  return (
    <Card title={tx.self.hrList}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      <ChangeRequestTable rows={rows} own={false} loading={q.isFetching} listProps={{
        toolbar: 'full', pageSize: 20, onReload: () => void q.refetch(),
        exportType: 'Employee_Change_Request', exportParams: { Status: status },
        filters: (
          <Select allowClear placeholder={tx.common.status} style={{ width: 180 }} value={status} onChange={(v) => { setStatus(v); setHighlight(null); }}
            options={statusOptions(['Draft', 'Pending_Approval', 'Approved', 'Cancelled'])} />
        ),
      }} />
    </Card>
  );
}
