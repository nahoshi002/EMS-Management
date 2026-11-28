import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Select, Space, Table, Tabs, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, useOpenParam } from '@/shared/PageParts';
import { UserSelect, uuidRule } from '@/shared/pickers';
import { ResourceByTypeSelect, ResourceSelect } from '@/shared/ResourceSelect';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { useUrlFilters } from '@/shared/urlFilters';
import { ActionsTable } from './ActionsPage';
import { useSubmitLabel } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';

type Risk = Schemas['RiskDto'];
type RiskStatus = 'Identified' | 'Assessed' | 'Pending_Decision' | 'Treating' | 'Monitoring' | 'Closed';
const required = [{ required: true, message: vi.common.required }];

interface RiskValues { code: string; name: string; ownerUserId: string; context: string; cause: string; consequence: string }

/** API-RSK-01..05, FR-RSK-001/002, AC15: sổ rủi ro, đánh giá theo tiêu chí hiện hành, quyết định, theo dõi. */
export function RisksPage() {
  const { can } = useAuth();
  const list = useListState();
  const users = useUserOptions();
  const [status, setStatus] = useState<RiskStatus>();
  const url = useUrlFilters();
  const [reviewDue, setReviewDue] = useState(() => url.flag('ReviewDue'));
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  useEffect(() => { if (openId) { setViewing(openId); clearOpen(); } /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [openId]);

  const q = useQuery({
    queryKey: ['risk', 'list', list.query, status, reviewDue],
    queryFn: () => unwrap(api.GET('/api/v1/Risk', { params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(reviewDue ? { ReviewDue: true } : {}) } } })),
  });

  return (
    <Card title={vi.rsk.risks}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Risk" exportParams={{ ...list.query, Status: status, ...(reviewDue ? { ReviewDue: true } : {}) }}
        onCreate={can(P.risk.manage) ? () => setCreating(true) : undefined}
        filters={<>
          <Select allowClear placeholder={vi.common.status} style={{ width: 170 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
            options={statusOptions(['Identified', 'Assessed', 'Pending_Decision', 'Treating', 'Monitoring', 'Closed'])} />
          <Checkbox checked={reviewDue} onChange={(e) => { setReviewDue(e.target.checked); list.resetPage(); }}>{vi.rsk.reviewDue}</Checkbox>
        </>}
      />
      <Table<Risk> rowKey="id" loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: vi.common.code, dataIndex: 'code', width: 130 },
          { title: vi.common.name, dataIndex: 'name' },
          { title: vi.rsk.owner, dataIndex: 'ownerUserId', render: (id: string) => users.name(id) },
          { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, r) => <Button size="small" onClick={() => setViewing(r.id)}>{vi.common.detail}</Button> },
        ], q.data)} />
      <FormModal<RiskValues>
        open={creating}
        width={720}
        title={`${vi.common.create} ${vi.rsk.risks.toLowerCase()}`}
        onSubmit={async (v) => { const r = await unwrap(api.POST('/api/v1/Risk', { body: v })); setViewing(r.risk.id); }}
        invalidate={[['risk']]}
        onClose={() => setCreating(false)}
      >
        <RiskFields withCode />
      </FormModal>
      <RiskDrawer riskId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function RiskFields({ withCode }: { withCode: boolean }) {
  return (
    <>
      {withCode && <Form.Item name="code" label={vi.common.code} rules={required}><Input /></Form.Item>}
      <Form.Item name="name" label={vi.common.name} rules={required}><Input /></Form.Item>
      <Form.Item name="ownerUserId" label={vi.rsk.owner} rules={required}><UserSelect /></Form.Item>
      <Form.Item name="context" label={vi.rsk.context} rules={required}><Input.TextArea rows={2} /></Form.Item>
      <Form.Item name="cause" label={vi.rsk.cause} rules={required}><Input.TextArea rows={2} /></Form.Item>
      <Form.Item name="consequence" label={vi.rsk.consequence} rules={required}><Input.TextArea rows={2} /></Form.Item>
    </>
  );
}

type Modal = 'edit' | 'assess' | 'decide' | 'follow' | 'close' | 'link' | 'incident' | null;

const riskValues = (x: Schemas['RiskDetailDto']) => ({
  name: x.risk.name, ownerUserId: x.risk.ownerUserId, context: x.content.context, cause: x.content.cause, consequence: x.content.consequence,
});

function RiskDrawer({ riskId, onClose }: { riskId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const submitLabel = useSubmitLabel('Risk_Review'); // ADR-0010: tắt duyệt → "Xác nhận"
  const users = useUserOptions();
  const [modal, setModal] = useState<Modal>(null);
  const key = ['risk', 'detail', riskId];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Risk/{id}', { params: { path: { id: riskId! } } })), enabled: riskId !== null });
  const d = q.data;
  const r = d?.risk;
  const tag = r ? ifMatch(r.rowVersion) : undefined;
  const remove = useApiMutation(
    async ({ kind, id }: { kind: 'link' | 'incident'; id: string }): Promise<unknown> =>
      kind === 'link' ? unwrap(api.POST('/api/v1/Risk_Link/{id}/Remove', { params: { path: { id } } })) : unwrap(api.POST('/api/v1/Risk_Incident/{id}/Remove', { params: { path: { id } } })),
    { invalidate: [key] },
  );
  const manage = can(P.risk.manage) && r?.status !== 'Closed';
  const close = () => setModal(null);

  return (
    <Drawer open={riskId !== null} onClose={onClose} width={1040} destroyOnHidden title={r ? `${r.code} · ${r.name}` : vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={vi.common.status}><StatusTag status={r.status} /></Descriptions.Item>
            <Descriptions.Item label={vi.rsk.owner}>{users.name(r.ownerUserId)}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.nextReview}>{formatDate(d.nextReviewDate)}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.level}>
              {d.latest ? <Space>{d.latest.assessment.residualLevel ?? '—'} · {vi.rsk.score} {d.latest.score}{d.aboveThreshold && <Tag color="red">{vi.rsk.aboveThreshold}</Tag>}</Space> : '—'}
            </Descriptions.Item>
            <Descriptions.Item label={vi.rsk.context} span={2}>{d.content.context}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.cause} span={3}>{d.content.cause}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.consequence} span={3}>{d.content.consequence}</Descriptions.Item>
          </Descriptions>
          <Space wrap>
            {manage && <Button size="small" onClick={() => setModal('edit')}>{vi.common.edit}</Button>}
            {manage && <Button size="small" type="primary" onClick={() => setModal('assess')}>{vi.rsk.assess}</Button>}
            {can(P.risk.submit) && ['Assessed', 'Monitoring'].includes(r.status) && <Button size="small" onClick={() => setModal('decide')}>{vi.rsk.decision}</Button>}
            {manage && ['Treating', 'Monitoring'].includes(r.status) && <Button size="small" onClick={() => setModal('follow')}>{vi.rsk.followUp}</Button>}
            {manage && <Button size="small" onClick={() => setModal('link')}>{vi.rsk.addLink}</Button>}
            {manage && <Button size="small" onClick={() => setModal('incident')}>{vi.rsk.linkIncident}</Button>}
            {manage && ['Identified', 'Assessed', 'Monitoring'].includes(r.status) && <Button size="small" danger onClick={() => setModal('close')}>{vi.pur.close}</Button>}
          </Space>
          <Tabs items={[
            { key: 'assess', label: vi.rsk.assessments, children: (
              <ClientTable rowKey={(a) => a.assessment.id} size="small" dataSource={[...d.assessments].reverse()}
                columns={[
                  { title: vi.common.createdAt, render: (_, a) => formatDateTime(a.assessment.assessedAt) },
                  { title: vi.rsk.criteria, render: (_, a) => a.assessment.criteriaVersion },
                  { title: vi.rsk.likelihood, render: (_, a) => a.assessment.likelihood },
                  { title: vi.rsk.impact, render: (_, a) => a.assessment.impact },
                  { title: vi.rsk.score, dataIndex: 'score' },
                  { title: vi.rsk.level, render: (_, a) => a.assessment.residualLevel },
                  { title: '', dataIndex: 'acceptable', render: (ok: boolean | null) => ok === false ? <Tag color="red">{vi.rsk.aboveThreshold}</Tag> : null },
                ]} />) },
            { key: 'reviews', label: vi.rsk.reviews, children: (
              <ClientTable rowKey="id" size="small" dataSource={d.reviews}
                columns={[
                  { title: vi.approval.step, dataIndex: 'decision', render: (x: string) => <StatusTag status={x} /> },
                  { title: vi.shared.note, dataIndex: 'note' },
                  { title: vi.rsk.nextReview, dataIndex: 'nextReviewDate', render: formatDate },
                  { title: vi.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
                  { title: vi.common.createdAt, dataIndex: 'createdAt', render: formatDateTime },
                ]} />) },
            { key: 'actions', label: vi.rsk.actions, children: <ActionsTable rows={d.actions} /> },
            { key: 'links', label: vi.rsk.links, children: (
              <Space direction="vertical" style={{ width: '100%' }}>
                <ClientTable rowKey="id" size="small" dataSource={d.links.filter((l) => l.status === 'Active')}
                  columns={[
                    { title: vi.cs.sourceType, dataIndex: 'sourceType', render: (t: string) => vi.rsk.linkTypes[t] ?? t },
                    { title: vi.cs.sourceId, dataIndex: 'sourceId' },
                    { title: '', width: 80, render: (_, l) => manage && <ConfirmButton title={vi.labels.goLienKet} danger onConfirm={() => remove.mutate({ kind: 'link', id: l.id })}>{vi.eml.remove}</ConfirmButton> },
                  ]} />
                <ClientTable rowKey="id" size="small" title={() => vi.rsk.incidents} dataSource={d.incidents.filter((l) => l.status === 'Active')}
                  columns={[
                    { title: vi.rsk.incidents, dataIndex: 'incidentId' },
                    { title: '', width: 80, render: (_, l) => manage && <ConfirmButton title={vi.labels.goLienKet} danger onConfirm={() => remove.mutate({ kind: 'incident', id: l.id })}>{vi.eml.remove}</ConfirmButton> },
                  ]} />
              </Space>) },
          ]} />
          <FormModal<RiskValues> open={modal === 'edit'} width={720} title={vi.common.edit}
            initialValues={riskValues(d)}
            versioned={{
              rowVersion: r.rowVersion,
              reload: async () => {
                const x = await unwrap(api.GET('/api/v1/Risk/{id}', { params: { path: { id: r.id } } }));
                return { values: riskValues(x), rowVersion: x.risk.rowVersion };
              },
              compare: [
                { name: 'name', label: vi.common.name },
                { name: 'ownerUserId', label: vi.rsk.owner, format: (v) => users.name(v as string | null) || '—' },
                { name: 'context', label: vi.rsk.context },
                { name: 'cause', label: vi.rsk.cause },
                { name: 'consequence', label: vi.rsk.consequence },
              ],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Risk/{id}', { params: { path: { id: r.id } }, body: v, headers: ifMatch(rv ?? r.rowVersion) }))} invalidate={[['risk']]} onClose={close}>
            <RiskFields withCode={false} />
          </FormModal>
          <FormModal<{ likelihood: number; impact: number }> open={modal === 'assess'} title={vi.rsk.assess}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Assessment', { params: { path: { id: r.id } }, body: v, headers: tag }))} invalidate={[['risk']]} onClose={close}>
            <Space>
              <Form.Item name="likelihood" label={vi.rsk.likelihood} rules={required}><InputNumber min={1} /></Form.Item>
              <Form.Item name="impact" label={vi.rsk.impact} rules={required}><InputNumber min={1} /></Form.Item>
            </Space>
          </FormModal>
          <FormModal<{ decision: string; note: string | null; nextReviewDate: Dayjs | null }> open={modal === 'decide'} title={vi.rsk.decision} okText={submitLabel.label}
            initialValues={{ decision: d.aboveThreshold ? 'Treat' : 'Accept' }}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Submit', { params: { path: { id: r.id } }, body: { decision: v.decision, note: v.note || null, nextReviewDate: toDateOnly(v.nextReviewDate) } }))}
            invalidate={[['risk'], ['workflowTask'], ['workflowProgress']]} onClose={close}>
            <Form.Item name="decision" label={vi.rsk.decision} rules={required}><Select options={Object.entries(vi.rsk.decisions).map(([value, label]) => ({ value, label }))} /></Form.Item>
            <Form.Item name="nextReviewDate" label={vi.rsk.nextReview}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            <Form.Item name="note" label={vi.shared.note}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
          <FormModal<{ note: string | null; nextReviewDate: Dayjs }> open={modal === 'follow'} title={vi.rsk.followUp}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Follow_Up', { params: { path: { id: r.id } }, body: { note: v.note || null, nextReviewDate: toDateOnly(v.nextReviewDate) ?? '' }, headers: tag }))}
            invalidate={[['risk']]} onClose={close}>
            <Form.Item name="nextReviewDate" label={vi.rsk.nextReview} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            <Form.Item name="note" label={vi.shared.note}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
          <FormModal<Schemas['AddRiskLinkRequest']> open={modal === 'link'} title={vi.rsk.addLink}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Link', { params: { path: { id: r.id } }, body: v }))} invalidate={[key]} onClose={close}>
            <Form.Item name="sourceType" label={vi.cs.sourceType} rules={required}><Select options={Object.entries(vi.rsk.linkTypes).map(([value, label]) => ({ value, label }))} /></Form.Item>
            <Form.Item name="sourceId" label={vi.cs.sourceId} rules={[...required, uuidRule]}><ResourceByTypeSelect typeField="sourceType" /></Form.Item>
          </FormModal>
          <FormModal<{ incidentId: string }> open={modal === 'incident'} title={vi.rsk.linkIncident}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Incident', { params: { path: { id: r.id } }, body: v }))} invalidate={[key]} onClose={close}>
            <Form.Item name="incidentId" label={vi.rsk.incidents} rules={[...required, uuidRule]}><ResourceSelect type="Incident" /></Form.Item>
          </FormModal>
          <ReasonModal open={modal === 'close'} title={vi.pur.close}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Risk/{id}/Close', { params: { path: { id: r.id } }, body: { reason }, headers: tag }))} invalidate={[['risk']]} onClose={close} />
        </Space>
      )}
    </Drawer>
  );
}
