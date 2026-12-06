import { useQuery } from '@tanstack/react-query';
import { CheckCircleOutlined, CloseCircleOutlined, SafetyCertificateOutlined } from '@ant-design/icons';
import { Alert, Button, Card, Checkbox, Col, DatePicker, Form, Input, InputNumber, Row, Select, Space, Tabs, Tag, Tooltip } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { dayjs, formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useCredentialTypeOptions, useDepartmentOptions, usePositionOptions } from '@/shared/lookups';
import { ReportFileButtons, useOpenParam } from '@/shared/PageParts';
import { KpiGrid, ReportSection, ReportShell, toneIf } from '@/shared/reportKit';
import { ChartCard } from '@/shared/charts';
import { useUrlFilters } from '@/shared/urlFilters';
import { StatusTag } from '@/shared/StatusTag';
import { CredentialsPanel } from './CredentialsPanel';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { RatioStat } from '@/shared/chartForms';
import { tx } from '@/i18n';


/** API-CER-01, UI-CER-03: hồ sơ bằng cấp và danh sách sắp hết hạn. */
export function CredentialsPage() {
  const [openId] = useOpenParam();
  const url = useUrlFilters();
  return (
    <Card title={tx.nav2.credentials}>
      <Tabs
        defaultActiveKey={url.get('tab') ?? 'list'}
        items={[
          { key: 'list', label: tx.nav2.credentials, children: <CredentialsPanel showEmployee openId={openId} /> },
          { key: 'expiring', label: tx.cer.expiring, children: <ExpiringPanel /> },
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
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <ClientTable
        toolbar="full"
        onReload={() => void q.refetch()}
        filters={<Space>{tx.cer.days}<InputNumber min={1} max={365} value={days} onChange={(v) => setDays(v ?? 60)} /></Space>}
        exportType="Employee_Credential_Expiring"
        exportParams={{ Days: days }}
        rowKey="credentialId"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={20}
        columns={[
          { title: tx.cer.employee, dataIndex: 'employeeName' },
          { title: tx.cer.credentialType, dataIndex: 'credentialTypeCode', width: 160 },
          { title: tx.shared.validTo, dataIndex: 'validTo', width: 110, render: formatDate },
          { title: tx.cer.daysLeft, dataIndex: 'daysLeft', width: 90 },
          { title: tx.cer.renewed, dataIndex: 'renewed', width: 100, render: (r: boolean) => (r ? <Tag color="green">{tx.common.yes}</Tag> : <Tag color="orange">{tx.common.no}</Tag>) },
          {
            title: tx.cer.openCourses,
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
    <Card title={tx.nav2.credentialTypes}>
      <ClientTable<CredentialType>
        toolbar="full"
        onReload={() => void q.refetch()}
        exportType="Credential_Type"
        onCreate={canManage ? () => setEditing(null) : undefined}
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={50}
        columns={[
          { title: tx.common.code, dataIndex: 'code', width: 180 },
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.cer.expiryRequired, dataIndex: 'expiryRequired', width: 140, render: (b: boolean) => (b ? tx.common.yes : tx.common.no) },
          { title: tx.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, t) => canManage && <Button size="small" onClick={() => setEditing(t)}>{tx.common.edit}</Button> },
        ]}
      />
      <FormModal<Schemas['SaveCredentialTypeRequest']>
        open={editing !== undefined}
        title={editing ? `${tx.common.edit} ${editing.code}` : `${tx.common.create} ${tx.nav2.credentialTypes.toLowerCase()}`}
        initialValues={editing ? { code: editing.code, name: editing.name, expiryRequired: editing.expiryRequired, active: editing.status === 'Active' } : { expiryRequired: true, active: true }}
        versioned={editing ? {
          rowVersion: editing.rowVersion,
          reload: async () => {
            const x = (await unwrap(api.GET('/api/v1/Credential_Type'))).find((y) => y.id === editing.id);
            if (!x) throw new Error(tx.common.notFound);
            return { values: { code: x.code, name: x.name, expiryRequired: x.expiryRequired, active: x.status === 'Active' }, rowVersion: x.rowVersion };
          },
          compare: [
            { name: 'code', label: tx.common.code },
            { name: 'name', label: tx.common.name },
            { name: 'expiryRequired', label: tx.cer.expiryRequired },
            { name: 'active', label: tx.common.status, format: (v) => (v ? tx.status.Active : tx.status.Inactive) },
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
        <Form.Item name="code" label={tx.common.code} rules={required}><Input /></Form.Item>
        <Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item>
        <Space>
          <Form.Item name="expiryRequired" valuePropName="checked"><Checkbox>{tx.cer.expiryRequired}</Checkbox></Form.Item>
          <Form.Item name="active" valuePropName="checked"><Checkbox>{tx.status.Active}</Checkbox></Form.Item>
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
    <Card title={tx.nav2.positionRequirements}>
      <ClientTable
        toolbar="full"
        onReload={() => void q.refetch()}
        onCreate={positionId && can(P.positionRequirement.manage) ? () => setAdding(true) : undefined} createLabel={tx.cer.newRequirementVersion}
        filters={<Select showSearch filterOption={filterOption} placeholder={tx.cer.position} style={{ width: 320 }} options={positions.options} value={positionId} onChange={setPositionId} />}
        rowKey="versionNumber"
        loading={q.isFetching}
        dataSource={[...(q.data ?? [])].sort((a, b) => b.versionNumber - a.versionNumber)}
        columns={[
          { title: tx.eqc.version, dataIndex: 'versionNumber', width: 100 },
          { title: tx.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 120, render: formatDate },
          { title: tx.common.effectiveTo, dataIndex: 'effectiveTo', width: 120, render: formatDate },
          {
            title: tx.cer.credentialType,
            render: (_, r) => <Space size={4} wrap>{r.items.map((i) => <Tag key={i.id}>{types.name(i.credentialTypeId)}</Tag>)}</Space>,
          },
        ]}
      />
      {positionId && (
        <FormModal<{ credentialTypeIds: string[]; effectiveFrom: Dayjs }>
          open={adding}
          title={tx.cer.newRequirementVersion}
          initialValues={{ credentialTypeIds: [], effectiveFrom: dayjs() }}
          extra={<Alert type="info" showIcon message={tx.cer.requirementHint} style={{ marginBottom: 12 }} />}
          onSubmit={(v) =>
            unwrap(api.POST('/api/v1/Position_Requirement', {
              body: { positionId, credentialTypeIds: v.credentialTypeIds, effectiveFrom: toDateOnly(v.effectiveFrom) ?? '' },
            }))
          }
          invalidate={[['positionRequirement']]}
          onClose={() => setAdding(false)}
        >
          <Form.Item name="credentialTypeIds" label={tx.cer.credentialType}>
            <Select mode="multiple" showSearch filterOption={filterOption} options={types.options} />
          </Form.Item>
          <Form.Item name="effectiveFrom" label={tx.common.effectiveFrom} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
        </FormModal>
      )}
    </Card>
  );
}

/**
 * API-CER-06 – báo cáo MA TRẬN đáp ứng yêu cầu bằng cấp tại một ngày (kiêm nhiệm tính riêng). Thứ tự: chỉ số (chưa đáp ứng tô đỏ) +
 * thước tỉ lệ đáp ứng → ma trận người × loại chứng chỉ, người CHƯA đáp ứng lên đầu (việc Nhân sự cần xử lý).
 */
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
  const rows = [...(data?.rows ?? [])].sort((a, b) => Number(a.qualified) - Number(b.qualified));
  const total = data ? data.qualified + data.notQualified : 0;
  return (
    <ReportShell icon={<SafetyCertificateOutlined />} title={tx.nav2.competency} description={tx.reportKit.desc.competency} error={q.error}
      filters={(
        <>
          <span className="ems-filter-label">{tx.cer.on}</span>
          <DatePicker format="DD/MM/YYYY" value={on} onChange={(d) => d && setOn(d)} allowClear={false} />
          <Select allowClear showSearch filterOption={filterOption} placeholder={tx.employee.department} style={{ width: 240 }} options={departments.options}
            value={departmentId} onChange={setDepartmentId} />
        </>
      )}
      actions={<ReportFileButtons path="/api/v1/Employee_Credential/Report" params={{ On: toDateOnly(on) ?? undefined, Department_ID: departmentId }} name="ma-tran-dap-ung" />}
      footer={data && `${tx.cer.basis}: ${data.basis} · ${formatDateTime(data.generatedAt)}`}>
      {data && (
        <Row gutter={[16, 16]}>
          <Col xs={24} xl={14}>
            <KpiGrid items={[
              { label: tx.cer.qualified, value: data.qualified, icon: <CheckCircleOutlined />, tone: 'good' },
              { label: tx.cer.notQualified, value: data.notQualified, icon: <CloseCircleOutlined />, tone: toneIf(data.notQualified, 'danger') },
              { label: tx.reportKit.qualifiedRate, value: total > 0 ? `${Math.round((data.qualified / total) * 100)}%` : '—', icon: <SafetyCertificateOutlined /> },
            ]} />
          </Col>
          <Col xs={24} xl={10}>
            <ChartCard title={tx.reportKit.qualifiedRate}>
              <RatioStat label={tx.cer.qualified} part={data.qualified} total={total} warnBelow={0.9} />
            </ChartCard>
          </Col>
        </Row>
      )}
      <ReportSection title={tx.reportKit.detail}>
        <ClientTable
          rowKey={(r) => `${r.employeeId}-${r.positionId}`}
          size="small"
          loading={q.isFetching}
          dataSource={rows}
          pageSize={50}
          scroll={{ x: 800 + typeCodes.length * 120 }}
          columns={[
            { title: tx.common.code, dataIndex: 'employeeCode', width: 100, fixed: 'left' },
            { title: tx.cer.employee, dataIndex: 'employeeName', width: 180, fixed: 'left' },
            { title: tx.cer.position, dataIndex: 'positionId', width: 180, render: (id: string, r) => `${positions.name(id)}${r.isPrimary ? '' : tx.shared.concurrent}` },
            { title: tx.cer.qualified, dataIndex: 'qualified', width: 100, render: (b: boolean) => (b ? <Tag color="green">{tx.common.yes}</Tag> : <Tag color="red">{tx.common.no}</Tag>) },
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
      </ReportSection>
    </ReportShell>
  );
}
