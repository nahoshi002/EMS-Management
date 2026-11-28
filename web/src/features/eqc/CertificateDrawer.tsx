import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Descriptions, Drawer, Form, Input, Select, Space, Table, Tabs, Typography } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDate, formatDateTime } from '@/shared/dates';
import { shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useEquipmentOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { DocumentVersionSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { CertificateFormModal, type Certificate } from './CertificateForm';
import { WorkflowProgressLine } from '@/shared/WorkflowProgress';

type Scope = Schemas['EquipmentCertificateScopeDto'];
type ScopeValues = Schemas['SaveCertificateScopeRequest'];

const required = [{ required: true, message: vi.common.required }];

/** Hiệu lực hiển thị theo cách tính (ngày hoặc thời điểm). */
export function validity(c: Certificate): string {
  if (c.timeBasis === 'Exact_Time') return `${formatDateTime(c.validFromAt)} → ${c.noExpiry ? vi.shared.noExpiry : formatDateTime(c.validUntilAt)}`;
  return `${formatDate(c.validFrom)} → ${c.noExpiry ? vi.shared.noExpiry : formatDate(c.validTo)}`;
}

/** API-EQC-03..09, SQ05: chi tiết giấy, phạm vi, tệp bằng chứng, xác minh, trình duyệt, thu hồi, gia hạn. */
export function CertificateDrawer({ certificateId, onClose }: { certificateId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const equipment = useEquipmentOptions();
  const [editing, setEditing] = useState(false);
  const [renewing, setRenewing] = useState(false);
  const [verifying, setVerifying] = useState(false);
  const [revoking, setRevoking] = useState(false);
  const [scope, setScope] = useState<Scope | null | undefined>(undefined);
  const [attaching, setAttaching] = useState(false);
  const key = ['certificate', 'detail', certificateId];

  const q = useQuery({
    queryKey: key,
    queryFn: () => unwrap(api.GET('/api/v1/Equipment_Certificate/{id}', { params: { path: { id: certificateId! } } })),
    enabled: certificateId !== null,
  });
  const c = q.data?.certificate;
  const isDraft = c?.lifecycleStatus === 'Draft';

  const submit = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Equipment_Certificate/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [['certificate'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );

  return (
    <Drawer open={certificateId !== null} onClose={onClose} width={960} destroyOnHidden
      title={c ? `${vi.eqc.kinds[c.kind] ?? c.kind} ${c.number} · ${equipment.name(c.equipmentId)}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {c && q.data && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={vi.eqc.equipment}>{equipment.name(c.equipmentId)}</Descriptions.Item>
            <Descriptions.Item label={vi.eqc.kind}>{vi.eqc.kinds[c.kind] ?? c.kind}</Descriptions.Item>
            <Descriptions.Item label={vi.shared.issuer}>{c.issuer}</Descriptions.Item>
            <Descriptions.Item label={vi.eqc.performedDate}>{formatDate(c.performedDate)}</Descriptions.Item>
            <Descriptions.Item label={vi.eqc.issuedDate}>{formatDate(c.issuedDate)}</Descriptions.Item>
            <Descriptions.Item label={vi.eqc.timeBasis}>{vi.eqc.timeBases[c.timeBasis] ?? c.timeBasis}</Descriptions.Item>
            <Descriptions.Item label={vi.shared.validFrom} span={2}>{validity(c)}</Descriptions.Item>
            <Descriptions.Item label={vi.eqc.previous}>{c.previousCertificateId ? shortId(c.previousCertificateId) : '—'}</Descriptions.Item>
            <Descriptions.Item label={vi.eqc.verification}><StatusTag status={c.verificationStatus} /></Descriptions.Item>
            <Descriptions.Item label={vi.eqc.acceptance}><StatusTag status={c.acceptanceResult} /></Descriptions.Item>
            <Descriptions.Item label={vi.eqc.lifecycle}><StatusTag status={c.lifecycleStatus} /></Descriptions.Item>
          </Descriptions>
          <WorkflowProgressLine resourceType="Equipment_Certificate" resourceId={c.id} />

          <Space wrap>
            {isDraft && can(P.certificate.update) && <Button size="small" onClick={() => setEditing(true)}>{vi.common.edit}</Button>}
            {isDraft && can(P.certificate.verify) && <Button size="small" onClick={() => setVerifying(true)}>{vi.eqc.verify}</Button>}
            {isDraft && can(P.certificate.submit) && (
              <ConfirmButton title={vi.common.submitConfirm} onConfirm={() => submit.mutate(c.id)}>{vi.common.submit}</ConfirmButton>
            )}
            {c.lifecycleStatus === 'Active' && can(P.certificate.revoke) && (
              <Button size="small" danger onClick={() => setRevoking(true)}>{vi.eqc.revoke}</Button>
            )}
            {c.lifecycleStatus !== 'Draft' && can(P.certificate.create) && (
              <Button size="small" onClick={() => setRenewing(true)}>{vi.eqc.renew}</Button>
            )}
          </Space>
          {!isDraft && <Alert type="info" showIcon message={vi.eqc.draftOnly} />}

          <Tabs
            items={[
              {
                key: 'scopes',
                label: vi.eqc.scopes,
                children: (
                  <>
                    {isDraft && can(P.certificate.update) && (
                      <Button style={{ marginBottom: 12 }} onClick={() => setScope(null)}>{vi.eqc.addScope}</Button>
                    )}
                    <Table<Scope>
                      rowKey="id"
                      size="small"
                      dataSource={q.data.scopes}
                      pagination={false}
                      columns={[
                        { title: vi.eqc.parameter, dataIndex: 'parameter' },
                        { title: vi.eqc.range, dataIndex: 'range' },
                        { title: vi.eqc.unit, dataIndex: 'unit', width: 100 },
                        { title: vi.eqc.assessment, dataIndex: 'assessment' },
                        {
                          title: '',
                          width: 80,
                          render: (_, s) => isDraft && can(P.certificate.update) && <Button size="small" onClick={() => setScope(s)}>{vi.common.edit}</Button>,
                        },
                      ]}
                    />
                  </>
                ),
              },
              {
                key: 'evidence',
                label: vi.eqc.evidence,
                children: (
                  <>
                    {isDraft && can(P.certificate.update) && (
                      <Button style={{ marginBottom: 12 }} onClick={() => setAttaching(true)}>{vi.eqc.addEvidence}</Button>
                    )}
                    <Table
                      rowKey="id"
                      size="small"
                      dataSource={q.data.documents}
                      pagination={false}
                      columns={[
                        { title: vi.shared.documentVersion, dataIndex: 'documentVersionId', render: (id: string) => <Typography.Text code>{id}</Typography.Text> },
                        { title: vi.common.createdAt, dataIndex: 'createdAt', width: 160, render: formatDateTime },
                      ]}
                    />
                  </>
                ),
              },
            ]}
          />
        </Space>
      )}

      {c && (
        <>
          <CertificateFormModal open={editing} entity={c} onClose={() => setEditing(false)} />
          <CertificateFormModal
            open={renewing}
            defaults={{ equipmentId: c.equipmentId, kind: c.kind as 'Inspection' | 'Calibration', timeBasis: c.timeBasis as 'Date_Only' | 'Exact_Time', previousCertificateId: c.id, issuer: c.issuer }}
            onClose={() => setRenewing(false)}
          />
          <FormModal<{ verificationStatus: string; acceptanceResult: string; note: string | null }>
            open={verifying}
            title={vi.eqc.verify}
            initialValues={{ verificationStatus: 'Verified', acceptanceResult: 'Accepted' }}
            onSubmit={(v) =>
              unwrap(api.POST('/api/v1/Equipment_Certificate/{id}/Verify', {
                params: { path: { id: c.id } },
                body: { ...v, note: v.note || null },
                headers: ifMatch(c.rowVersion),
              }))
            }
            invalidate={[['certificate']]}
            onClose={() => setVerifying(false)}
          >
            <Form.Item name="verificationStatus" label={vi.eqc.verification} rules={required}>
              <Select options={['Verified', 'Needs_Info', 'Rejected'].map((s) => ({ value: s, label: vi.status[s] }))} />
            </Form.Item>
            <Form.Item name="acceptanceResult" label={vi.eqc.acceptance} rules={required}>
              <Select options={['Accepted', 'Not_Accepted', 'Pending'].map((s) => ({ value: s, label: vi.status[s] }))} />
            </Form.Item>
            <Form.Item name="note" label={vi.shared.note}>
              <Input.TextArea rows={3} />
            </Form.Item>
          </FormModal>
          <ReasonModal
            open={revoking}
            title={vi.eqc.revoke}
            extra={<Alert type="warning" showIcon message={vi.labels.thuHoiCoHieuLucNgay} style={{ marginBottom: 12 }} />}
            onSubmit={(reason) =>
              unwrap(api.POST('/api/v1/Equipment_Certificate/{id}/Revoke', { params: { path: { id: c.id } }, body: { reason }, headers: ifMatch(c.rowVersion) }))
            }
            invalidate={[['certificate']]}
            onClose={() => setRevoking(false)}
          />
          <FormModal<ScopeValues>
            open={scope !== undefined}
            title={scope ? `${vi.common.edit} ${scope.parameter}` : vi.eqc.addScope}
            initialValues={scope ? { parameter: scope.parameter, range: scope.range, unit: scope.unit, assessment: scope.assessment } : undefined}
            onSubmit={(v) => {
              const body = { ...v, range: v.range || null, unit: v.unit || null };
              return scope
                ? unwrap(api.PATCH('/api/v1/Equipment_Certificate/{id}/Scopes/{scopeId}', {
                    params: { path: { id: c.id, scopeId: scope.id } }, body, headers: ifMatch(scope.rowVersion),
                  }))
                : unwrap(api.POST('/api/v1/Equipment_Certificate/{id}/Scopes', { params: { path: { id: c.id } }, body }));
            }}
            invalidate={[key]}
            onClose={() => setScope(undefined)}
          >
            <Form.Item name="parameter" label={vi.eqc.parameter} rules={required}><Input /></Form.Item>
            <Form.Item name="range" label={vi.eqc.range}><Input /></Form.Item>
            <Form.Item name="unit" label={vi.eqc.unit}><Input /></Form.Item>
            <Form.Item name="assessment" label={vi.eqc.assessment} rules={required}><Input /></Form.Item>
          </FormModal>
          <FormModal<{ documentVersionId: string }>
            open={attaching}
            title={vi.eqc.addEvidence}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Equipment_Certificate/{id}/Documents', { params: { path: { id: c.id } }, body: v }))}
            invalidate={[key]}
            onClose={() => setAttaching(false)}
          >
            <Form.Item name="documentVersionId" label={vi.shared.documentVersion} rules={required}>
              <DocumentVersionSelect />
            </Form.Item>
          </FormModal>
        </>
      )}
    </Drawer>
  );
}
