import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, DatePicker, Descriptions, Drawer, Form, Input, Select, Space, Table } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDateTime, toIsoOffset } from '@/shared/dates';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { filterOption, useEquipmentOptions, useUserOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, useOpenParam } from '@/shared/PageParts';
import { uuidRule } from '@/shared/pickers';
import { ResourceSelect } from '@/shared/ResourceSelect';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { useUrlFilters, ViewFilterTag } from '@/shared/urlFilters';
import { ActionFormModal, ActionsTable } from './ActionsPage';

type Incident = Schemas['IncidentDto'];
type IncStatus = 'Reported' | 'Investigating' | 'Pending_Confirmation' | 'Resolved' | 'Closed' | 'Cancelled';
const required = [{ required: true, message: vi.common.required }];

interface IncidentValues { equipmentId: string | null; caseId: string | null; occurredAt: Dayjs; description: string; impact: string; initialResponse: string }

function IncidentFields({ create }: { create: boolean }) {
  const equipment = useEquipmentOptions();
  return (
    <>
      {create && <Form.Item name="equipmentId" label={vi.eqc.equipment}><Select allowClear showSearch filterOption={filterOption} options={equipment.options} /></Form.Item>}
      {create && <Form.Item name="caseId" label={vi.rsk.fromCase} rules={[uuidRule]}><ResourceSelect type="Case" /></Form.Item>}
      <Form.Item name="occurredAt" label={vi.rsk.occurredAt} rules={required}><DatePicker showTime={{ format: 'HH:mm' }} format="DD/MM/YYYY HH:mm" /></Form.Item>
      <Form.Item name="description" label={vi.rsk.description} rules={required}><Input.TextArea rows={3} /></Form.Item>
      <Form.Item name="impact" label={vi.rsk.impact} rules={required}><Input.TextArea rows={2} /></Form.Item>
      <Form.Item name="initialResponse" label={vi.rsk.initialResponse} rules={required}><Input.TextArea rows={2} /></Form.Item>
    </>
  );
}

/** UI-RSK-02, FR-RSK-004/005, SQ10: sự cố – ghi nhận, điều tra, phân tích nguyên nhân gốc, xác nhận (người khác), đóng. */
export function IncidentsPage() {
  const { can } = useAuth();
  const list = useListState();
  const equipment = useEquipmentOptions();
  const [status, setStatus] = useState<IncStatus>();
  const url = useUrlFilters();
  const [occurredFrom, setOccurredFrom] = useState(() => url.get('Occurred_From'));
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  useEffect(() => { if (openId) { setViewing(openId); clearOpen(); } /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [openId]);
  const q = useQuery({
    queryKey: ['incident', 'list', list.query, status, occurredFrom],
    queryFn: () => unwrap(api.GET('/api/v1/Incident', {
      params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(occurredFrom ? { Occurred_From: occurredFrom } : {}) } },
    })),
  });
  return (
    <Card title={vi.rsk.incidents}>
      <ViewFilterTag view={occurredFrom ? 'This_Month' : undefined} onClear={() => { setOccurredFrom(undefined); url.clear('Occurred_From'); list.resetPage(); }} />
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Incident" exportParams={{ ...list.query, Status: status, Occurred_From: occurredFrom }}
        onCreate={can(P.incident.report) ? () => setCreating(true) : undefined}
        filters={<Select allowClear placeholder={vi.common.status} style={{ width: 180 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
          options={statusOptions(['Reported', 'Investigating', 'Pending_Confirmation', 'Resolved', 'Closed', 'Cancelled'])} />}
      />
      <Table<Incident> rowKey="id" loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.rsk.occurredAt, dataIndex: 'occurredAt', width: 150, render: formatDateTime },
          { title: vi.rsk.description, dataIndex: 'description', ellipsis: true },
          { title: vi.eqc.equipment, dataIndex: 'equipmentId', render: (id: string | null) => equipment.name(id) },
          { title: vi.common.status, dataIndex: 'status', width: 160, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, i) => <Button size="small" onClick={() => setViewing(i.id)}>{vi.common.detail}</Button> },
        ], q.data)} />
      <FormModal<IncidentValues>
        open={creating}
        width={720}
        title={`${vi.common.create} ${vi.rsk.incidents.toLowerCase()}`}
        initialValues={{ occurredAt: dayjs() }}
        onSubmit={async (v) => {
          const r = await unwrap(api.POST('/api/v1/Incident', {
            body: { equipmentId: v.equipmentId ?? null, caseId: v.caseId || null, occurredAt: toIsoOffset(v.occurredAt) ?? '', description: v.description, impact: v.impact, initialResponse: v.initialResponse },
          }));
          setViewing(r.incident.id);
        }}
        invalidate={[['incident']]}
        onClose={() => setCreating(false)}
      >
        <IncidentFields create />
      </FormModal>
      <IncidentDrawer incidentId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

type Modal = 'edit' | 'analysis' | 'return' | 'cancel' | 'action' | null;

function IncidentDrawer({ incidentId, onClose }: { incidentId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const users = useUserOptions();
  const [modal, setModal] = useState<Modal>(null);
  const key = ['incident', 'detail', incidentId];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Incident/{id}', { params: { path: { id: incidentId! } } })), enabled: incidentId !== null });
  const d = q.data;
  const i = d?.incident;
  const tag = i ? ifMatch(i.rowVersion) : undefined;
  const act = useApiMutation(
    async (action: 'Investigate' | 'Confirm' | 'Close'): Promise<unknown> => {
      const opts = { params: { path: { id: i!.id } }, headers: tag };
      if (action === 'Investigate') return unwrap(api.POST('/api/v1/Incident/{id}/Investigate', opts));
      if (action === 'Confirm') return unwrap(api.POST('/api/v1/Incident/{id}/Confirm', opts));
      return unwrap(api.POST('/api/v1/Incident/{id}/Close', opts));
    },
    { invalidate: [['incident']] },
  );
  const manage = can(P.incident.manage);
  const close = () => setModal(null);
  return (
    <Drawer open={incidentId !== null} onClose={onClose} width={960} destroyOnHidden title={i ? `${vi.rsk.incidents} · ${formatDateTime(i.occurredAt)}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {i && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={vi.common.status}><StatusTag status={i.status} /></Descriptions.Item>
            <Descriptions.Item label={vi.labels.nguoiGhiNhan}>{users.name(d.reportedByUserId)}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.description} span={2}>{d.content.description}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.impact} span={2}>{d.content.impact}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.initialResponse} span={2}>{d.content.initialResponse}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.rootCause} span={2}>{d.analysis?.rootCause}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.conclusion} span={2}>{d.analysis?.conclusion}</Descriptions.Item>
          </Descriptions>
          <Space wrap>
            {manage && i.status === 'Reported' && <Button size="small" onClick={() => setModal('edit')}>{vi.common.edit}</Button>}
            {manage && i.status === 'Reported' && <ConfirmButton title={`${vi.rsk.investigate}?`} onConfirm={() => act.mutate('Investigate')}>{vi.rsk.investigate}</ConfirmButton>}
            {manage && i.status === 'Investigating' && <Button size="small" type="primary" onClick={() => setModal('analysis')}>{vi.rsk.analysis}</Button>}
            {can(P.incident.confirm) && i.status === 'Pending_Confirmation' && (
              <>
                <ConfirmButton title={vi.rsk.confirmHint} onConfirm={() => act.mutate('Confirm')}>{vi.rsk.confirm}</ConfirmButton>
                <Button size="small" onClick={() => setModal('return')}>{vi.rsk.returnBack}</Button>
              </>
            )}
            {manage && i.status === 'Resolved' && <ConfirmButton title={`${vi.pur.close}?`} onConfirm={() => act.mutate('Close')}>{vi.pur.close}</ConfirmButton>}
            {can(P.correctiveAction.manage) && !['Closed', 'Cancelled'].includes(i.status) && <Button size="small" onClick={() => setModal('action')}>{vi.common.create} {vi.rsk.actions.toLowerCase()}</Button>}
            {manage && i.status === 'Reported' && <Button size="small" danger onClick={() => setModal('cancel')}>{vi.shared.cancel}</Button>}
          </Space>
          <ActionsTable rows={d.actions} />
          <FormModal<IncidentValues> open={modal === 'edit'} width={720} title={vi.common.edit}
            initialValues={{ occurredAt: dayjs(i.occurredAt), description: d.content.description, impact: d.content.impact, initialResponse: d.content.initialResponse }}
            onSubmit={(v) => unwrap(api.PATCH('/api/v1/Incident/{id}', { params: { path: { id: i.id } }, body: { occurredAt: toIsoOffset(v.occurredAt) ?? '', description: v.description, impact: v.impact, initialResponse: v.initialResponse }, headers: tag }))}
            invalidate={[['incident']]} onClose={close}>
            <IncidentFields create={false} />
          </FormModal>
          <FormModal<Schemas['SubmitAnalysisRequest']> open={modal === 'analysis'} title={vi.rsk.analysis}
            extra={<Alert type="info" showIcon message={vi.labels.canVanBanBangChungDoc} style={{ marginBottom: 12 }} />}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Incident/{id}/Submit_Analysis', { params: { path: { id: i.id } }, body: v, headers: tag }))}
            invalidate={[['incident']]} onClose={close}>
            <Form.Item name="rootCause" label={vi.rsk.rootCause} rules={required}><Input.TextArea rows={3} /></Form.Item>
            <Form.Item name="conclusion" label={vi.rsk.conclusion} rules={required}><Input.TextArea rows={3} /></Form.Item>
          </FormModal>
          <ReasonModal open={modal === 'return'} title={vi.rsk.returnBack}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Incident/{id}/Return', { params: { path: { id: i.id } }, body: { reason }, headers: tag }))} invalidate={[['incident']]} onClose={close} />
          <ReasonModal open={modal === 'cancel'} title={vi.shared.cancel}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Incident/{id}/Cancel', { params: { path: { id: i.id } }, body: { reason }, headers: tag }))} invalidate={[['incident']]} onClose={close} />
          <ActionFormModal open={modal === 'action'} defaults={{ incidentId: i.id }} onClose={close} />
        </Space>
      )}
    </Drawer>
  );
}
