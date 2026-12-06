import { DownloadOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { App, Button, Card, Form, Input, Radio, Select, Space, Table, type FormInstance } from 'antd';
import { useState } from 'react';
import { api, downloadFile, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { formatDateTime } from '@/shared/dates';
import { FormModal } from '@/shared/FormModal';
import { filterOption } from '@/shared/lookups';
import { ListToolbar, ReportFileButtons, useOpenParamEffect } from '@/shared/PageParts';
import { StatusTag, statusOptions } from '@/shared/StatusTag';
import { useListState } from '@/shared/useListState';
import { CampaignDrawer } from './CampaignDrawer';
import { HtmlPreview } from '@/shared/readable';
import { tx } from '@/i18n';

type Campaign = Schemas['EmailCampaignDto'];
type CampaignStatus = 'Draft' | 'Frozen' | 'Approved' | 'Scheduled' | 'Completed' | 'Cancelled';
const STATUSES: CampaignStatus[] = ['Draft', 'Frozen', 'Approved', 'Scheduled', 'Completed', 'Cancelled'];

interface CreateValues {
  mode: 'template' | 'free';
  templateId?: string;
  emailTemplateVersionId?: string;
  subject?: string;
  body?: string;
}

/** API-EML-01..06: đợt gửi email – soạn, người nhận, chốt, duyệt, xếp lịch, theo dõi thư (SQ07, AC05). */
export function CampaignsPage() {
  const { can } = useAuth();
  const { message } = App.useApp();
  const list = useListState();
  const [status, setStatus] = useState<CampaignStatus>();
  const [creating, setCreating] = useState(false);
  const [viewing, setViewing] = useState<string | null>(null);
  useOpenParamEffect((id) => setViewing(id));

  const q = useQuery({
    queryKey: ['campaign', 'list', list.query, status],
    queryFn: () => unwrap(api.GET('/api/v1/Email_Campaign', { params: { query: { ...list.query, ...(status ? { Status: status } : {}) } } })),
  });

  const report = async (section: 'Campaigns' | 'Messages' | 'Unknown') => {
    try {
      await downloadFile(`/api/v1/Email_Campaign/Report?Format=csv&Section=${section}`, `email-${section}.csv`);
    } catch (e) {
      message.error(errorMessage(e));
    }
  };

  return (
    <Card
      title={tx.eml.campaigns}
      extra={
        can(P.campaign.report) && (
          <Space>
            {(['Campaigns', 'Messages', 'Unknown'] as const).map((s) => (
              <Button key={s} size="small" icon={<DownloadOutlined />} onClick={() => void report(s)}>
                {tx.shared.downloadCsv} · {tx.shared.reportSections[s] ?? s}
              </Button>
            ))}
            <ReportFileButtons path="/api/v1/Email_Campaign/Report" name="bao-cao-email" />
          </Space>
        )
      }
    >
      <ListToolbar list={list} fields={q.data?.fields}
        onSearch={list.setSearch}
        onReload={() => void q.refetch()}
        exportType="Email_Campaign" exportParams={{ ...list.query, Status: status }}
        onCreate={can(P.campaign.create) ? () => setCreating(true) : undefined}
        filters={
          <Select allowClear placeholder={tx.common.status} style={{ width: 170 }} options={statusOptions(STATUSES)} value={status}
            onChange={(v) => { setStatus(v); list.resetPage(); }} />
        }
      />
      <Table<Campaign>
        rowKey="id"
        loading={q.isFetching}
        dataSource={q.data?.items ?? []}
        pagination={list.pagination(q.data)}
        columns={list.columns([
          { title: tx.eml.subject, dataIndex: 'subject' },
          { title: tx.eml.scheduleAt, dataIndex: 'scheduledAt', width: 160, render: formatDateTime },
          { title: tx.common.status, dataIndex: 'status', width: 140, render: (s: string) => <StatusTag status={s} /> },
          { title: tx.common.updatedAt, width: 150, render: (_, c) => formatDateTime(c.updatedAt ?? c.createdAt) },
          { title: '', width: 100, render: (_, c) => <Button size="small" onClick={() => setViewing(c.id)}>{tx.common.detail}</Button> },
        ], q.data)}
      />
      <CreateCampaignModal open={creating} onClose={() => setCreating(false)} onCreated={setViewing} />
      <CampaignDrawer campaignId={viewing} onClose={() => setViewing(null)} />
    </Card>
  );
}

function CreateCampaignModal({ open, onClose, onCreated }: { open: boolean; onClose: () => void; onCreated: (id: string) => void }) {
  return (
    <FormModal<CreateValues>
      open={open}
      width={760}
      title={`${tx.common.create} ${tx.eml.campaigns.toLowerCase()}`}
      initialValues={{ mode: 'template' }}
      onSubmit={async (v) => {
        const created = await unwrap(
          api.POST('/api/v1/Email_Campaign', {
            body:
              v.mode === 'template'
                ? { emailTemplateVersionId: v.emailTemplateVersionId ?? null, subject: null, body: null }
                : { emailTemplateVersionId: null, subject: v.subject ?? null, body: v.body ?? null },
          }),
        );
        onCreated(created.id);
      }}
      invalidate={[['campaign']]}
      onClose={onClose}
    >
      {(form) => <CreateFields form={form} />}
    </FormModal>
  );
}

function CreateFields({ form }: { form: FormInstance }) {
  const { can } = useAuth();
  const mode = Form.useWatch('mode', form);
  const templateId = Form.useWatch('templateId', form) as string | undefined;
  const templates = useQuery({
    queryKey: ['emailTemplate', 'options'],
    queryFn: () => unwrap(api.GET('/api/v1/Email_Template', { params: { query: { Page_Size: 200, Status: 'Active' } } })),
    enabled: can(P.emailTemplate.read),
  });
  const detail = useQuery({
    queryKey: ['emailTemplate', 'detail', templateId],
    queryFn: () => unwrap(api.GET('/api/v1/Email_Template/{id}', { params: { path: { id: templateId! } } })),
    enabled: !!templateId,
  });
  const required = [{ required: true, message: tx.common.required }];
  return (
    <>
      <Form.Item name="mode">
        <Radio.Group options={[{ value: 'template', label: tx.eml.fromTemplate }, { value: 'free', label: tx.eml.freeCompose }]} />
      </Form.Item>
      {mode === 'free' ? (
        <>
          <Form.Item name="subject" label={tx.eml.subject} rules={required}><Input /></Form.Item>
          <Form.Item name="body" label={tx.eml.body} rules={required}><Input.TextArea rows={10} /></Form.Item>
          <Form.Item noStyle shouldUpdate={(a, b) => a.body !== b.body}>
            {({ getFieldValue }) => (
              <Form.Item label={tx.readable.livePreview} extra={tx.readable.bodyHint}>
                <HtmlPreview html={getFieldValue('body')} minHeight={120} />
              </Form.Item>
            )}
          </Form.Item>
        </>
      ) : (
        <>
          <Form.Item name="templateId" label={tx.eml.templates} rules={required}>
            <Select showSearch filterOption={filterOption}
              options={(templates.data?.items ?? []).map((t) => ({ value: t.id, label: `${t.code} · ${t.name}` }))}
              onChange={() => form.setFieldValue('emailTemplateVersionId', undefined)} />
          </Form.Item>
          <Form.Item name="emailTemplateVersionId" label={tx.eqc.version} rules={required}
            extra={tx.labels.noiDungDuocSaoChepVao}>
            <Select disabled={!templateId}
              options={(detail.data?.versions ?? []).filter((v) => v.status === 'Active').map((v) => ({ value: v.id, label: `v${v.versionNumber} · ${v.subject}` }))} />
          </Form.Item>
        </>
      )}
    </>
  );
}
