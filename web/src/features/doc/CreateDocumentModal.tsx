import { InboxOutlined } from '@ant-design/icons';
import { useQueryClient } from '@tanstack/react-query';
import { Alert, App, Form, Input, Modal, Space, Typography, Upload } from 'antd';
import type { Dayjs } from 'dayjs';
import { useMemo, useState } from 'react';
import { rawFetch, type Schemas } from '@/api/client';
import { errorMessage, toFormFieldErrors } from '@/api/problem';
import { toDateOnly } from '@/shared/dates';
import { DetailFields, toDetailRequest, useDocumentTypes, type DetailValues } from './RegistryParts';
import { tx } from '@/i18n';

type Entry = Schemas['RegistryEntryDto'];
const t = tx.document;

interface CreateValues extends DetailValues {
  code?: string;
  name?: string;
  classification: string;
  effectiveFrom?: Dayjs | null;
  effectiveTo?: Dayjs | null;
}

/** Tên văn bản gợi ý từ tên tệp: bỏ phần mở rộng, đổi gạch dưới/gạch ngang thành khoảng trắng. */
export function nameFromFile(fileName: string): string {
  return fileName.replace(/\.[^.]+$/, '').replace(/[_-]+/g, ' ').replace(/\s+/g, ' ').trim().slice(0, 255);
}

/**
 * Thêm văn bản kèm tệp một bước (chốt 2026-11-14): thông tin đến/đi + tệp; máy chủ kiểm tra quyền DOC.Document.Create, loại/dung lượng tệp trước khi tạo.
 * Dùng ở Sổ văn bản và ngay trong ô chọn văn bản của các màn nghiệp vụ (chứng chỉ, hợp đồng… – chọn văn bản có sẵn hoặc tải tệp mới).
 * <paramref name="defaultDirection"/>: hướng mặc định (ô chọn văn bản dùng "Nội bộ" vì phần lớn là chứng từ, bằng chứng nội bộ).
 */
export function CreateDocumentModal({ open, onClose, onCreated, defaultDirection = 'Outgoing', title }: {
  open: boolean;
  onClose: () => void;
  onCreated: (id: string, label: string) => void;
  defaultDirection?: 'Outgoing' | 'Incoming' | 'Internal';
  title?: string;
}) {
  const [form] = Form.useForm<CreateValues>();
  const [file, setFile] = useState<File | null>(null);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const queryClient = useQueryClient();
  const { message } = App.useApp();
  const types = useDocumentTypes();
  const initial = useMemo(() => ({ direction: defaultDirection, urgency: 'Normal', classification: 'Thường' }), [defaultDirection]);

  const pickFile = (f: File) => {
    setFile(f);
    setError(null);
  };
  // Tên văn bản để trống → lấy theo tên tệp (hiện sẵn ở chỗ gợi ý của ô). Không ghi vào biểu mẫu bằng setFieldValue/setFields:
  // antd so sánh sâu toàn bộ giá trị và báo cảnh báo "circular references" khi có ô chọn tệp.
  const suggestedName = file ? nameFromFile(file.name) : '';

  const submit = async () => {
    let v: CreateValues;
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
      const detail = toDetailRequest(v);
      const body = new FormData();
      body.append('file', file);
      body.append('name', v.name?.trim() || suggestedName);
      body.append('classification', v.classification);
      if (v.code?.trim()) body.append('code', v.code.trim());
      Object.entries(detail).forEach(([k, value]) => { if (value !== null && value !== undefined) body.append(k, String(value)); });
      if (v.effectiveFrom) body.append('effectiveFrom', toDateOnly(v.effectiveFrom)!);
      if (v.effectiveTo) body.append('effectiveTo', toDateOnly(v.effectiveTo)!);
      const created = (await (await rawFetch('/api/v1/Document_Registry', { method: 'POST', body })).json()) as Entry;
      await queryClient.invalidateQueries({ queryKey: ['document'] });
      message.success(t.created);
      form.resetFields();
      setFile(null);
      onCreated(created.document.id, `${created.document.code} · ${created.document.name}`);
    } catch (e) {
      const fields = toFormFieldErrors(e);
      if (fields.length > 0) form.setFields(fields as Parameters<typeof form.setFields>[0]);
      setError(errorMessage(e));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal open={open} title={title ?? t.create} width={820} okText={tx.common.save} confirmLoading={saving} onOk={() => void submit()} onCancel={onClose}
      destroyOnHidden>
      {types.data && types.data.length === 0 && <Alert type="warning" showIcon message={t.noTypes} style={{ marginBottom: 12 }} />}
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 12 }} />}
      <Form form={form} layout="vertical" initialValues={initial} preserve={false}>
        <Upload.Dragger maxCount={1} multiple={false} accept=".pdf,.docx,.xlsx,.png,.jpg,.jpeg" fileList={file ? [{ uid: '1', name: file.name, status: 'done' }] : []}
          beforeUpload={(f) => { pickFile(f); return false; }} onRemove={() => setFile(null)} style={{ marginBottom: 16 }}>
          <p className="ant-upload-drag-icon"><InboxOutlined /></p>
          <p>{t.file}</p>
          <Typography.Text type="secondary">{t.fileHint}</Typography.Text>
        </Upload.Dragger>
        <Space wrap align="start">
          <Form.Item name="name" label={t.name} extra={file ? tx.shared.nameFromFileHint : undefined}
            rules={[{ validator: (_, v?: string) => (v?.trim() || suggestedName ? Promise.resolve() : Promise.reject(new Error(tx.common.required))) }]}
            style={{ width: 460 }}>
            <Input maxLength={255} placeholder={suggestedName || undefined} />
          </Form.Item>
          <Form.Item name="code" label={tx.common.code} extra={t.codeHint} style={{ width: 200 }}>
            <Input maxLength={50} />
          </Form.Item>
          <Form.Item name="classification" label={t.classification} rules={[{ required: true, message: tx.common.required }]} style={{ width: 100 }}>
            <Input maxLength={100} />
          </Form.Item>
        </Space>
        <DetailFields />
      </Form>
    </Modal>
  );
}
