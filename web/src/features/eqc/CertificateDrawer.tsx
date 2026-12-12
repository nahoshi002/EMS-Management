import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Descriptions, Drawer, Form, Input, Select, Space, Tabs, Typography } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, formatDateTime } from '@/shared/dates';
import { shortId } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useEquipmentOptions } from '@/shared/lookups';
import { DocumentVersionSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { CertificateFormModal, type Certificate } from './CertificateForm';
import { WorkflowProgressLine } from '@/shared/WorkflowProgress';
import { SubmitButton } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Scope = Schemas['EquipmentCertificateScopeDto'];
type ScopeValues = Schemas['SaveCertificateScopeRequest'];


/** Hiệu lực hiển thị theo cách tính (ngày hoặc thời điểm). */
export function validity(c: Certificate): string {
  if (c.timeBasis === 'Exact_Time') return `${formatDateTime(c.validFromAt)} → ${c.noExpiry ? tx.shared.noExpiry : formatDateTime(c.validUntilAt)}`;
  return `${formatDate(c.validFrom)} → ${c.noExpiry ? tx.shared.noExpiry : formatDate(c.validTo)}`;
}

/** API-EQC-03..09, SQ05: chi tiết giấy, phạm vi, tệp bằng chứng, xác minh, trình duyệt, thu hồi, gia hạn. */
export function CertificateDrawer({ certificateId, onClose }: { certificateId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const equipment = useEquipmentOptions();
  const [editing, setEditing] = useState(false);
  const [renewing, setRenewing] = useState(false);
  const [verifying, setVerifying] = useState(false);
  const [revoking, setRevoking] = useState(false);
  const [cancelling, setCancelling] = useState(false);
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
  // B8: chỉ giấy nháp đã bị từ chối (xác minh) hoặc không được chấp nhận mới hủy được hồ sơ.
  const cancellable = isDraft && (c?.verificationStatus === 'Rejected' || c?.acceptanceResult === 'Not_Accepted');

  const submit = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Equipment_Certificate/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [['certificate'], ['workflowTask'], ['workflowProgress']], success: tx.common.submitted },
  );

  return (
    <Drawer open={certificateId !== null} onClose={onClose} width={960} destroyOnHidden
      title={c ? `${tx.eqc.kinds[c.kind] ?? c.kind} ${c.number} · ${equipment.name(c.equipmentId)}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {c && q.data && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={tx.eqc.equipment}>{equipment.name(c.equipmentId)}</Descriptions.Item>
            <Descriptions.Item label={tx.eqc.kind}>{tx.eqc.kinds[c.kind] ?? c.kind}</Descriptions.Item>
            <Descriptions.Item label={tx.shared.issuer}>{c.issuer}</Descriptions.Item>
            <Descriptions.Item label={tx.eqc.performedDate}>{formatDate(c.performedDate)}</Descriptions.Item>
            <Descriptions.Item label={tx.eqc.issuedDate}>{formatDate(c.issuedDate)}</Descriptions.Item>
            <Descriptions.Item label={tx.eqc.timeBasis}>{tx.eqc.timeBases[c.timeBasis] ?? c.timeBasis}</Descriptions.Item>
            <Descriptions.Item label={tx.shared.validFrom} span={2}>{validity(c)}</Descriptions.Item>
            <Descriptions.Item label={tx.eqc.previous}>{c.previousCertificateId ? shortId(c.previousCertificateId) : '—'}</Descriptions.Item>
            <Descriptions.Item label={tx.eqc.verification}><StatusTag status={c.verificationStatus} /></Descriptions.Item>
            <Descriptions.Item label={tx.eqc.acceptance}><StatusTag status={c.acceptanceResult} /></Descriptions.Item>
            <Descriptions.Item label={tx.eqc.lifecycle}><StatusTag status={c.lifecycleStatus} /></Descriptions.Item>
          </Descriptions>
          <WorkflowProgressLine resourceType="Equipment_Certificate" resourceId={c.id} />

          <Space wrap>
            {isDraft && can(P.certificate.update) && <Button size="small" onClick={() => setEditing(true)}>{tx.common.edit}</Button>}
            {isDraft && can(P.certificate.verify) && <Button size="small" onClick={() => setVerifying(true)}>{tx.eqc.verify}</Button>}
            {isDraft && can(P.certificate.submit) && (
              <SubmitButton resourceType="Equipment_Certificate" onConfirm={() => submit.mutate(c.id)} />
            )}
            {cancellable && can(P.certificate.update) && (
              <Button size="small" danger onClick={() => setCancelling(true)}>{tx.eqc.cancelRecord}</Button>
            )}
            {c.lifecycleStatus === 'Active' && can(P.certificate.revoke) && (
              <Button size="small" danger onClick={() => setRevoking(true)}>{tx.eqc.revoke}</Button>
            )}
            {c.lifecycleStatus !== 'Draft' && can(P.certificate.create) && (
              <Button size="small" onClick={() => setRenewing(true)}>{tx.eqc.renew}</Button>
            )}
          </Space>
          {!isDraft && <Alert type="info" showIcon message={tx.eqc.draftOnly} />}

          <Tabs
            items={[
              {
                key: 'scopes',
                label: tx.eqc.scopes,
                children: (
                  <>
                    {isDraft && can(P.certificate.update) && (
                      <Button style={{ marginBottom: 12 }} onClick={() => setScope(null)}>{tx.eqc.addScope}</Button>
                    )}
                    <ClientTable<Scope>
                      rowKey="id"
                      size="small"
                      dataSource={q.data.scopes}
                      columns={[
                        { title: tx.eqc.parameter, dataIndex: 'parameter' },
                        { title: tx.eqc.range, dataIndex: 'range' },
                        { title: tx.eqc.unit, dataIndex: 'unit', width: 100 },
                        { title: tx.eqc.assessment, dataIndex: 'assessment' },
                        {
                          title: '',
                          width: 80,
                          render: (_, s) => isDraft && can(P.certificate.update) && <Button size="small" onClick={() => setScope(s)}>{tx.common.edit}</Button>,
                        },
                      ]}
                    />
                  </>
                ),
              },
              {
                key: 'evidence',
                label: tx.eqc.evidence,
                children: (
                  <>
                    {isDraft && can(P.certificate.update) && (
                      <Button style={{ marginBottom: 12 }} onClick={() => setAttaching(true)}>{tx.eqc.addEvidence}</Button>
                    )}
                    <ClientTable
                      rowKey="id"
                      size="small"
                      dataSource={q.data.documents}
                      columns={[
                        { title: tx.shared.documentVersion, dataIndex: 'documentVersionId', render: (id: string) => <Typography.Text code>{id}</Typography.Text> },
                        { title: tx.common.createdAt, dataIndex: 'createdAt', width: 160, render: formatDateTime },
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
            title={tx.eqc.verify}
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
            <Form.Item name="verificationStatus" label={tx.eqc.verification} rules={required}>
              <Select options={['Verified', 'Needs_Info', 'Rejected'].map((s) => ({ value: s, label: tx.status[s] }))} />
            </Form.Item>
            <Form.Item name="acceptanceResult" label={tx.eqc.acceptance} rules={required}>
              <Select options={['Accepted', 'Not_Accepted', 'Pending'].map((s) => ({ value: s, label: tx.status[s] }))} />
            </Form.Item>
            <Form.Item name="note" label={tx.shared.note}>
              <Input.TextArea rows={3} />
            </Form.Item>
          </FormModal>
          <ReasonModal
            open={revoking}
            title={tx.eqc.revoke}
            extra={<Alert type="warning" showIcon message={tx.labels.thuHoiCoHieuLucNgay} style={{ marginBottom: 12 }} />}
            onSubmit={(reason) =>
              unwrap(api.POST('/api/v1/Equipment_Certificate/{id}/Revoke', { params: { path: { id: c.id } }, body: { reason }, headers: ifMatch(c.rowVersion) }))
            }
            invalidate={[['certificate']]}
            onClose={() => setRevoking(false)}
          />
          <FormModal<{ reason?: string }>
            open={cancelling}
            title={`${tx.eqc.cancelRecord} ${c.number}`}
            okText={tx.eqc.cancelRecord}
            danger
            success={tx.eqc.cancelled}
            extra={<Alert type="warning" showIcon message={tx.eqc.cancelRecordHint} style={{ marginBottom: 12 }} />}
            onSubmit={(v) =>
              unwrap(api.POST('/api/v1/Equipment_Certificate/{id}/Cancel', {
                params: { path: { id: c.id } }, body: { reason: v.reason?.trim() || null }, headers: ifMatch(c.rowVersion),
              }))
            }
            invalidate={[['certificate']]}
            onClose={() => setCancelling(false)}
          >
            <Form.Item name="reason" label={tx.eqc.cancelReason} rules={[{ max: 1000 }]}><Input.TextArea rows={3} /></Form.Item>
          </FormModal>
          <FormModal<ScopeValues>
            open={scope !== undefined}
            title={scope ? `${tx.common.edit} ${scope.parameter}` : tx.eqc.addScope}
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
            <Form.Item name="parameter" label={tx.eqc.parameter} rules={required}><Input /></Form.Item>
            <Form.Item name="range" label={tx.eqc.range}><Input /></Form.Item>
            <Form.Item name="unit" label={tx.eqc.unit}><Input /></Form.Item>
            <Form.Item name="assessment" label={tx.eqc.assessment} rules={required}><Input /></Form.Item>
          </FormModal>
          <FormModal<{ documentVersionId: string }>
            open={attaching}
            title={tx.eqc.addEvidence}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Equipment_Certificate/{id}/Documents', { params: { path: { id: c.id } }, body: v }))}
            invalidate={[key]}
            onClose={() => setAttaching(false)}
          >
            <Form.Item name="documentVersionId" label={tx.shared.documentVersion} rules={required}>
              <DocumentVersionSelect />
            </Form.Item>
          </FormModal>
        </>
      )}
    </Drawer>
  );
}
