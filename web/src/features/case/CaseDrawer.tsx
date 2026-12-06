import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Descriptions, Drawer, Form, Input, InputNumber, Space, Tabs, Tag, Timeline } from 'antd';
import { CaseAttachmentsTab } from './CaseAttachments';
import { useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { useCustomerOptions, useUserOptions } from '@/shared/lookups';
import { ConfirmButton } from '@/shared/PageParts';
import { EmployeeSelect } from '@/shared/pickers';
import { StatusTag } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { CaseClassFields } from './CasesPage';
import { CaseLinksTab, CaseParticipantsTab, CaseSlaTab } from './CaseTabs';
import { WorkflowProgressLine } from '@/shared/WorkflowProgress';
import { required } from '@/shared/forms';
import { tx } from '@/i18n';

type TextAction = 'Request_Info' | 'Supplement' | 'Continue' | 'Submit' | 'Close' | 'Reopen';
type Modal = TextAction | 'edit' | 'receivePortal' | 'classify' | 'assign' | 'Message' | 'Note' | 'feedback' | null;
const textTitles: Record<TextAction, string> = {
  Request_Info: tx.cs.requestInfo, Supplement: tx.cs.supplement, Continue: tx.cs.continueWork,
  Submit: tx.cs.submitResult, Close: tx.cs.close, Reopen: tx.cs.reopen,
};
const activityLabels: Record<string, string> = { Message: tx.cs.message, Note: tx.cs.note };

/** UI-CASE-01, FR-CASE-001..008, SQ11: xử lý hồ sơ – tiếp nhận, phân loại, giao, trao đổi, bổ sung, trình, đóng, mở lại. */
export function CaseDrawer({ caseId, onClose }: { caseId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const users = useUserOptions();
  const customers = useCustomerOptions();
  const [modal, setModal] = useState<Modal>(null);
  const q = useQuery({
    queryKey: ['case', 'detail', caseId],
    queryFn: () => unwrap(api.GET('/api/v1/Case/{id}', { params: { path: { id: caseId! } } })),
    enabled: caseId !== null,
  });
  const d = q.data;
  const c = d?.case;
  const tag = c ? ifMatch(c.rowVersion) : undefined;
  const receive = useApiMutation(
    () => unwrap(api.POST('/api/v1/Case/{id}/Receive', { params: { path: { id: c!.id } }, headers: tag })),
    { invalidate: [['case']] },
  );
  const close = () => setModal(null);
  const process = can(P.caseFile.process);
  const working = c ? ['Received', 'In_Progress', 'Waiting_Info', 'Pending_Approval'].includes(c.status) : false;
  const canSupplement = d ? d.requesterView || (d.case.customerId !== null && process) : false;
  const textAction = modal && modal in textTitles ? (modal as TextAction) : null;

  const sendText = (action: TextAction, content: string) => {
    const opts = { params: { path: { id: c!.id } }, body: { content }, headers: tag };
    switch (action) {
      case 'Request_Info': return unwrap(api.POST('/api/v1/Case/{id}/Request_Info', opts));
      case 'Supplement': return unwrap(api.POST('/api/v1/Case/{id}/Supplement', opts));
      case 'Continue': return unwrap(api.POST('/api/v1/Case/{id}/Continue', opts));
      case 'Submit': return unwrap(api.POST('/api/v1/Case/{id}/Submit', { params: opts.params, body: opts.body })).then(() => tx.common.submitted);
      case 'Close': return unwrap(api.POST('/api/v1/Case/{id}/Close', opts));
      case 'Reopen': return unwrap(api.POST('/api/v1/Case/{id}/Reopen', opts));
    }
  };

  return (
    <Drawer open={caseId !== null} onClose={onClose} width={1000} destroyOnHidden title={c ? `${tx.cs.cases} · ${c.number}` : tx.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {c && d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={3}>
            <Descriptions.Item label={tx.common.status}><StatusTag status={c.status} /></Descriptions.Item>
            <Descriptions.Item label={tx.cs.type}>{c.type}</Descriptions.Item>
            <Descriptions.Item label={tx.cs.priority}>{c.priority}</Descriptions.Item>
            <Descriptions.Item label={tx.crm.customers}>{c.customerId ? (d.customerName ?? customers.name(c.customerId)) : tx.shared.internal}</Descriptions.Item>
            <Descriptions.Item label={tx.cs.owner}>{c.ownerUserId ? (d.people[c.ownerUserId] ?? users.name(c.ownerUserId)) : ''}</Descriptions.Item>
            <Descriptions.Item label={tx.cs.classification}>{tx.cs.classifications[c.classification] ?? c.classification}</Descriptions.Item>
            {d.portalSubmitted && (
              <Descriptions.Item label={tx.cs.portalSubmitted} span={3}><Tag color="purple">{d.portalContactName}</Tag></Descriptions.Item>
            )}
            {d.latestFeedback && (
              <Descriptions.Item label={tx.cs.feedback} span={3}>
                {[d.latestFeedback.causeCategory, d.latestFeedback.satisfaction !== null ? `${d.latestFeedback.satisfaction}/5` : null, d.latestFeedback.note].filter(Boolean).join(' · ')}
              </Descriptions.Item>
            )}
          </Descriptions>
          <WorkflowProgressLine resourceType="Case" resourceId={c.id} />
          <Space wrap>
            {c.status === 'Draft' && !d.portalSubmitted && <Button size="small" onClick={() => setModal('edit')}>{tx.common.edit}</Button>}
            {c.status === 'Draft' && !d.portalSubmitted && <ConfirmButton title={`${tx.cs.receive}?`} onConfirm={() => receive.mutate()}>{tx.cs.receive}</ConfirmButton>}
            {c.status === 'Draft' && d.portalSubmitted && can(P.caseFile.receive) && <Button size="small" type="primary" onClick={() => setModal('receivePortal')}>{tx.cs.receivePortal}</Button>}
            {process && working && <Button size="small" onClick={() => setModal('assign')}>{tx.cs.assign}</Button>}
            {process && working && <Button size="small" onClick={() => setModal('classify')}>{tx.cs.classify}</Button>}
            {process && c.status !== 'Draft' && <Button size="small" onClick={() => setModal('Message')}>{tx.cs.message}</Button>}
            {process && c.status !== 'Draft' && <Button size="small" onClick={() => setModal('Note')}>{tx.cs.note}</Button>}
            {process && ['Received', 'In_Progress'].includes(c.status) && <Button size="small" onClick={() => setModal('Request_Info')}>{tx.cs.requestInfo}</Button>}
            {canSupplement && working && <Button size="small" onClick={() => setModal('Supplement')}>{tx.cs.supplement}</Button>}
            {process && c.status === 'Waiting_Info' && <Button size="small" onClick={() => setModal('Continue')}>{tx.cs.continueWork}</Button>}
            {can(P.caseFile.submit) && ['Received', 'In_Progress'].includes(c.status) && <Button size="small" type="primary" onClick={() => setModal('Submit')}>{tx.cs.submitResult}</Button>}
            {can(P.caseFile.close) && c.status === 'Resolved' && <Button size="small" type="primary" onClick={() => setModal('Close')}>{tx.cs.close}</Button>}
            {can(P.caseFile.close) && c.status === 'Closed' && <Button size="small" onClick={() => setModal('Reopen')}>{tx.cs.reopen}</Button>}
            {c.status === 'Closed' && (d.requesterView || can(P.caseFile.close)) && <Button size="small" onClick={() => setModal('feedback')}>{tx.cs.feedback}</Button>}
          </Space>
          <Tabs items={[
            {
              key: 'activities', label: tx.cs.activities, children: (
                <Timeline items={[...d.activities].sort((a, b) => a.occurredAt.localeCompare(b.occurredAt)).map((a) => ({
                  color: a.visibility === 'Internal' ? 'gray' : 'blue',
                  children: (
                    <>
                      <div style={{ color: 'var(--ems-text-secondary)', fontSize: 12 }}>
                        {formatDateTime(a.occurredAt)} · {activityLabels[a.type] ?? a.type}
                        {a.visibility === 'Internal' && <Tag style={{ marginLeft: 8 }}>{tx.labels.noiBo}</Tag>}
                        {d.requesterActivityIds.includes(a.id) && <Tag color="green" style={{ marginLeft: 8 }}>{d.portalContactName ?? tx.cs.fromRequester}</Tag>}
                      </div>
                      <div style={{ whiteSpace: 'pre-wrap' }}>{a.content}</div>
                    </>
                  ),
                }))} />
              ),
            },
            { key: 'files', label: `${tx.cs.attachments} (${d.attachments.length})`, children: <CaseAttachmentsTab caseId={c.id} rows={d.attachments} canUpload={c.status !== 'Closed' && (process || d.requesterView || c.status === 'Draft')} requester={d.requesterView} /> },
            { key: 'sla', label: tx.cs.sla, children: <CaseSlaTab sla={d.sla} incidents={d.incidents} /> },
            { key: 'participants', label: `${tx.cs.participants} (${d.participants.filter((p) => p.status === 'Active').length})`, children: <CaseParticipantsTab caseId={c.id} rows={d.participants} people={d.people} canEdit={process && c.status !== 'Closed'} /> },
            { key: 'links', label: tx.cs.links, children: <CaseLinksTab caseId={c.id} rows={d.links} canEdit={process && c.status !== 'Closed'} /> },
          ]} />

          <FormModal<Schemas['ReceiveCaseRequest']> open={modal === 'receivePortal'} width={680} title={tx.cs.receivePortal} okText={tx.cs.receive}
            extra={<Alert type="info" showIcon message={tx.cs.receivePortalHint} style={{ marginBottom: 16 }} />}
            initialValues={{ type: c.type, priority: c.priority, classification: c.classification }}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Case/{id}/Receive_Portal', { params: { path: { id: c.id } }, body: { type: v.type ?? null, priority: v.priority ?? null, classification: v.classification ?? null }, headers: tag }))}
            invalidate={[['case']]} onClose={close}>
            <CaseClassFields />
          </FormModal>
          <FormModal<Schemas['UpdateCaseDraftRequest']> open={modal === 'edit'} width={680} title={tx.common.edit}
            initialValues={{ type: c.type, priority: c.priority, classification: c.classification }}
            onSubmit={(v) => unwrap(api.PATCH('/api/v1/Case/{id}', { params: { path: { id: c.id } }, body: { type: v.type, priority: v.priority, classification: v.classification ?? null, content: v.content || null }, headers: tag }))}
            invalidate={[['case']]} onClose={close}>
            <CaseClassFields />
            <Form.Item name="content" label={`${tx.cs.content} ${tx.misc.keepEmpty}`}><Input.TextArea rows={3} /></Form.Item>
          </FormModal>
          <FormModal<Schemas['ClassifyCaseRequest']> open={modal === 'classify'} width={680} title={tx.cs.classify}
            initialValues={{ type: c.type, priority: c.priority, classification: c.classification }}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Case/{id}/Classify', { params: { path: { id: c.id } }, body: { ...v, reason: v.reason || null }, headers: tag }))}
            invalidate={[['case']]} onClose={close}>
            <CaseClassFields />
            <Form.Item name="reason" label={tx.shared.reason}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
          <FormModal<Schemas['AssignCaseRequest']> open={modal === 'assign'} title={tx.cs.assign} initialValues={{ ownerEmployeeId: d.ownerEmployeeId ?? undefined }}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Case/{id}/Assign', { params: { path: { id: c.id } }, body: { ownerEmployeeId: v.ownerEmployeeId, reason: v.reason || null }, headers: tag }))}
            invalidate={[['case']]} onClose={close}>
            <Form.Item name="ownerEmployeeId" label={tx.cs.owner} rules={required} extra={tx.hr.pickByEmployee}><EmployeeSelect /></Form.Item>
            <Form.Item name="reason" label={`${tx.shared.reason} ${tx.misc.requiredWhenOwnerChanges}`}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
          <FormModal<{ content: string }> open={modal === 'Message' || modal === 'Note'} title={modal === 'Note' ? tx.cs.note : tx.cs.message}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Case/{id}/Activity', { params: { path: { id: c.id } }, body: { type: modal === 'Note' ? 'Note' : 'Message', content: v.content } }))}
            invalidate={[['case']]} onClose={close}>
            <Form.Item name="content" label={tx.cs.content} rules={required}><Input.TextArea rows={4} /></Form.Item>
          </FormModal>
          <FormModal<{ content: string }> open={textAction !== null} title={textAction ? textTitles[textAction] : ''}
            onSubmit={(v) => sendText(textAction!, v.content)}
            invalidate={[['case'], ['approval']]} onClose={close}>
            <Form.Item name="content" label={tx.cs.content} rules={required}><Input.TextArea rows={4} /></Form.Item>
          </FormModal>
          <FormModal<Schemas['CaseFeedbackRequest']> open={modal === 'feedback'} title={tx.cs.feedback}
            initialValues={d.latestFeedback ?? {}}
            onSubmit={(v) => unwrap(api.POST('/api/v1/Case/{id}/Feedback', { params: { path: { id: c.id } }, body: { causeCategory: v.causeCategory || null, satisfaction: v.satisfaction ?? null, note: v.note || null } }))}
            invalidate={[['case']]} onClose={close}>
            {!d.requesterView && can(P.caseFile.close) && <Form.Item name="causeCategory" label={tx.cs.causeCategory} extra={tx.cs.configuredHint}><Input /></Form.Item>}
            <Form.Item name="satisfaction" label={tx.cs.satisfaction}><InputNumber min={1} max={5} /></Form.Item>
            <Form.Item name="note" label={tx.labels.ghiChu}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
        </Space>
      )}
    </Drawer>
  );
}
