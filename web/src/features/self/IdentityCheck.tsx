import { useEffect, useState } from 'react';
import { Alert, App, Button, Checkbox, Descriptions, Image, Input, Modal, Space, Spin, Table, Tag, Typography, Upload } from 'antd';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { api, rawFetch, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { formatDate, formatDateTime } from '@/shared/dates';
import { StatusTag } from '@/shared/StatusTag';
import { tx } from '@/i18n';

type IdentityView = Schemas['IdentityCheckViewDto'];

const MAX_BYTES = 6 * 1024 * 1024;

/** Xem trước ảnh chọn từ máy (URL tạm, thu hồi khi đổi/đóng). */
function usePreview(file: File | null) {
  const [url, setUrl] = useState<string | null>(null);
  useEffect(() => {
    if (!file) { setUrl(null); return undefined; }
    const objectUrl = URL.createObjectURL(file);
    setUrl(objectUrl);
    return () => URL.revokeObjectURL(objectUrl);
  }, [file]);
  return url;
}

function PhotoPicker({ label, file, onChange }: { label: string; file: File | null; onChange: (f: File | null) => void }) {
  const { message } = App.useApp();
  const preview = usePreview(file);
  return (
    <Space direction="vertical" size={4} style={{ width: 220 }}>
      <b>{label}</b>
      {preview
        ? <Image src={preview} alt={label} width={220} style={{ borderRadius: 6 }} />
        : <div style={{ width: 220, height: 138, border: '1px dashed var(--ems-border)', borderRadius: 6, display: 'grid', placeItems: 'center', color: 'var(--ems-text-secondary)' }}>
          {tx.self.identity.noPhoto}
        </div>}
      <Upload accept=".jpg,.jpeg,.png" showUploadList={false} beforeUpload={(f) => {
        if (f.size > MAX_BYTES) message.error(tx.self.identity.tooLarge);
        else onChange(f);
        return false;
      }}>
        <Button size="small">{file ? tx.self.identity.change : tx.self.identity.choose}</Button>
      </Upload>
    </Space>
  );
}

/**
 * Xác thực CCCD (bước 6, chốt 2026-12-06): tải ảnh hai mặt; máy chủ đọc QR trên ảnh, so với hồ sơ và lập đề nghị sửa thông tin (nháp) kèm ảnh làm chứng từ.
 * Nhân viên xem lại kết quả rồi trình duyệt ở bảng đề nghị (FR-HR-008).
 */
export function IdentityCheckModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const t = tx.self.identity;
  const queryClient = useQueryClient();
  const [front, setFront] = useState<File | null>(null);
  const [back, setBack] = useState<File | null>(null);
  const [updateProfile, setUpdateProfile] = useState(true);
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [result, setResult] = useState<IdentityView | null>(null);
  const close = () => {
    setFront(null); setBack(null); setUpdateProfile(true); setReason(''); setError(null); setResult(null);
    onClose();
  };
  const send = async () => {
    if (!front || !back) return;
    const form = new FormData();
    form.append('front', front);
    form.append('back', back);
    form.append('updateProfile', String(updateProfile));
    if (reason.trim()) form.append('reason', reason.trim());
    setBusy(true);
    setError(null);
    try {
      const response = await rawFetch('/api/v1/Employee_Change_Request/Identity', { method: 'POST', body: form });
      setResult(await response.json() as IdentityView);
      await Promise.all([queryClient.invalidateQueries({ queryKey: ['myProfile'] }), queryClient.invalidateQueries({ queryKey: ['changeRequest'] })]);
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };
  return (
    <Modal open={open} width={680} title={t.title} onCancel={close} destroyOnHidden
      footer={result
        ? <Button type="primary" onClick={close}>{tx.common.close}</Button>
        : <Space><Button onClick={close}>{tx.shared.cancel}</Button><Button type="primary" loading={busy} disabled={!front || !back} onClick={() => void send()}>{t.send}</Button></Space>}>
      {result ? (
        <Space direction="vertical" style={{ width: '100%' }}>
          <Alert type={result.qrRead ? 'success' : 'warning'} showIcon message={result.qrRead ? t.qrRead : t.qrNotRead} description={t.nextStep} />
          <IdentityDetails view={result} />
        </Space>
      ) : (
        <Space direction="vertical" style={{ width: '100%' }}>
          <Typography.Paragraph type="secondary" style={{ marginBottom: 0 }}>{t.hint}</Typography.Paragraph>
          <Space wrap size="large">
            <PhotoPicker label={t.front} file={front} onChange={setFront} />
            <PhotoPicker label={t.back} file={back} onChange={setBack} />
          </Space>
          <Checkbox checked={updateProfile} onChange={(e) => setUpdateProfile(e.target.checked)}>{t.updateProfile}</Checkbox>
          <Input.TextArea rows={2} placeholder={t.reasonPlaceholder} value={reason} maxLength={1000} onChange={(e) => setReason(e.target.value)} />
          {error ? <Alert type="error" showIcon message={errorMessage(error)} /> : null}
        </Space>
      )}
    </Modal>
  );
}

/** Ảnh thẻ tải qua API có xác thực (không lưu đệm); người không phải chủ thẻ xem → máy chủ ghi nhật ký. */
function AuthPhoto({ path, alt }: { path: string; alt: string }) {
  const [url, setUrl] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  useEffect(() => {
    let cancelled = false;
    let objectUrl: string | null = null;
    rawFetch(path, { cache: 'no-store' })
      .then((r) => r.blob())
      .then((blob) => {
        if (cancelled) return;
        objectUrl = URL.createObjectURL(blob);
        setUrl(objectUrl);
      })
      .catch((e: unknown) => !cancelled && setError(e));
    return () => {
      cancelled = true;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [path]);
  if (error) return <Alert type="error" showIcon message={errorMessage(error)} />;
  return url ? <Image src={url} alt={alt} width={300} style={{ borderRadius: 6 }} /> : <Spin />;
}

function show(field: string, value: string | null | undefined) {
  if (!value) return <i style={{ color: 'var(--ems-text-secondary)' }}>{tx.labels.trong}</i>;
  return field === 'BirthDate' ? formatDate(value) : value;
}

/** Dữ liệu đọc từ QR + chỗ khác với hồ sơ (số CCCD/địa chỉ che theo quyền HR.Employee.Identity). */
function IdentityDetails({ view }: { view: IdentityView }) {
  const t = tx.self.identity;
  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Descriptions size="small" bordered column={2}>
        <Descriptions.Item label={t.source}>{t.sources[view.source] ?? view.source}</Descriptions.Item>
        <Descriptions.Item label={tx.common.status}><StatusTag status={view.status} /></Descriptions.Item>
        {view.qrRead && <>
          <Descriptions.Item label={tx.self.fields.IdentityNumber}>{view.number}</Descriptions.Item>
          <Descriptions.Item label={t.oldNumber}>{view.oldNumber}</Descriptions.Item>
          <Descriptions.Item label={tx.self.fields.Name}>{view.name}</Descriptions.Item>
          <Descriptions.Item label={tx.self.fields.BirthDate}>{formatDate(view.birthDate)}</Descriptions.Item>
          <Descriptions.Item label={t.sex}>{view.sex}</Descriptions.Item>
          <Descriptions.Item label={t.issueDate}>{formatDate(view.issueDate)}</Descriptions.Item>
          <Descriptions.Item label={t.address} span={2}>{view.address}</Descriptions.Item>
        </>}
        {view.verifiedAt && <Descriptions.Item label={t.verifiedAt} span={2}>{formatDateTime(view.verifiedAt)}</Descriptions.Item>}
      </Descriptions>
      {view.qrRead && (view.differences.length === 0
        ? <Tag color="green">{t.matches}</Tag>
        : <Table<Schemas['IdentityDifferenceDto']> size="small" pagination={false} rowKey="field" title={() => <b>{t.differences}</b>}
          dataSource={view.differences} columns={[
            { title: t.field, render: (_, d) => tx.self.fields[d.field] ?? d.field },
            { title: t.profileValue, render: (_, d) => show(d.field, d.profileValue) },
            { title: t.cardValue, render: (_, d) => <Typography.Text type="danger">{show(d.field, d.cardValue)}</Typography.Text> },
          ]} />)}
    </Space>
  );
}

/** Nhân sự/người duyệt và chính nhân viên xem lần xác thực CCCD của một đề nghị (ảnh chỉ khi có quyền). */
export function IdentityCheckViewModal({ requestId, onClose }: { requestId: string | null; onClose: () => void }) {
  const t = tx.self.identity;
  const q = useQuery({
    queryKey: ['changeRequest', requestId, 'identity'], enabled: requestId !== null,
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Change_Request/{id}/Identity', { params: { path: { id: requestId! } } })),
  });
  const view = q.data;
  return (
    <Modal open={requestId !== null} width={720} title={t.viewTitle} footer={null} onCancel={onClose} destroyOnHidden>
      {q.error ? <Alert type="error" showIcon message={errorMessage(q.error)} /> : !view ? <Spin /> : (
        <Space direction="vertical" style={{ width: '100%' }}>
          {!view.qrRead && <Alert type="warning" showIcon message={t.qrNotRead} description={t.checkPhotos} />}
          <IdentityDetails view={view} />
          {view.canViewImages
            ? <>
              <Typography.Text type="secondary">{t.photoAudit}</Typography.Text>
              <Space wrap>
                <AuthPhoto path={`/api/v1/Employee_Change_Request/${view.changeRequestId}/Identity/Front`} alt={t.front} />
                <AuthPhoto path={`/api/v1/Employee_Change_Request/${view.changeRequestId}/Identity/Back`} alt={t.back} />
              </Space>
            </>
            : <Alert type="info" showIcon message={t.noPhotoPermission} />}
        </Space>
      )}
    </Modal>
  );
}

/** Hộp duyệt (bước 4): đề nghị sửa thông tin có kèm xác thực CCCD → nút mở đối chiếu thẻ; đề nghị thường (máy chủ trả 404) → không hiện gì. */
export function IdentityCheckLink({ requestId }: { requestId: string }) {
  const [open, setOpen] = useState(false);
  const q = useQuery({
    queryKey: ['changeRequest', requestId, 'identity'], retry: false,
    queryFn: () => unwrap(api.GET('/api/v1/Employee_Change_Request/{id}/Identity', { params: { path: { id: requestId } } })),
  });
  if (!q.data) return null;
  return (
    <>
      <Alert type={q.data.qrRead && q.data.differences.length === 0 ? 'info' : 'warning'} showIcon style={{ marginBottom: 12 }}
        message={q.data.qrRead ? tx.self.identity.qrRead : tx.self.identity.qrNotRead}
        action={<Button size="small" onClick={() => setOpen(true)}>{tx.self.identity.open}</Button>} />
      <IdentityCheckViewModal requestId={open ? requestId : null} onClose={() => setOpen(false)} />
    </>
  );
}
