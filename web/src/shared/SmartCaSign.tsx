import { CheckCircleTwoTone, DownloadOutlined, MobileOutlined, SafetyCertificateOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, App, Button, Form, Input, Modal, Space, Spin, Tag, Typography } from 'antd';
import { useState } from 'react';
import { api, downloadFile, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { tx } from '@/i18n';

const t = tx.signing;
export type SigningInfo = Schemas['SigningRequestInfo'];

const ACTIVE = ['Pending', 'Waiting_Confirm'];
const COLORS: Record<string, string> = { Pending: 'processing', Waiting_Confirm: 'processing', Signed: 'green', Rejected: 'orange', Expired: 'default', Failed: 'red' };

/** Ký số VNPT SmartCA đã bật chưa (ẩn nút khi chưa cấu hình). */
export function useSigningAvailability() {
  return useQuery({ queryKey: ['signing', 'availability'], queryFn: () => unwrap(api.GET('/api/v1/Signing_Request/Availability')), staleTime: 60_000 });
}

export function SigningStatusTag({ info }: { info?: SigningInfo | null }) {
  if (!info) return <Typography.Text type="secondary">{t.none}</Typography.Text>;
  return <Tag color={COLORS[info.status] ?? 'default'}>{t.statuses[info.status] ?? info.status}</Tag>;
}

/**
 * Hộp thoại ký số (2026-11-28): nhập số định danh SmartCA → máy chủ tạo lượt ký → hiện mã giao dịch để người ký đối chiếu trên app VNPT SmartCA → tự cập nhật
 * tới khi ký xong / từ chối / hết hạn. <paramref name="downloadable"/>: báo cáo PDF – có nút tải bản đã ký.
 */
export function SmartCaSignModal({
  open,
  subject,
  onClose,
  start,
  downloadable,
  onFinished,
}: {
  open: boolean;
  /** Tên văn bản / báo cáo đang ký. */
  subject: string;
  onClose: () => void;
  start: (signerIdNumber: string) => Promise<SigningInfo>;
  downloadable?: boolean;
  onFinished?: (info: SigningInfo) => void;
}) {
  const { message } = App.useApp();
  const [form] = Form.useForm<{ signerIdNumber: string }>();
  const [requestId, setRequestId] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const availability = useSigningAvailability();
  const status = useQuery({
    queryKey: ['signing', 'request', requestId],
    queryFn: () => unwrap(api.GET('/api/v1/Signing_Request/{id}', { params: { path: { id: requestId! } } })),
    enabled: !!requestId,
    refetchInterval: (q) => (q.state.data && !ACTIVE.includes(q.state.data.status) ? false : 3000),
  });
  const info = status.data;
  const finished = !!info && !ACTIVE.includes(info.status);
  // Chốt bảo mật 2026-12-06: chỉ ký bằng số định danh của chính mình – máy chủ trả số CCCD trên hồ sơ của người dùng, ô nhập điền sẵn và khóa.
  const ownId = availability.data?.signerIdNumber ?? null;
  const cannotSign = !!availability.data && !ownId;

  const [notified, setNotified] = useState<string | null>(null);
  if (info && finished && notified !== info.id) {
    setNotified(info.id);
    onFinished?.(info);
  }

  const close = () => {
    setRequestId(null);
    setError(null);
    form.resetFields();
    onClose();
  };

  const submit = async ({ signerIdNumber }: { signerIdNumber: string }) => {
    setBusy(true);
    setError(null);
    try {
      const created = await start(signerIdNumber.trim());
      setRequestId(created.id);
    } catch (e) {
      setError(errorMessage(e));
    } finally {
      setBusy(false);
    }
  };

  const download = async () => {
    try {
      await downloadFile(`/api/v1/Signing_Request/${requestId}/File`, 'da-ky.pdf');
    } catch (e) {
      message.error(errorMessage(e), 6);
    }
  };

  return (
    <Modal
      open={open}
      title={<Space><SafetyCertificateOutlined />{t.title}</Space>}
      onCancel={close}
      destroyOnHidden
      footer={
        requestId
          ? [
              downloadable && info?.status === 'Signed' && (
                <Button key="dl" type="primary" icon={<DownloadOutlined />} onClick={() => void download()}>{t.download}</Button>
              ),
              <Button key="close" onClick={close}>{tx.common.close}</Button>,
            ]
          : [
              <Button key="cancel" onClick={close}>{tx.common.cancel}</Button>,
              <Button key="ok" type="primary" loading={busy} disabled={cannotSign} onClick={() => form.submit()}>{t.start}</Button>,
            ]
      }
    >
      <Typography.Paragraph strong>{subject}</Typography.Paragraph>
      {availability.data?.simulated && <Alert type="warning" showIcon message={t.simulated} style={{ marginBottom: 12 }} />}
      {error && <Alert type="error" showIcon message={error} style={{ marginBottom: 12 }} />}
      {!requestId && cannotSign && <Alert type="warning" showIcon message={t.noOwnId} style={{ marginBottom: 12 }} />}
      {!requestId && !cannotSign && (
        <Form form={form} layout="vertical" onFinish={() => void submit({ signerIdNumber: ownId ?? '' })} key={ownId ?? 'none'}
          initialValues={{ signerIdNumber: ownId ?? '' }}>
          <Form.Item name="signerIdNumber" label={t.idNumber} extra={t.ownIdHint}>
            <Input autoComplete="off" maxLength={20} readOnly disabled />
          </Form.Item>
        </Form>
      )}
      {requestId && !finished && (
        <Space direction="vertical" align="center" style={{ width: '100%', padding: '12px 0' }}>
          <Spin />
          {info?.status === 'Waiting_Confirm' ? (
            <>
              <Typography.Text><MobileOutlined /> {t.waiting}</Typography.Text>
              <Typography.Title level={3} style={{ margin: 0, letterSpacing: 2 }} copyable>{info.displayCode}</Typography.Title>
              <Typography.Text type="secondary">{t.waitingHint}</Typography.Text>
            </>
          ) : (
            <Typography.Text type="secondary">{t.preparing}</Typography.Text>
          )}
        </Space>
      )}
      {info && finished && (
        info.status === 'Signed' ? (
          <Alert type="success" showIcon icon={<CheckCircleTwoTone twoToneColor="#52c41a" />}
            message={`${t.signed} – ${t.signedBy}: ${info.signerName ?? ''}`}
            description={info.error ?? (downloadable ? undefined : t.documentSigned)} />
        ) : (
          <Alert type="error" showIcon message={t.statuses[info.status] ?? info.status} description={info.error} />
        )
      )}
    </Modal>
  );
}
