import { AutoComplete, Button, Descriptions, Form, Select, Space, Tag } from 'antd';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api, unwrap, type Schemas } from '@/api/client';
import { formatDate, formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { EmployeeSelect, uuidRule } from '@/shared/pickers';
import { ResourceByTypeSelect } from '@/shared/ResourceSelect';
import { ResourceLink } from '@/shared/resourceLinks';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Sla = Schemas['CaseSlaDto'];
type Participant = Schemas['CaseParticipantDto'];
type CaseLink = Schemas['CaseLinkDto'];

function Due({ at, breached, done }: { at: string | null; breached: boolean; done: number | null }) {
  return (
    <Space size={4}>
      {formatDateTime(at)}
      {done !== null && <Tag color="green">{tx.misc.minutes(done)}</Tag>}
      {breached && <Tag color="red">{tx.cs.breached}</Tag>}
    </Space>
  );
}

/** FR-CASE-004/005: SLA theo lịch làm việc, tạm dừng khi chờ bổ sung; sự cố RSK phát sinh từ hồ sơ. */
export function CaseSlaTab({ sla, incidents }: { sla: Sla | null; incidents: Schemas['CaseIncidentView'][] }) {
  return (
    <Space direction="vertical" size="middle" style={{ width: '100%' }}>
      {sla === null ? <div>{tx.labels.chuaApDungChinhSachSla}</div> : (
        <>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={tx.labels.chinhSach}>{sla.policyCode} v{sla.policyVersion}</Descriptions.Item>
            <Descriptions.Item label={tx.common.status}>
              {sla.paused ? <Tag color="orange">{tx.cs.paused}</Tag> : sla.running ? <Tag color="blue">{tx.labels.dangChay}</Tag> : <Tag>{tx.labels.daDung}</Tag>}
            </Descriptions.Item>
            <Descriptions.Item label={tx.cs.responseDue}><Due at={sla.responseDueAt} breached={sla.responseBreached} done={sla.responseMinutes} /></Descriptions.Item>
            <Descriptions.Item label={tx.cs.resolutionDue}><Due at={sla.resolutionDueAt} breached={sla.resolutionBreached} done={sla.resolutionMinutes} /></Descriptions.Item>
            <Descriptions.Item label={tx.labels.mucTieuPhut}>{sla.responseTargetMinutes} / {sla.resolutionTargetMinutes}</Descriptions.Item>
            <Descriptions.Item label={tx.cs.elapsed}>{sla.elapsedMinutes} {tx.misc.paused(sla.pausedMinutes)}</Descriptions.Item>
          </Descriptions>
          <ClientTable size="small" rowKey="id" dataSource={sla.events} columns={[
            { title: tx.labels.thoiDiem, dataIndex: 'occurredAt', width: 160, render: formatDateTime },
            { title: tx.labels.suKien, dataIndex: 'type', width: 160, render: (t: string) => tx.readable.slaEvents[t] ?? t },
            { title: tx.shared.reason, dataIndex: 'reason' },
          ]} />
        </>
      )}
      {incidents.length > 0 && (
        <ClientTable size="small" rowKey="incidentId" title={() => tx.cs.incidents} dataSource={incidents} columns={[
          { title: tx.labels.thoiDiem, dataIndex: 'occurredAt', width: 160, render: (v: string, r) => <Link to={`/rsk/incidents?open=${r.incidentId}`}>{formatDateTime(v)}</Link> },
          { title: tx.common.status, dataIndex: 'status', width: 170, render: (s: string) => <StatusTag status={s} /> },
          {
            title: tx.rsk.actions, render: (_, r) => (
              <Space direction="vertical" size={2}>
                {r.actions.map((a) => (
                  <span key={a.id}>
                    <Link to={`/rsk/actions?open=${a.id}`}>{a.title}</Link> · <StatusTag status={a.status} /> · {formatDate(a.dueDate)}
                    {a.overdue && <Tag color="red" style={{ marginLeft: 4 }}>{tx.labels.quaHan}</Tag>}
                  </span>
                ))}
              </Space>
            ),
          },
        ]} />
      )}
    </Space>
  );
}

export function CaseParticipantsTab({ caseId, rows, canEdit, people }: { caseId: string; rows: Participant[]; canEdit: boolean; people: Record<string, string> }) {
  const users = useUserOptions();
  const [adding, setAdding] = useState(false);
  const remove = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Case_Participant/{id}/Remove', { params: { path: { id } } })),
    { invalidate: [['case']] },
  );
  return (
    <>
      {canEdit && <Button size="small" style={{ marginBottom: 8 }} onClick={() => setAdding(true)}>{tx.cs.addParticipant}</Button>}
      <ClientTable<Participant> size="small" rowKey="id" dataSource={rows} columns={[
        { title: tx.labels.nguoiDung, dataIndex: 'userId', render: (id: string) => people[id] ?? users.name(id) },
        { title: tx.labels.vaiTro, dataIndex: 'role', width: 140 },
        { title: tx.common.status, dataIndex: 'status', width: 120, render: (s: string) => <StatusTag status={s} /> },
        {
          title: '', width: 100, render: (_, p) => canEdit && p.status === 'Active' && p.role !== 'Owner' && (
            <ConfirmButton title={tx.labels.boNguoiPhoiHop} onConfirm={() => remove.mutate(p.id)}>{tx.labels.go}</ConfirmButton>
          ),
        },
      ]} />
      <FormModal<Schemas['AddParticipantRequest']> open={adding} title={tx.cs.addParticipant}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Case/{id}/Participant', { params: { path: { id: caseId } }, body: v }))}
        invalidate={[['case']]} onClose={() => setAdding(false)}>
        <Form.Item name="employeeId" label={tx.labels.nhanVien} rules={required} extra={tx.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
      </FormModal>
    </>
  );
}

const sourceTypeOptions = Object.entries(tx.approval.resourceTypes)
  .filter(([k]) => k !== 'Case')
  .map(([value, label]) => ({ value, label: `${value} – ${label}` }));

/** FR-CASE-006: liên kết yêu cầu gốc (Origin, một hồ sơ mở) hoặc liên quan. */
export function CaseLinksTab({ caseId, rows, canEdit }: { caseId: string; rows: CaseLink[]; canEdit: boolean }) {
  const [adding, setAdding] = useState(false);
  const remove = useApiMutation(
    (id: string) => unwrap(api.POST('/api/v1/Case_Link/{id}/Remove', { params: { path: { id } } })),
    { invalidate: [['case']] },
  );
  return (
    <>
      {canEdit && <Button size="small" style={{ marginBottom: 8 }} onClick={() => setAdding(true)}>{tx.cs.addLink}</Button>}
      <ClientTable<CaseLink> size="small" rowKey="id" dataSource={rows} columns={[
        { title: tx.cs.sourceType, dataIndex: 'sourceType', width: 180 },
        { title: tx.cs.sourceId, render: (_, l) => <ResourceLink type={l.sourceType} id={l.sourceId} /> },
        { title: tx.labels.vaiTro, dataIndex: 'role', width: 110, render: (r: string) => tx.cs.roles[r] ?? r },
        { title: tx.common.status, dataIndex: 'status', width: 110, render: (s: string) => <StatusTag status={s} /> },
        {
          title: '', width: 100, render: (_, l) => canEdit && l.status === 'Active' && (
            <ConfirmButton title={tx.labels.goLienKet} onConfirm={() => remove.mutate(l.id)}>{tx.labels.go}</ConfirmButton>
          ),
        },
      ]} />
      <FormModal<Schemas['AddCaseLinkRequest']> open={adding} title={tx.cs.addLink} initialValues={{ role: 'Origin' }}
        onSubmit={(v) => unwrap(api.POST('/api/v1/Case/{id}/Link', { params: { path: { id: caseId } }, body: { ...v, sourceType: v.sourceType.trim() } }))}
        invalidate={[['case']]} onClose={() => setAdding(false)}>
        <Form.Item name="sourceType" label={tx.cs.sourceType} rules={required}>
          <AutoComplete options={sourceTypeOptions} filterOption={(input, o) => String(o?.value ?? '').toLowerCase().includes(input.toLowerCase())} />
        </Form.Item>
        <Form.Item name="sourceId" label={tx.cs.sourceId} rules={[...required, uuidRule]}><ResourceByTypeSelect typeField="sourceType" /></Form.Item>
        <Form.Item name="role" label={tx.labels.vaiTro} rules={required}>
          <Select options={Object.entries(tx.cs.roles).map(([value, label]) => ({ value, label }))} />
        </Form.Item>
      </FormModal>
    </>
  );
}
