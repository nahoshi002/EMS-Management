import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Checkbox, Col, DatePicker, Descriptions, Drawer, Form, Input, InputNumber, Row, Select, Space, Table } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import type { Dayjs } from 'dayjs';
import { useEffect, useState } from 'react';
import { api, ifMatch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { dayjs, formatDate, fromDateOnly, toDateOnly } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { FormModal, ReasonModal } from '@/shared/FormModal';
import { useUserOptions } from '@/shared/lookups';
import { ConfirmButton, ListToolbar, useOpenParam } from '@/shared/PageParts';
import { UserSelect, uuidRule } from '@/shared/pickers';
import { ProjectTaskSelect, ResourceSelect } from '@/shared/ResourceSelect';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useApiMutation } from '@/shared/useApiMutation';
import { useListState } from '@/shared/useListState';
import { useUrlFilters } from '@/shared/urlFilters';
import { SubmitButton } from '@/shared/SubmitButton';

type Summary = Schemas['CorrectiveActionSummary'];
type ActionStatus = 'Draft' | 'Pending_Approval' | 'Open' | 'In_Progress' | 'Completed' | 'Closed' | 'Cancelled';
const required = [{ required: true, message: vi.common.required }];

interface ActionValues {
  riskId?: string | null;
  incidentId?: string | null;
  projectTaskId: string | null;
  ownerUserId: string;
  dueDate: Dayjs;
  title: string;
  description: string;
  estimatedCost: number | null;
  currencyCode: string | null;
}

export function ActionsTable({ rows, onOpen, loading, pagination, decorate }: {
  rows: Summary[]; onOpen?: (id: string) => void; loading?: boolean; pagination?: false | object;
  /** Gắn ô lọc trên cột (danh sách chính – ADR-0011). */
  decorate?: (cols: ColumnsType<Summary>) => ColumnsType<Summary>;
}) {
  const users = useUserOptions();
  return (
    <Table<Summary> rowKey="id" size="small" loading={loading} dataSource={rows} pagination={pagination ?? false}
      columns={(decorate ?? ((c: ColumnsType<Summary>) => c))([
        { title: vi.rsk.title, dataIndex: 'title' },
        { title: vi.rsk.owner, dataIndex: 'ownerUserId', render: (id: string) => users.name(id) },
        { title: vi.rsk.dueDate, dataIndex: 'dueDate', width: 110, render: (d: string, a) => <span style={{ color: a.overdue ? '#cf1322' : undefined }}>{formatDate(d)}</span> },
        { title: vi.common.status, dataIndex: 'status', width: 150, render: (s: string) => <StatusTag status={s} /> },
        ...(onOpen ? [{ title: '', width: 90, render: (_: unknown, a: Summary) => <Button size="small" onClick={() => onOpen(a.id)}>{vi.common.detail}</Button> }] : []),
      ])} />
  );
}

/** UI-RSK-03, FR-RSK-003/006: hành động khắc phục – lập, thực hiện, báo hoàn thành kèm bằng chứng, kiểm tra hiệu quả (BR-RSK-01). */
export function ActionsPage() {
  const { can } = useAuth();
  const list = useListState();
  const [status, setStatus] = useState<ActionStatus>();
  const url = useUrlFilters();
  const [mine, setMine] = useState(() => url.flag('Mine'));
  const [overdue, setOverdue] = useState(() => url.flag('Overdue'));
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  const [openId, clearOpen] = useOpenParam();
  useEffect(() => { if (openId) { setViewing(openId); clearOpen(); } /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [openId]);
  const q = useQuery({
    queryKey: ['correctiveAction', 'list', list.query, status, mine, overdue],
    queryFn: () => unwrap(api.GET('/api/v1/Corrective_Action', {
      params: { query: { ...list.query, ...(status ? { Status: status } : {}), ...(mine ? { Mine: true } : {}), ...(overdue ? { Overdue: true } : {}) } },
    })),
  });
  return (
    <Card title={vi.rsk.actions}>
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Corrective_Action" exportParams={{ ...list.query, Status: status, ...(mine ? { Mine: true } : {}), ...(overdue ? { Overdue: true } : {}) }}
        onCreate={can(P.correctiveAction.manage) ? () => setCreating(true) : undefined}
        filters={<>
          <Select allowClear placeholder={vi.common.status} style={{ width: 170 }} value={status} onChange={(v) => { setStatus(v); list.resetPage(); }}
            options={statusOptions(['Draft', 'Pending_Approval', 'Open', 'In_Progress', 'Completed', 'Closed', 'Cancelled'])} />
          <Checkbox checked={mine} onChange={(e) => setMine(e.target.checked)}>{vi.rsk.mine}</Checkbox>
          <Checkbox checked={overdue} onChange={(e) => setOverdue(e.target.checked)}>{vi.prj.overdue}</Checkbox>
        </>}
      />
      <ActionsTable rows={q.data?.items ?? []} loading={q.isFetching} onOpen={setViewing} pagination={list.pagination(q.data)} decorate={(c) => list.columns(c, q.data)} />
      <ActionFormModal open={creating} onClose={() => setCreating(false)} onSaved={setViewing} />
      <ActionDrawer actionId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

const actionValues = (x: Schemas['CorrectiveActionDetailViewDto']): Partial<ActionValues> => ({
  projectTaskId: x.action.projectTaskId, ownerUserId: x.action.ownerUserId, dueDate: fromDateOnly(x.action.dueDate) ?? dayjs(), title: x.detail.title,
  description: x.detail.description, estimatedCost: x.detail.estimatedCost, currencyCode: x.detail.currencyCode,
});

export function ActionFormModal({ open, defaults, edit, onClose, onSaved }: {
  open: boolean; defaults?: Partial<ActionValues>; edit?: Schemas['CorrectiveActionDetailViewDto']; onClose: () => void; onSaved?: (id: string) => void;
}) {
  const users = useUserOptions();
  const a = edit?.action;
  const dt = edit?.detail;
  return (
    <FormModal<ActionValues>
      open={open}
      width={720}
      title={a ? vi.common.edit : `${vi.common.create} ${vi.rsk.actions.toLowerCase()}`}
      initialValues={edit && dt ? actionValues(edit) : { currencyCode: 'VND', dueDate: dayjs().add(1, 'month'), ...defaults }}
      versioned={a ? {
        rowVersion: a.rowVersion,
        reload: async () => {
          const x = await unwrap(api.GET('/api/v1/Corrective_Action/{id}', { params: { path: { id: a.id } } }));
          return { values: actionValues(x), rowVersion: x.action.rowVersion };
        },
        compare: [
          { name: 'title', label: vi.rsk.title },
          { name: 'description', label: vi.pur.description },
          { name: 'ownerUserId', label: vi.rsk.owner, format: (v) => users.name(v as string | null) || '—' },
          { name: 'dueDate', label: vi.rsk.dueDate },
          { name: 'estimatedCost', label: vi.rsk.estimatedCost, format: (v) => (v === null || v === undefined ? '—' : formatAmount(v as number)) },
        ],
      } : undefined}
      onSubmit={async (v, rv) => {
        const common = {
          projectTaskId: v.projectTaskId || null, ownerUserId: v.ownerUserId, dueDate: toDateOnly(v.dueDate) ?? '', title: v.title,
          description: v.description, estimatedCost: v.estimatedCost ?? null, currencyCode: v.currencyCode || null,
        };
        const saved = a
          ? await unwrap(api.PATCH('/api/v1/Corrective_Action/{id}', { params: { path: { id: a.id } }, body: common, headers: ifMatch(rv ?? a.rowVersion) }))
          : await unwrap(api.POST('/api/v1/Corrective_Action', { body: { ...common, riskId: v.riskId || null, incidentId: v.incidentId || null } }));
        onSaved?.(saved.action.id);
      }}
      invalidate={[['correctiveAction'], ['risk'], ['incident']]}
      onClose={onClose}
    >
      {!a && (
        <Row gutter={12}>
          <Col span={12}><Form.Item name="riskId" label={vi.rsk.risks} rules={[uuidRule]}><ResourceSelect type="Risk" /></Form.Item></Col>
          <Col span={12}><Form.Item name="incidentId" label={vi.rsk.incidents} rules={[uuidRule]}><ResourceSelect type="Incident" /></Form.Item></Col>
        </Row>
      )}
      <Form.Item name="title" label={vi.rsk.title} rules={required}><Input /></Form.Item>
      <Form.Item name="description" label={vi.pur.description} rules={required}><Input.TextArea rows={3} /></Form.Item>
      <Row gutter={12}>
        <Col span={12}><Form.Item name="ownerUserId" label={vi.rsk.owner} rules={required}><UserSelect /></Form.Item></Col>
        <Col span={12}><Form.Item name="dueDate" label={vi.rsk.dueDate} rules={required}><DatePicker format="DD/MM/YYYY" style={{ width: '100%' }} /></Form.Item></Col>
      </Row>
      <Row gutter={12}>
        <Col span={16}><Form.Item name="estimatedCost" label={vi.rsk.estimatedCost}><InputNumber min={0} style={{ width: '100%' }} /></Form.Item></Col>
        <Col span={8}><Form.Item name="currencyCode" label={vi.rsk.currency}><Input maxLength={3} /></Form.Item></Col>
      </Row>
      {/* Hai ô (dự án → công việc) cần đủ chiều ngang – lỗi UI 2026-11-22: đặt riêng một dòng. */}
      <Form.Item name="projectTaskId" label={vi.rsk.projectTask} rules={[uuidRule]}><ProjectTaskSelect /></Form.Item>
    </FormModal>
  );
}

type Modal = 'edit' | 'complete' | 'verify' | 'reschedule' | 'cancel' | null;

function ActionDrawer({ actionId, onClose }: { actionId: string | null; onClose: () => void }) {
  const { can, me } = useAuth();
  const users = useUserOptions();
  const [modal, setModal] = useState<Modal>(null);
  const key = ['correctiveAction', 'detail', actionId];
  const q = useQuery({ queryKey: key, queryFn: () => unwrap(api.GET('/api/v1/Corrective_Action/{id}', { params: { path: { id: actionId! } } })), enabled: actionId !== null });
  const v = q.data;
  const a = v?.action;
  const tag = a ? ifMatch(a.rowVersion) : undefined;
  const act = useApiMutation(
    async (action: 'Start' | 'Submit'): Promise<unknown> => action === 'Start'
      ? unwrap(api.POST('/api/v1/Corrective_Action/{id}/Start', { params: { path: { id: a!.id } }, headers: tag }))
      : unwrap(api.POST('/api/v1/Corrective_Action/{id}/Submit', { params: { path: { id: a!.id } } })),
    { invalidate: [['correctiveAction'], ['workflowTask'], ['workflowProgress']] },
  );
  const close = () => setModal(null);
  const isOwner = a?.ownerUserId === me?.userId;
  return (
    <Drawer open={actionId !== null} onClose={onClose} width={860} destroyOnHidden title={v?.detail.title ?? vi.common.loading}>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {a && v && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={vi.common.status}><StatusTag status={a.status} /></Descriptions.Item>
            <Descriptions.Item label={vi.rsk.owner}>{users.name(a.ownerUserId)}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.dueDate}><span style={{ color: v.overdue ? '#cf1322' : undefined }}>{formatDate(a.dueDate)}</span></Descriptions.Item>
            <Descriptions.Item label={vi.rsk.estimatedCost}>{formatAmount(v.detail.estimatedCost, v.detail.currencyCode)} / {formatAmount(v.detail.actualCost, v.detail.currencyCode)}</Descriptions.Item>
            <Descriptions.Item label={vi.pur.description} span={2}>{v.detail.description}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.complete} span={2}>{v.detail.completionNote}</Descriptions.Item>
            <Descriptions.Item label={vi.rsk.verify} span={2}>{a.effectivenessResult}</Descriptions.Item>
          </Descriptions>
          <Space wrap>
            {a.status === 'Draft' && can(P.correctiveAction.manage) && <Button size="small" onClick={() => setModal('edit')}>{vi.common.edit}</Button>}
            {a.status === 'Draft' && !a.riskId && can(P.correctiveAction.submit) && (
              <SubmitButton resourceType="Corrective_Action" onConfirm={() => act.mutate('Submit')} />
            )}
            {a.status === 'Open' && isOwner && <ConfirmButton title={`${vi.shared.start}?`} onConfirm={() => act.mutate('Start')}>{vi.shared.start}</ConfirmButton>}
            {['Open', 'In_Progress'].includes(a.status) && isOwner && <Button size="small" type="primary" onClick={() => setModal('complete')}>{vi.rsk.complete}</Button>}
            {a.status === 'Completed' && can(P.correctiveAction.verify) && !isOwner && <Button size="small" type="primary" onClick={() => setModal('verify')}>{vi.rsk.verify}</Button>}
            {['Open', 'In_Progress'].includes(a.status) && can(P.correctiveAction.manage) && <Button size="small" onClick={() => setModal('reschedule')}>{vi.rsk.reschedule}</Button>}
            {!['Closed', 'Cancelled'].includes(a.status) && can(P.correctiveAction.manage) && <Button size="small" danger onClick={() => setModal('cancel')}>{vi.shared.cancel}</Button>}
          </Space>
          <ActionFormModal open={modal === 'edit'} edit={v} onClose={close} />
          <FormModal<{ note: string; actualCost: number | null; currencyCode: string | null }> open={modal === 'complete'} title={vi.rsk.complete}
            initialValues={{ currencyCode: v.detail.currencyCode }}
            extra={<Alert type="info" showIcon message={vi.labels.dinhKemBangChungOVan} style={{ marginBottom: 12 }} />}
            onSubmit={(x) => unwrap(api.POST('/api/v1/Corrective_Action/{id}/Complete', { params: { path: { id: a.id } }, body: { note: x.note, actualCost: x.actualCost ?? null, currencyCode: x.currencyCode || null }, headers: tag }))}
            invalidate={[['correctiveAction']]} onClose={close}>
            <Form.Item name="note" label={vi.shared.note} rules={required}><Input.TextArea rows={3} /></Form.Item>
            <Space>
              <Form.Item name="actualCost" label={vi.rsk.actualCost}><InputNumber min={0} style={{ width: 200 }} /></Form.Item>
              <Form.Item name="currencyCode" label={vi.rsk.currency}><Input maxLength={3} style={{ width: 80 }} /></Form.Item>
            </Space>
          </FormModal>
          <FormModal<{ effective: boolean; result: string; newDueDate: Dayjs | null }> open={modal === 'verify'} title={vi.rsk.verify}
            initialValues={{ effective: true }}
            extra={<Alert type="info" showIcon message={vi.rsk.verifyHint} style={{ marginBottom: 12 }} />}
            onSubmit={(x) => unwrap(api.POST('/api/v1/Corrective_Action/{id}/Verify', { params: { path: { id: a.id } }, body: { effective: x.effective, result: x.result, newDueDate: toDateOnly(x.newDueDate) }, headers: tag }))}
            invalidate={[['correctiveAction'], ['risk']]} onClose={close}>
            <Form.Item name="effective" valuePropName="checked"><Checkbox>{vi.rsk.effective}</Checkbox></Form.Item>
            <Form.Item name="result" label={vi.shared.result} rules={required}><Input.TextArea rows={3} /></Form.Item>
            <Form.Item name="newDueDate" label={vi.rsk.newDueDate}><DatePicker format="DD/MM/YYYY" /></Form.Item>
          </FormModal>
          <FormModal<{ dueDate: Dayjs; reason: string }> open={modal === 'reschedule'} title={vi.rsk.reschedule}
            initialValues={{ dueDate: fromDateOnly(a.dueDate) ?? dayjs() }}
            onSubmit={(x) => unwrap(api.POST('/api/v1/Corrective_Action/{id}/Reschedule', { params: { path: { id: a.id } }, body: { dueDate: toDateOnly(x.dueDate) ?? '', reason: x.reason }, headers: tag }))}
            invalidate={[['correctiveAction']]} onClose={close}>
            <Form.Item name="dueDate" label={vi.rsk.dueDate} rules={required}><DatePicker format="DD/MM/YYYY" /></Form.Item>
            <Form.Item name="reason" label={vi.shared.reason} rules={required}><Input.TextArea rows={2} /></Form.Item>
          </FormModal>
          <ReasonModal open={modal === 'cancel'} title={vi.shared.cancel}
            onSubmit={(reason) => unwrap(api.POST('/api/v1/Corrective_Action/{id}/Cancel', { params: { path: { id: a.id } }, body: { reason }, headers: tag }))}
            invalidate={[['correctiveAction']]} onClose={close} />
        </Space>
      )}
    </Drawer>
  );
}
