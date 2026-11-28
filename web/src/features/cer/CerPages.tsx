import { PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, DatePicker, Form, Input, InputNumber, Select, Space, Statistic, Table, Tabs, Tag, Tooltip } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useCredentialTypeOptions, useDepartmentOptions, usePositionOptions } from '@/shared/lookups';
import { ExportButton, ReportFileButtons, useOpenParam } from '@/shared/PageParts';
import { useUrlFilters } from '@/shared/urlFilters';
import { StatusTag } from '@/shared/StatusTag';
import { CredentialsPanel } from './CredentialsPanel';

const required = [{ required: true, message: vi.common.required }];

/** API-CER-01, UI-CER-03: hồ sơ bằng cấp và danh sách sắp hết hạn. */
export function CredentialsPage() {
  const [openId] = useOpenParam();
  const url = useUrlFilters();
  return (
    <Card title={vi.nav2.credentials}>
      <Tabs
        defaultActiveKey={url.get('tab') ?? 'list'}
        items={[
          { key: 'list', label: vi.nav2.credentials, children: <CredentialsPanel showEmployee openId={openId} /> },
          { key: 'expiring', label: vi.cer.expiring, children: <ExpiringPanel /> },
        ]}
      />
    </Card>
  );
}

function ExpiringPanel() {
  const url = useUrlFilters();
  const [days, setDays] = useState(() => Number(url.get('Days') ?? 60));
  const q = useQuery({
    queryKey: ['credential', 'expiring', days],
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Credential/Expiring', { params: { query: { Days: days } } })),
  });
  return (
    <>
      <Space style={{ marginBottom: 12 }}>
        {vi.cer.days}
        <InputNumber min={1} max={365} value={days} onChange={(v) => setDays(v ?? 60)} />
        <ExportButton type="Employee_Credential_Expiring" params={{ Days: days }} />
      </Space>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <Table
        rowKey="credentialId"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 20, hideOnSinglePage: true }}
        columns={[
          { title: vi.cer.employee, dataIndex: 'employeeName' },
          { title: vi.cer.credentialType, dataIndex: 'credentialTypeCode', width: 160 },
          { title: vi.shared.validTo, dataIndex: 'validTo', width: 110, render: formatDate },
          { title: vi.cer.daysLeft, dataIndex: 'daysLeft', width: 90 },
          { title: vi.cer.renewed, dataIndex: 'renewed', width: 100, render: (r: boolean) => (r ? <Tag color="green">{vi.common.yes}</Tag> : <Tag color="orange">{vi.common.no}</Tag>) },
          {
            title: vi.cer.openCourses,
            render: (_, r) => (
              <Space size={4} wrap>
                {r.courses.map((c) => (
                  <Tooltip key={c.courseId} title={formatDateTime(c.startAt)}>
                    <Tag>{c.code} · {c.name}</Tag>
                  </Tooltip>
                ))}
              </Space>
            ),
          },
        ]}
      />
    </>
  );
}

type CredentialType = Schemas['CredentialTypeDto'];

/** FR-CER-001: danh mục loại bằng cấp/chứng chỉ. */
export function CredentialTypesPage() {
  const { can } = useAuth();
  const canManage = can(P.credentialType.manage);
  const [editing, setEditing] = useState<CredentialType | null | undefined>(undefined);
  const q = useQuery({ queryKey: ['credentialType', 'list'], queryFn: () => unwrap(api.GET('/api/v1/Credential_Type')) });
  return (
    <Card title={vi.nav2.credentialTypes} extra={
      <Space>
        <ExportButton type="Credential_Type" />
        {canManage && <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing(null)}>{vi.common.create}</Button>}
      </Space>
    }>
      <Table<CredentialType>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        columns={[
          { title: vi.common.code, dataIndex: 'code', width: 180 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.cer.expiryRequired, dataIndex: 'expiryRequired', width: 140, render: (b: boolean) => (b ? vi.common.yes : vi.common.no) },
          { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, t) => canManage && <Button size="small" onClick={() => setEditing(t)}>{vi.common.edit}</Button> },
        ]}
      />
      <FormModal<Schemas['SaveCredentialTypeRequest']>
        open={editing !== undefined}
        title={editing ? `${vi.common.edit} ${editing.code}` : `${vi.common.create} ${vi.nav2.credentialTypes.toLowerCase()}`}
        initialValues={editing ? { code: editing.code, name: editing.name, expiryRequired: editing.expiryRequired, active: editing.status === 'Active' } : { expiryRequired: true, active: true }}
        versioned={editing ? {
          rowVersion: editing.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Credential_Type'))).find((y) => y.id === editing.id);
            if (!x) throw new Error(vi.common.notFound);
            return { values: { code: x.code, name: x.name, expiryRequired: x.expiryRequired, active: x.status === 'Active' }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'code', label: vi.common.code },
            { name: 'name', label: vi.common.name },
            { name: 'expiryRequired', label: vi.cer.expiryRequired },
            { name: 'active', label: vi.common.status, format: (v) => (v ? vi.status.Active : vi.status.Inactive) },
          ],
        } : undefined}
        onSubmit={(v, rv) =>
          editing
            ? unwrap(api.PATCH('/api/v1/Credential_Type/{id}', { params: { path: { id: editing.id } }, body: v, headers: ifMatch(rv ?? editing.rowVersion) }))
            : unwrap(api.POST('/api/v1/Credential_Type', { body: v }))
        }
        invalidate={[['credentialType']]}
        onClose={() => setEditing(undefined)}
      >
        <Form.Item name="code" label={vi.common.code} rules={required}><Input /></Form.Item>
        <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
        <Space>
          <Form.Item name="expiryRequired" valuePropName="checked"><Checkbox>{vi.cer.expiryRequired}</Checkbox></Form.Item>
          <Form.Item name="active" valuePropName="checked"><Checkbox>{vi.status.Active}</Checkbox></Form.Item>
        </Space>
      </FormModal>
    </Card>
  );
}

/** UI-CER-02, FR-CER-004: yêu cầu bằng cấp theo vị trí, có phiên bản. */
export function PositionRequirementsPage() {
  const { can } = useAuth();
  const positions = usePositionOptions();
  const types = useCredentialTypeOptions();
  const [positionId, setPositionId] = useState<string>();
  const [adding, setAdding] = useState(false);
  const q = useQuery({
    queryKey: ['positionRequirement', positionId],
    queryFn: () => unwrap(api.GET('/api/v1/Position_Requirement', { params: { query: { Position_ID: positionId! } } })),
    enabled: !!positionId,
  });
  return (
    <Card title={vi.nav2.positionRequirements}>
      <Space style={{ marginBottom: 12 }}>
        <Select showSearch filterOption={filterOption} placeholder={vi.cer.position} style={{ width: 320 }} options={positions.options} value={positionId} onChange={setPositionId} />
        {positionId && can(P.positionRequirement.manage) && <Button type="primary" onClick={() => setAdding(true)}>{vi.cer.newRequirementVersion}</Button>}
      </Space>
      <Table
        rowKey="versionNumber"
        loading={q.isFetching}
        dataSource={[...(q.data ?? [])].sort((a, b) => b.versionNumber - a.versionNumber)}
        pagination={false}
        columns={[
          { title: vi.eqc.version, dataIndex: 'versionNumber', width: 100 },
          { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 120, render: formatDate },
          { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', width: 120, render: formatDate },
          {
            title: vi.cer.credentialType,
            render: (_, r) => <Space size={4} wrap>{r.items.map((i) => <Tag key={i.id}>{types.name(i.credentialTypeId)}</Tag>)}</Space>,
          },
        ]}
      />
      {positionId && (
        <FormModal<{ credentialTypeIds: string[]; effectiveFrom: Dayjs }>
          open={adding}
          title={vi.cer.newRequirementVersion}
          initialValues={{ credentialTypeIds: [], effectiveFrom: dayjs() }}
          extra={<Alert type="info" showIcon message={vi.cer.requirementHint} style={{ marginBottom: 12 }} />}
          onSubmit={(v) =>
            unwrap(api.POST('/api/v1/Position_Requirement', {
              body: { positionId, credentialTypeIds: v.credentialTypeIds, effectiveFrom: toDateOnly(v.effectiveFrom) ?? '' },
            }))
          }
          invalidate={[['positionRequirement']]}
          onClose={() => setAdding(false)}
        >
          <Form.Item name="credentialTypeIds" label={vi.cer.credentialType}>
            <Select mode="multiple" showSearch filterOption={filterOption} options={types.options} />
          </Form.Item>
          <Form.Item name="effectiveFrom" label={vi.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        </FormModal>
      )}
    </Card>
  );
}

/** API-CER-06: ma trận đáp ứng yêu cầu bằng cấp tại một ngày (kiêm nhiệm tính riêng). */
export function CompetencyPage() {
  const departments = useDepartmentOptions();
  const positions = usePositionOptions();
  const [on, setOn] = useState<Dayjs>(dayjs());
  const [departmentId, setDepartmentId] = useState<string>();
  const q = useQuery({
    queryKey: ['credential', 'matrix', toDateOnly(on), departmentId],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Employee_Credential/Report', {
        params: { query: { On: toDateOnly(on) ?? undefined, ...(departmentId ? { Department_ID: departmentId } : {}) } },
      })),
  });
  const data = q.data;
  const typeCodes = [...new Set((data?.rows ?? []).flatMap((r) => r.cells.map((c) => c.credentialTypeCode)))];
  return (
    <Card title={vi.nav2.competency}>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          {vi.cer.on}
          <DatePicker format="DD/MM/YYYY" value={on} onChange={(d) => d && setOn(d)} allowClear={false} />
          <Select allowClear showSearch filterOption={filterOption} placeholder={vi.employee.department} style={{ width: 240 }} options={departments.options}
            value={departmentId} onChange={setDepartmentId} />
        </div>
        <div className="ems-toolbar-actions">
          <ReportFileButtons path="/api/v1/Employee_Credential/Report" params={{ On: toDateOnly(on) ?? undefined, Department_ID: departmentId }} name="ma-tran-dap-ung" />
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      {data && (
        <Space size="large" style={{ marginBottom: 12 }}>
          <Statistic title={vi.cer.qualified} value={data.qualified} valueStyle={{ color: '#3f8600' }} />
          <Statistic title={vi.cer.notQualified} value={data.notQualified} valueStyle={{ color: '#cf1322' }} />
          <span style={{ color: '#888' }}>{vi.cer.basis}: {data.basis} · {formatDateTime(data.generatedAt)}</span>
        </Space>
      )}
      <Table
        rowKey={(r) => `${r.employeeId}-${r.positionId}`}
        size="small"
        loading={q.isFetching}
        dataSource={data?.rows ?? []}
        pagination={{ pageSize: 50, hideOnSinglePage: true }}
        scroll={{ x: 800 + typeCodes.length * 120 }}
        columns={[
          { title: vi.common.code, dataIndex: 'employeeCode', width: 100, fixed: 'left' },
          { title: vi.cer.employee, dataIndex: 'employeeName', width: 180, fixed: 'left' },
          { title: vi.cer.position, dataIndex: 'positionId', width: 180, render: (id: string, r) => `${positions.name(id)}${r.isPrimary ? '' : vi.shared.concurrent}` },
          { title: vi.cer.qualified, dataIndex: 'qualified', width: 100, render: (b: boolean) => (b ? <Tag color="green">{vi.common.yes}</Tag> : <Tag color="red">{vi.common.no}</Tag>) },
          ...typeCodes.map((code) => ({
            title: code,
            width: 120,
            render: (_: unknown, r: Schemas['MatrixRowDto']) => {
              const cell = r.cells.find((c) => c.credentialTypeCode === code);
              return cell ? <Tooltip title={formatDate(cell.validTo)}><span><StatusTag status={cell.status} /></span></Tooltip> : null;
            },
          })),
        ]}
      />
    </Card>
  );
}
