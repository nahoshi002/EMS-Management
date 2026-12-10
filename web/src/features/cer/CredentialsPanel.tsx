import { ReloadOutlined, PlusOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Checkbox, Col, DatePicker, Descriptions, Drawer, Form, Input, Row, Select, Space, Tag, type FormInstance } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, formatDateTime, fromDateOnly, toDateOnly } from '@/shared/dates';
import { shortId } from '@/shared/format';
import { FormModal } from '@/shared/FormModal';
import { filterOption, useCredentialTypeOptions, useUserOptions } from '@/shared/lookups';
import { EmployeeName } from '@/shared/EmployeeName';
import { ConfirmButton, ExportButton } from '@/shared/PageParts';
import { DocumentSelect, EmployeeSelect } from '@/shared/pickers';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Credential = Schemas['EmployeeCredentialDto'];
type CredStatus = 'Draft' | 'Pending' | 'Verified' | 'Rejected';

interface CredentialValues {
  employeeId: string | null;
  credentialTypeId: string;
  number: string;
  issuer: string;
  validFrom: Dayjs | null;
  validTo: Dayjs | null;
  noExpiry: boolean;
  documentId: string | null;
}


const details = (v: CredentialValues) => ({
  number: v.number,
  issuer: v.issuer,
  validFrom: toDateOnly(v.validFrom) ?? '',
  validTo: v.noExpiry ? null : toDateOnly(v.validTo),
  noExpiry: v.noExpiry,
  documentId: v.documentId ?? null,
});

/** FR-CER-002..005: hồ sơ bằng cấp – lập nháp, nộp xác minh, xác minh có căn cứ, gia hạn = hồ sơ mới. */
export function CredentialsPanel({ employeeId, showEmployee = false, openId }: { employeeId?: string; showEmployee?: boolean; openId?: string | null }) {
  const { can } = useAuth();
  const types = useCredentialTypeOptions();
  const [status, setStatus] = useState<CredStatus>();
  const [filterEmployee, setFilterEmployee] = useState<string | null>(null);
  const url = useUrlFilters();
  // Thẻ trang chủ CER.Credentials_Expired (chỉ ở trang danh sách chung, không ở hồ sơ một nhân viên).
  const [expiredOnly, setExpiredOnly] = useState(() => showEmployee && url.flag('Expired_Only'));
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const effectiveEmployee = employeeId ?? filterEmployee ?? undefined;

  useEffect(() => {
    if (openId) setViewing(openId);
  }, [openId]);

  const q = useQuery({
    queryKey: ['credential', 'list', effectiveEmployee, status, expiredOnly],
    queryFn: () =>
      unwrap(api.GET('/api/v1/Employee_Credential', {
        params: { query: { ...(effectiveEmployee ? { Employee_ID: effectiveEmployee } : {}), ...(status ? { Status: status } : {}), ...(expiredOnly ? { Expired_Only: true } : {}) } },
      })),
  });

  return (
    <>
      <div className="ems-toolbar">
        <div className="ems-toolbar-filters">
          <ViewFilterTag view={expiredOnly ? 'Expired' : undefined} onClear={() => { setExpiredOnly(false); url.clear('Expired_Only'); }} />
          {!employeeId && (
            <div style={{ width: 260 }}>
              <EmployeeSelect value={filterEmployee} onChange={setFilterEmployee} />
            </div>
          )}
          <Select allowClear placeholder={tx.cer.verification} style={{ width: 170 }} value={status} onChange={setStatus}
            options={statusOptions(['Draft', 'Pending', 'Verified', 'Rejected'])} />
        </div>
        <div className="ems-toolbar-actions">
          <Button icon={<ReloadOutlined />} onClick={() => void q.refetch()}>{tx.common.reload}</Button>
          {showEmployee && <ExportButton type="Employee_Credential" params={{ Employee_ID: effectiveEmployee, Status: status, Expired_Only: expiredOnly || undefined }} />}
          {can(P.credential.create) && <Button type="primary" icon={<PlusOutlined />} onClick={() => setCreating(true)}>{tx.common.create}</Button>}
        </div>
      </div>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} style={{ marginBottom: 12 }} />}
      <ClientTable<Credential>
        rowKey="id"
        size="small"
        loading={q.isFetching}
        dataSource={q.data ?? []}
        pageSize={20}
        scroll={{ x: 900 }}
        columns={[
          ...(showEmployee || !employeeId ? [{ title: tx.cer.employee, dataIndex: 'employeeId', render: (id: string) => <EmployeeName id={id} /> }] : []),
          { title: tx.cer.credentialType, dataIndex: 'credentialTypeId', render: (id: string) => types.name(id) },
          { title: tx.shared.number, dataIndex: 'number', width: 130 },
          { title: tx.shared.issuer, dataIndex: 'issuer' },
          { title: tx.shared.validFrom, dataIndex: 'validFrom', width: 110, render: formatDate },
          { title: tx.shared.validTo, width: 120, render: (_: unknown, c: Credential) => (c.noExpiry ? tx.shared.noExpiry : formatDate(c.validTo)) },
          { title: tx.cer.verification, dataIndex: 'verificationStatus', width: 140, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_: unknown, c: Credential) => <Button size="small" onClick={() => setViewing(c.id)}>{tx.common.detail}</Button> },
        ]}
      />
      <CredentialFormModal open={creating} mode={{ kind: 'create', employeeId }} onClose={() => setCreating(false)} />
      <CredentialDrawer credentialId={viewing} onClose={() => setViewing(null)} onOpen={setViewing} />
    </>
  );
}

type FormMode = { kind: 'create'; employeeId?: string } | { kind: 'edit'; credential: Credential } | { kind: 'renew'; credential: Credential };

export function CredentialFormModal({ open, mode, onClose }: { open: boolean; mode: FormMode; onClose: () => void }) {
  const types = useCredentialTypeOptions();
  const initial: Partial<CredentialValues> =
    mode.kind === 'create'
      ? { employeeId: mode.employeeId ?? null, noExpiry: false }
      : {
          employeeId: mode.credential.employeeId,
          credentialTypeId: mode.credential.credentialTypeId,
          number: mode.kind === 'edit' ? mode.credential.number : '',
          issuer: mode.credential.issuer,
          validFrom: mode.kind === 'edit' ? fromDateOnly(mode.credential.validFrom) : null,
          validTo: mode.kind === 'edit' ? fromDateOnly(mode.credential.validTo) : null,
          noExpiry: mode.credential.noExpiry,
          documentId: mode.kind === 'edit' ? mode.credential.documentId : null,
        };
  const title = mode.kind === 'create' ? `${tx.common.create} ${tx.nav2.credentials.toLowerCase()}` : mode.kind === 'edit' ? tx.common.edit : tx.cer.renew;

  return (
    <FormModal<CredentialValues>
      open={open}
      width={680}
      title={title}
      initialValues={initial}
      extra={mode.kind === 'renew' ? <Alert type="info" showIcon message={tx.cer.renewHint} style={{ marginBottom: 12 }} /> : undefined}
      onSubmit={(v) => {
        if (mode.kind === 'create') {
          return unwrap(api.POST('/api/v1/Employee_Credential', { body: { employeeId: v.employeeId ?? null, credentialTypeId: v.credentialTypeId, ...details(v) } }));
        }
        if (mode.kind === 'edit') {
          return unwrap(api.PATCH('/api/v1/Employee_Credential/{id}', {
            params: { path: { id: mode.credential.id } }, body: details(v), headers: ifMatch(mode.credential.rowVersion),
          }));
        }
        return unwrap(api.POST('/api/v1/Employee_Credential/{id}/Renew', { params: { path: { id: mode.credential.id } }, body: details(v) }));
      }}
      invalidate={[['credential']]}
      onClose={onClose}
    >
      {(form) => <CredentialFields form={form} lockIdentity={mode.kind !== 'create' || !!mode.employeeId} typeOptions={types.options} />}
    </FormModal>
  );
}

function CredentialFields({ form, lockIdentity, typeOptions }: { form: FormInstance; lockIdentity: boolean; typeOptions: { value: string; label: string }[] }) {
  const noExpiry = Form.useWatch('noExpiry', form) as boolean | undefined;
  const subjectEmployee = Form.useWatch('employeeId', form) as string | null | undefined;
  return (
    <>
      <Form.Item name="employeeId" label={tx.cer.employee} extra={lockIdentity ? undefined : tx.cer.mine}>
        <EmployeeSelect disabled={lockIdentity} />
      </Form.Item>
      <Form.Item name="credentialTypeId" label={tx.cer.credentialType} rules={required}>
        <Select showSearch filterOption={filterOption} options={typeOptions} disabled={lockIdentity && !!form.getFieldValue('credentialTypeId')} />
      </Form.Item>
      <Row gutter={12}>
        <Col span={12}><Form.Item name="number" label={tx.shared.number} rules={required}><Input /></Form.Item></Col>
        <Col span={12}><Form.Item name="issuer" label={tx.shared.issuer} rules={required}><Input /></Form.Item></Col>
      </Row>
      <Row gutter={12}>
        <Col span={9}><Form.Item name="validFrom" label={tx.shared.validFrom} rules={required}><DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item></Col>
        <Col span={9}>
          <Form.Item name="validTo" label={tx.shared.validTo} rules={noExpiry ? [] : required}>
            <DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} disabled={!!noExpiry} />
          </Form.Item>
        </Col>
        <Col span={6}><Form.Item name="noExpiry" valuePropName="checked" label=" "><Checkbox>{tx.shared.noExpiry}</Checkbox></Form.Item></Col>
      </Row>
      <Form.Item name="documentId" label={tx.shared.document}><DocumentSelect context="CER.Credential" subject={{ employeeId: subjectEmployee }} /></Form.Item>
    </>
  );
}

function CredentialDrawer({ credentialId, onClose, onOpen }: { credentialId: string | null; onClose: () => void; onOpen: (id: string) => void }) {
  const { can } = useAuth();
  const users = useUserOptions();
  const [editing, setEditing] = useState(false);
  const [renewing, setRenewing] = useState(false);
  const [verifying, setVerifying] = useState(false);

  const q = useQuery({
    queryKey: ['credential', 'detail', credentialId],
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Credential/{id}', { params: { path: { id: credentialId! } } })),
    enabled: credentialId !== null,
  });
  const v = q.data;
  const c = v?.credential;

  const submit = useApiMutation(
    (x: Credential) => unwrap(api.POST('/api/v1/Employee_Credential/{id}/Submit', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['credential']], success: tx.common.submitted },
  );

  return (
    <Drawer open={credentialId !== null} onClose={onClose} width={860} destroyOnHidden title={c && v ? `${v.credentialTypeCode} · ${c.number}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {c && v && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={tx.cer.employee}><EmployeeName id={c.employeeId} /></Descriptions.Item>
            <Descriptions.Item label={tx.cer.credentialType}>{v.credentialTypeCode}</Descriptions.Item>
            <Descriptions.Item label={tx.shared.issuer}>{c.issuer}</Descriptions.Item>
            <Descriptions.Item label={tx.cer.verification}><StatusTag status={c.verificationStatus} /></Descriptions.Item>
            <Descriptions.Item label={tx.shared.validFrom}>{formatDate(c.validFrom)}</Descriptions.Item>
            <Descriptions.Item label={tx.shared.validTo}>{c.noExpiry ? tx.shared.noExpiry : formatDate(c.validTo)}</Descriptions.Item>
            <Descriptions.Item label={tx.cer.previous}>
              {v.previousCredentialId ? <a onClick={() => onOpen(v.previousCredentialId!)}>{shortId(v.previousCredentialId)}</a> : '—'}
            </Descriptions.Item>
            <Descriptions.Item label={tx.cer.renewed}>
              {v.renewedCredentialId ? <a onClick={() => onOpen(v.renewedCredentialId!)}>{shortId(v.renewedCredentialId)}</a> : '—'}
            </Descriptions.Item>
          </Descriptions>
          <Space wrap>
            {c.verificationStatus === 'Draft' && can(P.credential.create) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
            {c.verificationStatus === 'Draft' && can(P.credential.create) && (
              <ConfirmButton title={`${tx.cer.submitVerify}?`} onConfirm={() => submit.mutate(c)}>{tx.cer.submitVerify}</ConfirmButton>
            )}
            {c.verificationStatus === 'Pending' && can(P.credential.verify) && (
              <Button size="small" type="primary" onClick={() => setVerifying(true)}>{tx.cer.verify}</Button>
            )}
            {c.verificationStatus === 'Verified' && !v.renewedCredentialId && can(P.credential.create) && (
              <Button size="small" onClick={() => setRenewing(true)}>{tx.cer.renew}</Button>
            )}
          </Space>
          <ClientTable
            rowKey="id"
            size="small"
            title={() => tx.shared.history}
            dataSource={v.history}
            columns={[
              { title: tx.cer.conclusion, dataIndex: 'conclusion', width: 140, render: (s: string) => <Tag>{tx.cer.conclusions[s] ?? s}</Tag> },
              { title: tx.cer.basis, dataIndex: 'basis' },
              { title: tx.shared.user, dataIndex: 'verifierUserId', width: 160, render: (id: string) => users.name(id) || shortId(id) },
              { title: tx.common.createdAt, dataIndex: 'verifiedAt', width: 150, render: formatDateTime },
            ]}
          />
          <CredentialFormModal open={editing} mode={{ kind: 'edit', credential: c }} onClose={() => setEditing(false)} />
          <CredentialFormModal open={renewing} mode={{ kind: 'renew', credential: c }} onClose={() => setRenewing(false)} />
          <FormModal<{ conclusion: string; basis: string }>
            open={verifying}
            title={tx.cer.verify}
            extra={<Alert type="info" showIcon message={tx.labels.khongTuXacMinhHoSo} style={{ marginBottom: 12 }} />}
            initialValues={{ conclusion: 'Verified' }}
            onSubmit={(x) =>
              unwrap(api.POST('/api/v1/Employee_Credential/{id}/Verify', { params: { path: { id: c.id } }, body: x, headers: ifMatch(c.rowVersion) }))
            }
            invalidate={[['credential']]}
            onClose={() => setVerifying(false)}
          >
            <Form.Item name="conclusion" label={tx.cer.conclusion} rules={required}>
              <Select options={Object.entries(tx.cer.conclusions).map(([value, label]) => ({ value, label }))} />
            </Form.Item>
            <Form.Item name="basis" label={tx.cer.basis} rules={[{ required: true, whitespace: true, message: tx.common.required }]}>
              <Input.TextArea rows={3} />
            </Form.Item>
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}
