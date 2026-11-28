import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Descriptions, Drawer, Form, Select, Space, Tabs } from 'antd';
import { useState } from 'react';
import { api, ifMatch, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useEquipmentTypeOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { CertificatesTab } from '@/features/eqc/CertificatesTab';
import { AssignmentsTab, BookingsTab, EligibilityTab, MaintenanceTab } from './EquipmentTabs';
import { WorkflowProgressLine } from '@/shared/WorkflowProgress';

/** Chi tiết thiết bị và các nghiệp vụ gắn với thiết bị (CL07, SQ06). */
export function EquipmentDrawer({ equipmentId, onClose }: { equipmentId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const types = useEquipmentTypeOptions();
  const [changingStatus, setChangingStatus] = useState(false);

  const q = useQuery({
    queryKey: ['equipment', 'detail', equipmentId],
    queryFn: () => unwrap(api.GET('/api/v1/Equipment/{id}', { params: { path: { id: equipmentId! } } })),
    enabled: equipmentId !== null,
  });
  const e = q.data;

  const submit = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Equipment/{id}/Submit', { params: { path: { id } } })),
    { invalidate: [['equipment'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );
  const submitDisposal = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Equipment/{id}/Submit_Disposal', { params: { path: { id } } })),
    { invalidate: [['equipment'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );

  return (
    <Drawer open={equipmentId !== null} onClose={onClose} width={1000} destroyOnHidden title={e ? `${e.code} · ${e.name}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {e && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={vi.ast.type}>{types.name(e.typeId)}</Descriptions.Item>
            <Descriptions.Item label={vi.ast.model}>{e.model}</Descriptions.Item>
            <Descriptions.Item label={vi.ast.serial}>{e.serialNumber}</Descriptions.Item>
            <Descriptions.Item label={vi.ast.technicalStatus}>
              <StatusTag status={e.technicalStatus} />
            </Descriptions.Item>
            <Descriptions.Item label={vi.ast.lifecycleStatus}>
              <StatusTag status={e.lifecycleStatus} />
            </Descriptions.Item>
            <Descriptions.Item label={vi.common.updatedAt}>{formatDateTime(e.updatedAt ?? e.createdAt)}</Descriptions.Item>
          </Descriptions>
          <WorkflowProgressLine resourceType="Equipment" resourceId={e.id} />
          <Space wrap>
            {e.lifecycleStatus === 'Draft' && can(P.equipment.submit) && (
              <ConfirmButton title={vi.common.submitConfirm} onConfirm={() => submit.mutate(e.id)}>
                {vi.common.submit}
              </ConfirmButton>
            )}
            {e.lifecycleStatus === 'Active' && can(P.equipment.dispose) && (
              <ConfirmButton title={vi.ast.submitDisposalConfirm} danger onConfirm={() => submitDisposal.mutate(e.id)}>
                {vi.ast.submitDisposal}
              </ConfirmButton>
            )}
            {e.lifecycleStatus !== 'Disposed' && can(P.equipment.technicalStatus) && (
              <Button size="small" onClick={() => setChangingStatus(true)}>
                {vi.ast.changeTechnical}
              </Button>
            )}
          </Space>

          <Tabs
            items={[
              { key: 'assignments', label: vi.ast.assignments, children: <AssignmentsTab equipment={e} /> },
              { key: 'bookings', label: vi.ast.bookings, children: <BookingsTab equipment={e} /> },
              { key: 'maintenance', label: vi.ast.maintenance, children: <MaintenanceTab equipment={e} /> },
              ...(can(P.eligibility.evaluate) ? [{ key: 'eligibility', label: vi.ast.eligibility, children: <EligibilityTab equipment={e} /> }] : []),
              ...(can(P.certificate.read) ? [{ key: 'certificates', label: vi.ast.certificates, children: <CertificatesTab equipmentId={e.id} /> }] : []),
            ]}
          />
        </Space>
      )}

      <FormModal<{ status: string }>
        open={changingStatus}
        title={vi.ast.changeTechnical}
        initialValues={{ status: e?.technicalStatus }}
        onSubmit={(v) =>
          unwrap(api.POST('/api/v1/Equipment/{id}/Technical_Status', { params: { path: { id: e!.id } }, body: v, headers: ifMatch(e!.rowVersion) }))
        }
        invalidate={[['equipment']]}
        onClose={() => setChangingStatus(false)}
      >
        <Form.Item name="status" label={vi.ast.technicalStatus} rules={[{ required: true, message: vi.common.required }]}
          extra={vi.labels.khoiPhucVeHoatDongTot}>
          <Select options={statusOptions(['Operational', 'Faulty', 'Under_Maintenance'])} />
        </Form.Item>
      </FormModal>
    </Drawer>
  );
}
