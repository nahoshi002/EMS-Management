import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Select, Space, Table, Tabs, Tag } from 'antd';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, useOpenParamEffect } from '@/shared/PageParts';
import { UserSelect, uuidRule } from '@/shared/pickers';
import { ResourceByTypeSelect, ResourceSelect } from '@/shared/ResourceSelect';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { useUrlFilters } from '@/shared/urlFilters';
import { ActionsTable } from './ActionsPage';
import { useSubmitLabel } from '@/shared/SubmitButton';
import { ClientTable } from '@/shared/ClientTable';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type Risk = Schemas['RiskDto'];
type RiskStatus = 'Identified' | 'Assessed' | 'Pending_Decision' | 'Treating' | 'Monitoring' | 'Closed';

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
  useOpenParamEffect((id) => setViewing(id));

  const q = useQuery({
    queryKey: ['risk', 'list', list.query, status, reviewDue],
    queryFn: () => unwrap(api.GET('/api/v1/Risk', { params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(reviewDue ? { ReviewDue: true } : {}) } } })),
  });

  return (
    <Card title={tx.rsk.risks}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Risk" exportParams={{ ...list.query, Status: status, ...(reviewDue ? { ReviewDue: true } : {}) }}
        onCreate={can(P.risk.manage) ? () => setCreating(true) : undefined}
        filters={<>
          <Select allowClear placeholder={tx.common.status} style={{ width: 170 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
            options={statusOptions(['Identified', 'Assessed', 'Pending_Decision', 'Treating', 'Monitoring', 'Closed'])} />
          <Checkbox checked={reviewDue} onChange={(e) => { setReviewDue(e.target.checked); list.resetPage(); }}>{tx.rsk.reviewDue}</Checkbox>
        </>}
      />
      <Table<Risk> rowKey="id" loading={q.isFetching} dataSource={q.data?.items ?? []} pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.common.code, dataIndex: 'code', width: 130 },
          { title: tx.common.name, dataIndex: 'name' },
          { title: tx.rsk.owner, dataIndex: 'ownerUserId', render: (id: string) => users.name(id) },
          { title: tx.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
          { title: '', width: 90, render: (_, r) => <Button size="small" onClick={() => setViewing(r.id)}>{tx.common.detail}</Button> },
        ], q.data)} />
      <FormModal<RiskValues>
        open={creating}
        width={720}
        title={`${tx.common.create} ${tx.rsk.risks.toLowerCase()}`}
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
      {withCode && <Form.Item name="code" label={tx.common.code} rules={required}><Input /></Form.Item>}
      <Form.Item name="name" label={tx.common.name} rules={required}><Input /></Form.Item>
      <Form.Item name="ownerUserId" label={tx.rsk.owner} rules={required}><UserSelect /></Form.Item>
      <Form.Item name="context" label={tx.rsk.context} rules={required}><Input.TextArea rows={2} /></Form.Item>
      <Form.Item name="cause" label={tx.rsk.cause} rules={required}><Input.TextArea rows={2} /></Form.Item>
      <Form.Item name="consequence" label={tx.rsk.consequence} rules={required}><Input.TextArea rows={2} /></Form.Item>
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
    <Drawer open={riskId !== null} onClose={onClose} width={1040} destroyOnHidden title={r ? `${r.code} · ${r.name}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {r && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={tx.common.status}><StatusTag status={r.status} /></Descriptions.Item>
            <Descriptions.Item label={tx.rsk.owner}>{users.name(r.ownerUserId)}</Descriptions.Item>
            <Descriptions.Item label={tx.rsk.nextReview}>{formatDate(d.nextReviewDate)}</Descriptions.Item>
            <Descriptions.Item label={tx.rsk.level}>
              {d.latest ? <Space>{d.latest.assessment.residualLevel ?? '—'} · {tx.rsk.score} {d.latest.score}{d.aboveThreshold && <Tag color="red">{tx.rsk.aboveThreshold}</Tag>}</Space> : '—'}
            </Descriptions.Item>
            <Descriptions.Item label={tx.rsk.context} span={2}>{d.content.context}</Descriptions.Item>
            <Descriptions.Item label={tx.rsk.cause} span={3}>{d.content.cause}</Descriptions.Item>
            <Descriptions.Item label={tx.rsk.consequence} span={3}>{d.content.consequence}</Descriptions.Item>
          </Descriptions>
          <Space wrap>
            {manage && <Button size="small" onClick={() => setModal('edit')}>{tx.common.edit}</Button>}
            {manage && <Button size="small" type="primary" onClick={() => setModal('assess')}>{tx.rsk.assess}</Button>}
            {can(P.risk.submit) && ['Assessed', 'Monitoring'].includes(r.status) && <Button size="small" onClick={() => setModal('decide')}>{tx.rsk.decision}</Button>}
            {manage && ['Treating', 'Monitoring'].includes(r.status) && <Button size="small" onClick={() => setModal('follow')}>{tx.rsk.followUp}</Button>}
            {manage && <Button size="small" onClick={() => setModal('link')}>{tx.rsk.addLink}</Button>}
            {manage && <Button size="small" onClick={() => setModal('incident')}>{tx.rsk.linkIncident}</Button>}
            {manage && ['Identified', 'Assessed', 'Monitoring'].includes(r.status) && <Button size="small" danger onClick={() => setModal('close')}>{tx.pur.close}</Button>}
          </Space>
          <Tabs items={[
            { key: 'assess', label: tx.rsk.assessments, children: (
              <ClientTable rowKey={(a) => a.assessment.id} size="small" dataSource={[...d.assessments].reverse()}
                columns={[
                  { title: tx.common.createdAt, render: (_, a) => formatDateTime(a.assessment.assessedAt) },
                  { title: tx.rsk.criteria, render: (_, a) => a.assessment.criteriaVersion },
                  { title: tx.rsk.likelihood, render: (_, a) => a.assessment.likelihood },
                  { title: tx.rsk.impact, render: (_, a) => a.assessment.impact },
                  { title: tx.rsk.score, dataIndex: 'score' },
                  { title: tx.rsk.level, render: (_, a) => a.assessment.residualLevel },
                  { title: '', dataIndex: 'acceptable', render: (ok: boolean | null) => ok === false ? <Tag color="red">{tx.rsk.aboveThreshold}</Tag> : null },
                ]} />) },
            { key: 'reviews', label: tx.rsk.reviews, children: (
              <ClientTable rowKey="id" size="small" dataSource={d.reviews}
                columns={[
                  { title: tx.approval.step, dataIndex: 'decision', render: (x: string) => <StatusTag status={x} /> },
                  { title: tx.shared.note, dataIndex: 'note' },
                  { title: tx.rsk.nextReview, dataIndex: 'nextReviewDate', render: formatDate },
                  { title: tx.common.status, dataIndex: 'status', render: (s: string) => <StatusTag status={s} /> },
                  { title: tx.common.createdAt, dataIndex: 'createdAt', render: formatDateTime },
                ]} />) },
            { key: 'actions', label: tx.rsk.actions, children: <ActionsTable rows={d.actions} /> },
            { key: 'links', label: tx.rsk.links, children: (
              <Space direction="vertical" style={{ width: '100%' }}>
                <ClientTable rowKey="id" size="small" dataSource={d.links.filter((l) => l.status === 'Active')}
                  columns={[
                    { title: tx.cs.sourceType, dataIndex: 'sourceType', render: (t: string) => tx.rsk.linkTypes[t] ?? t },
                    { title: tx.cs.sourceId, dataIndex: 'sourceId' },
                    { title: '', width: 80, render: (_, l) => manage && <ConfirmButton title={tx.labels.goLienKet} danger onConfirm={() => remove.mutate({ kind: 'link', id: l.id })}>{tx.eml.remove}</ConfirmButton> },
                  ]} />
                <ClientTable rowKey="id" size="small" title={() => tx.rsk.incidents} dataSource={d.incidents.filter((l) => l.status === 'Active')}
                  columns={[
                    { title: tx.rsk.incidents, dataIndex: 'incidentId' },
                    { title: '', width: 80, render: (_, l) => manage && <ConfirmButton title={tx.labels.goLienKet} danger onConfirm={() => remove.mutate({ kind: 'incident', id: l.id })}>{tx.eml.remove}</ConfirmButton> },
                  ]} />
              </Space>) },
          ]} />
          <FormModal<RiskValues> open={modal === 'edit'} width={720} title={tx.common.edit}
            initialValues={riskValues(d)}
            versioned={{
              rowVersion: r.rowVersion,
              reload: async () => {
                const x = await unwrap(api.GET('/api/v1/Risk/{id}', { params: { path: { id: r.id } } }));
                return { values: riskValues(x), rowVersion: x.risk.rowVersion };
              },
              compare: [
                { name: 'name', label: tx.common.name },
                { name: 'ownerUserId', label: tx.rsk.owner, format: (v) => users.name(v as string | null) || '—' },
                { name: 'context', label: tx.rsk.context },
                { name: 'cause', label: tx.rsk.cause },
                { name: 'consequence', label: tx.rsk.consequence },
              ],
            }}
            onSubmit={(v, rv) => unwrap(api.PATCH('/api/v1/Risk/{id}', { params: { path: { id: r.id } }, body: v, headers: ifMatch(rv ?? r.rowVersion) }))} invalidate={[['risk']]} onClose={close}>
            <RiskFields withCode={false} />
          </FormModal>
          <FormModal<{ likelihood: number; impact: number }> open={modal === 'assess'} title={tx.rsk.assess}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Assessment', { params: { path: { id: r.id } }, body: v, headers: tag }))} invalidate={[['risk']]} onClose={close}>
            <Space>
              <Form.Item name="likelihood" label={tx.rsk.likelihood} rules={required}><InputNumber min={1} /></Form.Item>
              <Form.Item name="impact" label={tx.rsk.impact} rules={required}><InputNumber min={1} /></Form.Item>
            </Space>
          </FormModal>
          <FormModal<{ decision: string; note: string | null; nextReviewDate: Dayjs | null }> open={modal === 'decide'} title={tx.rsk.decision} okText={submitLabel.label}
            initialValues={{ decision: d.aboveThreshold ? 'Treat' : 'Accept' }}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Submit', { params: { path: { id: r.id } }, body: { decision: v.decision, note: v.note || null, nextReviewDate: toDateOnly(v.nextReviewDate) }, headers: tag }))}
            invalidate={[['risk'], ['workflowTask'], ['workflowProgress']]} onClose={close}>
            <Form.Item name="decision" label={tx.rsk.decision} rules={required}><Select options={Object.entries(tx.rsk.decisions).map(([value, label]) => ({ value, label }))} /></Form.Item>
            <Form.Item name="nextReviewDate" label={tx.rsk.nextReview}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            <Form.Item name="note" label={tx.shared.note}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
          <FormModal<{ note: string | null; nextReviewDate: Dayjs }> open={modal === 'follow'} title={tx.rsk.followUp}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Follow_Up', { params: { path: { id: r.id } }, body: { note: v.note || null, nextReviewDate: toDateOnly(v.nextReviewDate) ?? '' }, headers: tag }))}
            invalidate={[['risk']]} onClose={close}>
            <Form.Item name="nextReviewDate" label={tx.rsk.nextReview} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            <Form.Item name="note" label={tx.shared.note}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
          <FormModal<Schemas['AddRiskLinkRequest']> open={modal === 'link'} title={tx.rsk.addLink}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Link', { params: { path: { id: r.id } }, body: v }))} invalidate={[key]} onClose={close}>
            <Form.Item name="sourceType" label={tx.cs.sourceType} rules={required}><Select options={Object.entries(tx.rsk.linkTypes).map(([value, label]) => ({ value, label }))} /></Form.Item>
            <Form.Item name="sourceId" label={tx.cs.sourceId} rules={[...required, uuidRule]}><ResourceByTypeSelect typeField="sourceType" /></Form.Item>
          </FormModal>
          <FormModal<{ incidentId: string }> open={modal === 'incident'} title={tx.rsk.linkIncident}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Risk/{id}/Incident', { params: { path: { id: r.id } }, body: v }))} invalidate={[key]} onClose={close}>
            <Form.Item name="incidentId" label={tx.rsk.incidents} rules={[...required, uuidRule]}><ResourceSelect type="Incident" /></Form.Item>
          </FormModal>
          <ReasonModal open={modal === 'close'} title={tx.pur.close}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Risk/{id}/Close', { params: { path: { id: r.id } }, body: { reason }, headers: tag }))} invalidate={[['risk']]} onClose={close} />
        </Space>
      )}
    </Drawer>
  );
}
