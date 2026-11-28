import { DownloadOutlined, SafetyCertificateOutlined, UploadOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, AutoComplete, Button, DatePicker, Descriptions, Drawer, Form, Input, Modal, Space, Table, Tabs, Typography, Upload } from 'antd';
import { ResourceByTypeSelect } from '@/shared/ResourceSelect';
import type { Dayjs } from 'dayjs';
import { useState } from 'react';
import { api, downloadFile, ifMatch, rawFetch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { vi } from '@/i18n/vi';
import { formatDate, formatDateTime, toDateOnly } from '@/shared/dates';
import { ConfirmButton } from '@/shared/PageParts';
import { StatusTag } from '@/shared/StatusTag';
import { SigningStatusTag, SmartCaSignModal, useSigningAvailability } from '@/shared/SmartCaSign';
import { WorkflowProgress } from '@/shared/WorkflowProgress';
import { useApprovalPolicy } from '@/shared/approvalPolicy';
import { onValid } from '@/shared/forms';
import { useApiMutation } from '@/shared/useApiMutation';
import { AssignmentsTab, ReadRequirementsTab, RegistryBlock } from './DocumentWork';

type DocumentDto = Schemas['DocumentDto'];
type Version = Schemas['DocumentVersionDto'];
type Link = Schemas['DocumentLinkDto'];

function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

type Transition = 'Sign' | 'Publish' | 'Supersede' | 'Archive';

/** Thao tác vòng đời theo trạng thái (Document.cs – AC08): Reviewed→Signed/Published, Signed→Published, Published→Superseded/Archived. */
const TRANSITIONS: Record<string, Transition[]> = {
  Reviewed: ['Sign', 'Publish'],
  Signed: ['Publish'],
  Published: ['Supersede', 'Archive'],
  Superseded: ['Archive'],
};

const TRANSITION_PERMISSION: Record<Transition, string> = {
  Sign: P.document.sign,
  Publish: P.document.publish,
  Supersede: P.document.archive,
  Archive: P.document.archive,
};

const TRANSITION_LABEL: Record<Transition, string> = {
  Sign: vi.document.sign,
  Publish: vi.document.publish,
  Supersede: vi.document.supersede,
  Archive: vi.document.archive,
};

export function DocumentDrawer({ documentId, onClose }: { documentId: string | null; onClose: () => void }) {
  const { can } = useAuth();
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  const [uploading, setUploading] = useState(false);
  const [file, setFile] = useState<File | null>(null);
  const [linking, setLinking] = useState(false);
  const [uploadForm] = Form.useForm<{ effectiveFrom: Dayjs | null; effectiveTo: Dayjs | null }>();
  const [linkForm] = Form.useForm<Schemas['CreateDocumentLinkRequest']>();

  const doc = useQuery({
    queryKey: ['document', 'detail', documentId],
    queryFn: () => unwrap(api.GET('/api/v1/Document/{id}', { params: { path: { id: documentId! } } })),
    enabled: documentId !== null,
  });
  const versions = useQuery({
    queryKey: ['document', 'versions', documentId],
    queryFn: () => unwrap(api.GET('/api/v1/Document/{id}/Versions', { params: { path: { id: documentId! } } })),
    enabled: documentId !== null,
  });
  // Ký số VNPT SmartCA (2026-11-28): trạng thái ký số riêng, không đổi trạng thái quy trình.
  const [signing, setSigning] = useState(false);
  // Chế độ trình duyệt / trình ký (ADR-0010): đổi nhãn Trình → Xác nhận, ẩn bước ký, phát hành một bước.
  const policy = useApprovalPolicy('Document');
  const signingAvailability = useSigningAvailability();
  const digital = useQuery({
    queryKey: ['document', 'signing', documentId],
    queryFn: () => unwrap(api.GET('/api/v1/Document/{id}/Digital_Signing', { params: { path: { id: documentId! } } })),
    enabled: documentId !== null,
  });
  const links = useQuery({
    queryKey: ['document', 'links', documentId],
    queryFn: () => unwrap(api.GET('/api/v1/Document/{id}/Links', { params: { path: { id: documentId! } } })),
    enabled: documentId !== null,
  });

  const d = doc.data;
  const isDraft = d?.status === 'Draft';
  const canUpdate = can(P.document.update) && isDraft;

  /** Tắt cả trình duyệt lẫn trình ký: một nút Phát hành từ Nháp (Publish_Direct). */
  const oneStep = !policy.approvalEnabled && policy.signingMode === 'Off';
  const publishDirect = useApiMutation(
    (x: DocumentDto) => unwrap(api.POST('/api/v1/Document/{id}/Publish_Direct', { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) })),
    { invalidate: [['document'], ['workflowProgress']], success: vi.common.done },
  );

  const submit = useApiMutation(
    (x: DocumentDto) => unwrap(api.POST('/api/v1/Document/{id}/Submit', { params: { path: { id: x.id } } })),
    { invalidate: [['document'], ['workflowTask'], ['workflowProgress']], success: vi.common.submitted },
  );

  const transition = useApiMutation(
    ({ x, action }: { x: DocumentDto; action: Transition }) => {
      const opts = { params: { path: { id: x.id } }, headers: ifMatch(x.rowVersion) };
      switch (action) {
        case 'Sign':
          return unwrap(api.POST('/api/v1/Document/{id}/Sign', opts));
        case 'Publish':
          return unwrap(api.POST('/api/v1/Document/{id}/Publish', opts));
        case 'Supersede':
          return unwrap(api.POST('/api/v1/Document/{id}/Supersede', opts));
        case 'Archive':
          return unwrap(api.POST('/api/v1/Document/{id}/Archive', opts));
      }
    },
    { invalidate: [['document']] },
  );

  const addLink = useApiMutation(
    (body: Schemas['CreateDocumentLinkRequest']) =>
      unwrap(api.POST('/api/v1/Document/{id}/Links', { params: { path: { id: documentId! } }, body })),
    { invalidate: [['document', 'links']], onSuccess: () => setLinking(false) },
  );

  const doUpload = onValid(uploadForm, async (v) => {
    if (!file || !documentId) return;
    const form = new FormData();
    form.append('file', file);
    const from = toDateOnly(v.effectiveFrom);
    const to = toDateOnly(v.effectiveTo);
    if (from) form.append('effectiveFrom', from);
    if (to) form.append('effectiveTo', to);
    setUploading(true);
    try {
      await rawFetch(`/api/v1/Document/${documentId}/Versions`, { method: 'POST', body: form });
      await queryClient.invalidateQueries({ queryKey: ['document', 'versions', documentId] });
      message.success(vi.common.saved);
      setFile(null);
      uploadForm.resetFields();
    } catch (e) {
      message.error(errorMessage(e), 6);
    } finally {
      setUploading(false);
    }
  });

  const download = async (v: Version) => {
    try {
      await downloadFile(`/api/v1/Document_Version/${v.id}/Download`, v.fileName);
    } catch (e) {
      message.error(errorMessage(e), 6);
    }
  };

  return (
    <Drawer open={documentId !== null} onClose={onClose} width={960} title={d ? `${d.code} · ${d.name}` : vi.common.loading} destroyOnHidden>
      {doc.error && <Alert type="error" showIcon message={errorMessage(doc.error)} />}
      {d && (
        <Space direction="vertical" size="middle" style={{ width: '100%' }}>
          {/* Chốt 2026-11-14: thông tin văn bản đến/đi theo đơn vị + loại. */}
          <RegistryBlock documentId={d.id} status={d.status} />
          <Descriptions size="small" bordered column={2}>
            <Descriptions.Item label={vi.common.code}>{d.code}</Descriptions.Item>
            <Descriptions.Item label={vi.common.status}>
              <StatusTag status={d.status} />
            </Descriptions.Item>
            <Descriptions.Item label={vi.common.name} span={2}>
              {d.name}
            </Descriptions.Item>
            <Descriptions.Item label={vi.document.typeCode}>{d.type}</Descriptions.Item>
            <Descriptions.Item label={vi.document.classification}>{d.classification}</Descriptions.Item>
            <Descriptions.Item label={vi.workflowProgress.label} span={2}>
              <WorkflowProgress resourceType="Document" resourceId={d.id} />
            </Descriptions.Item>
            <Descriptions.Item label={vi.signing.status} span={2}>
              <Space wrap>
                <SigningStatusTag info={digital.data?.[0]} />
                {digital.data?.[0]?.signerName && <Typography.Text type="secondary">{vi.signing.signedBy}: {digital.data[0].signerName}</Typography.Text>}
                {digital.data?.[0]?.status === 'Failed' && digital.data[0].error && <Typography.Text type="danger">{digital.data[0].error}</Typography.Text>}
              </Space>
            </Descriptions.Item>
            <Descriptions.Item label={vi.common.createdAt}>{formatDateTime(d.createdAt)}</Descriptions.Item>
            <Descriptions.Item label={vi.common.updatedAt}>{formatDateTime(d.updatedAt)}</Descriptions.Item>
          </Descriptions>

          <Space wrap>
            {isDraft && can(P.document.submit) && !(oneStep && can(P.document.publish)) && (
              <ConfirmButton title={policy.approvalEnabled ? vi.common.submitConfirm : vi.approvalMode.confirmHint} onConfirm={() => submit.mutate(d)} loading={submit.isPending}>
                {policy.approvalEnabled ? vi.common.submit : vi.approvalMode.confirm}
              </ConfirmButton>
            )}
            {isDraft && oneStep && can(P.document.submit) && can(P.document.publish) && (
              <ConfirmButton title={vi.approvalMode.publishDirectConfirm} onConfirm={() => publishDirect.mutate(d)} loading={publishDirect.isPending}>
                {vi.approvalMode.publishDirect}
              </ConfirmButton>
            )}
            {(TRANSITIONS[d.status] ?? [])
              .filter((a) => can(TRANSITION_PERMISSION[a]))
              // Tắt trình ký: ẩn Ghi nhận đã ký; bắt buộc ký: chưa ký thì chưa hiện Phát hành.
              .filter((a) => !(a === 'Sign' && policy.signingMode === 'Off') && !(a === 'Publish' && d.status === 'Reviewed' && policy.signingMode === 'Required'))
              .map((a) => (
                <ConfirmButton key={a} title={`${TRANSITION_LABEL[a]} ${d.code}?`} danger={a === 'Archive'} onConfirm={() => transition.mutate({ x: d, action: a })}>
                  {TRANSITION_LABEL[a]}
                </ConfirmButton>
              ))}
            {(d.status === 'Reviewed' || d.status === 'Signed') && can(P.document.sign) && signingAvailability.data?.enabled && policy.signingMode !== 'Off' && (
              <Button size="small" icon={<SafetyCertificateOutlined />} onClick={() => setSigning(true)}>{vi.signing.sign}</Button>
            )}
          </Space>
          <SmartCaSignModal
            open={signing}
            subject={`${d.code} – ${d.name}`}
            onClose={() => setSigning(false)}
            start={(signerIdNumber) => unwrap(api.POST('/api/v1/Document/{id}/Digital_Signing', { params: { path: { id: d.id } }, body: { signerIdNumber } }))}
            onFinished={() => {
              // Worker thêm phiên bản đã ký ngay sau khi lượt ký xong – tải lại lần nữa sau vài giây.
              const refresh = () => {
                void queryClient.invalidateQueries({ queryKey: ['document', 'signing', documentId] });
                void queryClient.invalidateQueries({ queryKey: ['document', 'versions', documentId] });
              };
              refresh();
              window.setTimeout(refresh, 3000);
            }}
          />

          {!isDraft && <Alert type="info" showIcon message={vi.document.draftOnly} />}

          <Tabs
            items={[
              {
                key: 'versions',
                label: vi.document.versions,
                children: (
                  <>
                    {canUpdate && (
                      <Form form={uploadForm} layout="inline" style={{ marginBottom: 12, rowGap: 8 }}>
                        <Form.Item>
                          <Upload
                            maxCount={1}
                            beforeUpload={(f) => {
                              setFile(f);
                              return false;
                            }}
                            onRemove={() => setFile(null)}
                            fileList={file ? [{ uid: '1', name: file.name, status: 'done' }] : []}
                          >
                            <Button icon={<UploadOutlined />}>{vi.document.fileName}</Button>
                          </Upload>
                        </Form.Item>
                        <Form.Item name="effectiveFrom" label={vi.common.effectiveFrom}>
                          <DatePicker format="DD/MM/YYYY" />
                        </Form.Item>
                        <Form.Item name="effectiveTo" label={vi.common.effectiveTo}>
                          <DatePicker format="DD/MM/YYYY" />
                        </Form.Item>
                        <Button type="primary" disabled={!file} loading={uploading} onClick={() => void doUpload()}>
                          {vi.document.upload}
                        </Button>
                      </Form>
                    )}
                    <Table<Version>
                      rowKey="id"
                      size="small"
                      loading={versions.isFetching}
                      dataSource={versions.data ?? []}
                      pagination={false}
                      columns={[
                        { title: vi.document.versionNumber, dataIndex: 'versionNumber', width: 90 },
                        { title: vi.document.fileName, dataIndex: 'fileName' },
                        { title: vi.document.size, dataIndex: 'sizeBytes', width: 100, render: (n: number) => formatSize(n) },
                        { title: vi.common.effectiveFrom, dataIndex: 'effectiveFrom', width: 110, render: formatDate },
                        { title: vi.common.effectiveTo, dataIndex: 'effectiveTo', width: 110, render: formatDate },
                        {
                          title: vi.document.checksum,
                          dataIndex: 'checksum',
                          width: 120,
                          render: (c: string) => <Typography.Text code copyable={{ text: c }}>{c.slice(0, 10)}</Typography.Text>,
                        },
                        {
                          title: '',
                          width: 110,
                          render: (_, v) =>
                            can(P.document.download) && (
                              <Button size="small" icon={<DownloadOutlined />} onClick={() => void download(v)}>
                                {vi.document.download}
                              </Button>
                            ),
                        },
                      ]}
                    />
                  </>
                ),
              },
              {
                key: 'links',
                label: vi.document.links,
                children: (
                  <>
                    {canUpdate && (
                      <Button style={{ marginBottom: 12 }} onClick={() => setLinking(true)}>
                        {vi.document.addLink}
                      </Button>
                    )}
                    <Table<Link>
                      rowKey="id"
                      size="small"
                      loading={links.isFetching}
                      dataSource={links.data ?? []}
                      pagination={false}
                      columns={[
                        { title: vi.document.sourceType, dataIndex: 'sourceType' },
                        { title: vi.document.sourceId, dataIndex: 'sourceId', render: (id: string) => <Typography.Text code>{id}</Typography.Text> },
                        { title: vi.document.accessPolicy, dataIndex: 'accessPolicy' },
                        { title: vi.common.createdAt, dataIndex: 'createdAt', width: 150, render: formatDateTime },
                      ]}
                    />
                  </>
                ),
              },
              { key: 'assignments', label: vi.document.assignments, children: <AssignmentsTab documentId={d.id} /> },
              { key: 'reads', label: vi.document.readRequirements, children: <ReadRequirementsTab documentId={d.id} status={d.status} /> },
            ]}
          />
        </Space>
      )}

      <Modal
        open={linking}
        title={vi.document.addLink}
        onCancel={() => setLinking(false)}
        okButtonProps={{ loading: addLink.isPending }}
        destroyOnHidden
        onOk={onValid(linkForm, (v) => addLink.mutate(v))}
      >
        <Form form={linkForm} layout="vertical" preserve={false}>
          <Form.Item name="sourceType" label={vi.document.sourceType} rules={[{ required: true, message: vi.common.required }, { max: 100 }]}>
            <AutoComplete
              placeholder="Employee, Department, Equipment…"
              options={Object.entries(vi.approval.resourceTypes).map(([value, label]) => ({ value, label: `${value} – ${label}` }))}
              filterOption={(input, o) => String(o?.label ?? "").toLowerCase().includes(input.toLowerCase())}
            />
          </Form.Item>
          <Form.Item
            name="sourceId"
            label={vi.document.sourceId}
            rules={[
              { required: true, message: vi.common.required },
              { pattern: /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i, message: 'UUID' },
            ]}
          >
            <ResourceByTypeSelect typeField="sourceType" />
          </Form.Item>
          <Form.Item name="accessPolicy" label={vi.document.accessPolicy} rules={[{ required: true, message: vi.common.required }, { max: 100 }]}>
            <Input />
          </Form.Item>
        </Form>
      </Modal>
    </Drawer>
  );
}
