import { InboxOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Alert, App, Collapse, DatePicker, Form, Input, Modal, Spin, Typography, Upload } from 'antd';
import type { Dayjs } from 'dayjs';
import dayjs from 'dayjs';
import { useState } from 'react';
import { rawFetch, type Schemas } from '@/api/client';
import { errorMessage, toFormFieldErrors } from '@/api/problem';
import { toDateOnly } from '@/shared/dates';
import { employeeLabel, useEmployeeLabelsVersion } from '@/shared/employeeLabels';
import { useEmployeeOptions } from '@/shared/lookups';
import { CreateDocumentModal, nameFromFile } from './CreateDocumentModal';
import { tx } from '@/i18n';

type Profile = Schemas['AttachmentProfileViewDto'];
type UploadResult = Schemas['AttachmentUploadResultDto'];
const t = tx.document;

/** Hồ sơ nghiệp vụ đang đính kèm tệp: điền mẫu tên ({ma_nv} {ten_nv} {ma_ho_so} {ngay}) và lấy đơn vị quản lý theo nhân viên. */
export interface AttachmentSubject {
  employeeId?: string | null;
  employeeCode?: string | null;
  employeeName?: string | null;
  recordCode?: string | null;
}

/** Điền mẫu tên văn bản; token thiếu dữ liệu bị bỏ, khoảng trắng/gạch thừa được gọn lại. */
export function renderNameTemplate(template: string | null | undefined, subject: AttachmentSubject | undefined, today: Dayjs = dayjs()): string {
  if (!template?.trim()) return '';
  const values: Record<string, string> = {
    ma_nv: subject?.employeeCode ?? '',
    ten_nv: subject?.employeeName ?? '',
    ma_ho_so: subject?.recordCode ?? '',
    ngay: today.format('DD/MM/YYYY'),
  };
  return template
    .replace(/\{(\w+)\}/g, (_, k: string) => values[k] ?? '')
    .replace(/\s+/g, ' ')
    .replace(/\s*[–-]\s*$/u, '')
    .trim()
    .slice(0, 255);
}

interface OtherValues {
  name?: string;
  number?: string;
  documentDate?: Dayjs | null;
  summary?: string;
}

/**
 * Tải tệp đính kèm theo nơi đính kèm (TN-12, chốt 2026-12-10): loại văn bản, hướng, mẫu tên lấy từ cấu hình của nơi đính kèm; đơn vị quản lý lấy theo
 * nhân viên của hồ sơ (hoặc đơn vị của người tải). Lưu xong máy chủ tự trình duyệt theo chế độ duyệt của loại; không cần duyệt → phát hành ngay, cấp số tự động.
 * Nơi chưa cấu hình → hộp thêm văn bản đầy đủ như trước.
 */
export function AttachmentUploadModal({ context, subject, onClose, onCreated }: {
  context: string;
  subject?: AttachmentSubject;
  onClose: () => void;
  onCreated: (id: string, label: string) => void;
}) {
  const [form] = Form.useForm<OtherValues>();
  const [file, setFile] = useState<File | null>(null);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  const employees = useEmployeeOptions();
  useEmployeeLabelsVersion();
  // Mẫu tên cần mã/tên nhân viên: hồ sơ chỉ truyền id → tra từ danh mục ("mã · tên").
  const label = subject?.employeeId && !subject.employeeName
    ? employees.byId(subject.employeeId) ?? employeeLabel(subject.employeeId) ?? null
    : null;
  const [labelCode, ...labelName] = (label ?? '').split(' · ');
  const who: AttachmentSubject | undefined = label
    ? { ...subject, employeeCode: subject?.employeeCode ?? labelCode, employeeName: labelName.join(' · ') || null }
    : subject;
  const profile = useQuery({
    queryKey: ['documentAttachmentProfile', 'context', context],
    queryFn: async (): Promise<Profile | null> => {
      // 204 = nơi đính kèm chưa cấu hình → hộp thêm văn bản đầy đủ.
      const response = await rawFetch(`/api/v1/Document_Attachment_Profile/By_Context/${encodeURIComponent(context)}`);
      return response.status === 204 ? null : ((await response.json()) as Profile);
    },
    staleTime: 60_000,
    retry: false,
  });

  if (profile.isLoading) {
    return (
      <Modal open title={tx.shared.attachUploadTitle} footer={null} onCancel={onClose}>
        <div style={{ textAlign: 'center', padding: 24 }}><Spin /></div>
      </Modal>
    );
  }
  if (!profile.data) {
    return <CreateDocumentModal open title={tx.shared.uploadDocumentTitle} defaultDirection="Internal" onClose={onClose} onCreated={onCreated} />;
  }

  const p = profile.data;
  const suggestedName = renderNameTemplate(p.profile.nameTemplate, who) || (file ? nameFromFile(file.name) : '');
  // Số nhập tay chỉ có nghĩa với loại "Nhập tay" (hoặc văn bản đến); loại tự động / không đánh số → ẩn ô số.
  const typedNumber = p.numberMode === 'Manual' || p.profile.direction === 'Incoming';

  const submit = async () => {
    let v: OtherValues;
    try {
      v = await form.validateFields();
    } catch {
      return;
    }
    if (!file) {
      setError(t.fileHint);
      return;
    }
    setSaving(true);
    setError(null);
    try {
      const body = new FormData();
      body.append('file', file);
      body.append('context', context);
      body.append('name', v.name?.trim() || suggestedName || nameFromFile(file.name));
      if (subject?.employeeId) body.append('subjectEmployeeId', subject.employeeId);
      if (typedNumber && v.number?.trim()) body.append('number', v.number.trim());
      if (v.documentDate) body.append('documentDate', toDateOnly(v.documentDate)!);
      if (v.summary?.trim()) body.append('summary', v.summary.trim());
      const result = (await (await rawFetch('/api/v1/Document_Registry/Attachment', { method: 'POST', body })).json()) as UploadResult;
      await queryClient.invalidateQueries({ queryKey: ['document'] });
      const number = result.entry.detail?.number;
      const text = (tx.shared.attachSaved[result.outcome] ?? tx.shared.attachSaved.Draft).replace('{n}', number ? ` ${number}` : '');
      if (result.outcome === 'Published' || result.outcome === 'Pending_Approval') message.success(text);
      else message.warning(result.message ? `${text} ${result.message}` : text);
      onCreated(result.entry.document.id, `${result.entry.document.code} · ${result.entry.document.name}`);
    } catch (e) {
      const fields = toFormFieldErrors(e);
      if (fields.length > 0) form.setFields(fields as Parameters<typeof form.setFields>[0]);
      setError(errorMessage(e));
    } finally {
      setSaving(false);
    }
  };

  const contextLabel = t.attachmentContexts[context] ?? context;
  return (
    <Modal open title={`${tx.shared.attachUploadTitle} – ${contextLabel}`} width={620} okText={tx.common.save} confirmLoading={saving}
      onOk={() => void submit()} onCancel={onClose} destroyOnHidden>
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 12 }} />}
      <Typography.Paragraph type="secondary" style={{ marginBottom: 12 }}>
        {tx.shared.attachUploadHint} {t.type}: <b>{p.typeSymbol} – {p.typeName}</b> · {t.directions[p.profile.direction as keyof typeof t.directions] ?? p.profile.direction}
        {' · '}{t.numberModes[p.numberMode] ?? p.numberMode}
      </Typography.Paragraph>
      <Form form={form} layout="vertical" preserve={false}>
        <Upload.Dragger maxCount={1} multiple={false} accept=".pdf,.docx,.xlsx,.png,.jpg,.jpeg" fileList={file ? [{ uid: '1', name: file.name, status: 'done' }] : []}
          beforeUpload={(f) => { setFile(f); setError(null); return false; }} onRemove={() => setFile(null)} style={{ marginBottom: 16 }}>
          <p className="ant-upload-drag-icon"><InboxOutlined /></p>
          <p>{t.file}</p>
          <Typography.Text type="secondary">{t.fileHint}</Typography.Text>
        </Upload.Dragger>
        <Form.Item name="name" label={t.name} extra={tx.shared.nameFromFileHint}>
          <Input maxLength={255} placeholder={suggestedName || undefined} />
        </Form.Item>
        <Collapse ghost size="small" items={[{
          key: 'other',
          label: tx.shared.attachOtherInfo,
          forceRender: true,
          children: (
            <>
              {typedNumber && (
                <Form.Item name="number" label={t.number} extra={t.numberHint}>
                  <Input maxLength={50} placeholder={tx.labels.t12QdBv} />
                </Form.Item>
              )}
              <Form.Item name="documentDate" label={t.documentDate}>
                <DatePicker format="DD/MM/YYYY" />
              </Form.Item>
              <Form.Item name="summary" label={t.summary}>
                <Input.TextArea rows={2} maxLength={2000} showCount />
              </Form.Item>
            </>
          ),
        }]} />
      </Form>
    </Modal>
  );
}
