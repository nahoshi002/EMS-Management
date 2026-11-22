import { CameraOutlined, DeleteOutlined, UserOutlined } from '@ant-design/icons';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { App, Avatar, Button, Input, Modal, Space, Typography, Upload } from 'antd';
import { useState } from 'react';
import { rawFetch } from '@/api/client';
import { ApiError, errorMessage } from '@/api/problem';
import { vi } from '@/i18n/vi';

const t = vi.photo;
/** Ảnh gửi lên máy chủ đã được cắt vuông và thu nhỏ ở trình duyệt (máy chủ nhận tối đa 2 MB). */
const OUTPUT_SIZE = 512;
const ACCEPT = 'image/jpeg,image/png,image/webp';

/** Đọc ảnh thành data URL (ảnh đã thu về ≤ 512×512 nên nhỏ). */
function toDataUrl(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(reader.result as string);
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(blob);
  });
}

/**
 * Ảnh cần đăng nhập nên không dùng <img src> trực tiếp: tải bằng token, null nếu chưa có ảnh (204/404).
 * Lưu data URL trong cache dùng chung: trước đây mỗi nơi tạo URL blob rồi thu hồi khi gỡ component – ảnh đã có trong cache (avatar ở thanh trên) làm
 * khung ảnh ở trang Hồ sơ nhận URL đã bị thu hồi (StrictMode gỡ/gắn lại) → ảnh không hiện.
 */
export function usePhoto(path: string | null) {
  const q = useQuery({
    queryKey: ['photo', path],
    queryFn: async () => {
      try {
        const response = await rawFetch(path!);
        return response.status === 204 ? null : await toDataUrl(await response.blob()); // 204 = chưa có ảnh
      } catch (e) {
        if (e instanceof ApiError && (e.status === 404 || e.status === 403)) return null;
        throw e;
      }
    },
    enabled: path !== null,
    staleTime: 5 * 60_000,
    retry: false,
  });
  return { url: q.data ?? null, loading: q.isLoading };
}

export function EmployeeAvatar({ path, size = 'default', alt }: { path: string | null; size?: number | 'small' | 'default' | 'large'; alt?: string }) {
  const { url } = usePhoto(path);
  return <Avatar size={size} src={url ?? undefined} icon={!url ? <UserOutlined /> : undefined} alt={alt} />;
}

/** Cắt giữa thành hình vuông, thu về tối đa 512×512, xuất JPEG (giảm dung lượng, bỏ thông tin EXIF/vị trí trong ảnh gốc). */
async function squareJpeg(file: File): Promise<Blob> {
  const bitmap = await createImageBitmap(file);
  const side = Math.min(bitmap.width, bitmap.height);
  const out = Math.min(OUTPUT_SIZE, side);
  const canvas = document.createElement('canvas');
  canvas.width = out;
  canvas.height = out;
  const ctx = canvas.getContext('2d');
  if (!ctx) throw new Error(t.unsupported);
  ctx.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, out, out);
  bitmap.close();
  return new Promise((resolve, reject) => canvas.toBlob((b) => (b ? resolve(b) : reject(new Error(t.unsupported))), 'image/jpeg', 0.9));
}

/**
 * Ảnh đại diện có nút đổi/gỡ (chốt 2026-11-14): áp dụng ngay, ảnh cũ máy chủ giữ làm lịch sử. <paramref name="removeNeedsReason"/>: Nhân sự gỡ ảnh của
 * người khác phải ghi lý do.
 */
export function PhotoEditor({ photoPath, uploadPath, removePath, removeNeedsReason = false, canEdit = true }: {
  photoPath: string;
  uploadPath: string;
  removePath: string;
  removeNeedsReason?: boolean;
  canEdit?: boolean;
}) {
  const { message } = App.useApp();
  const queryClient = useQueryClient();
  const { url } = usePhoto(photoPath);
  const [busy, setBusy] = useState(false);
  const [removing, setRemoving] = useState(false);
  const [reason, setReason] = useState('');

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['photo'] });

  const upload = async (file: File) => {
    if (!ACCEPT.split(',').includes(file.type)) {
      message.error(t.badType);
      return;
    }
    setBusy(true);
    try {
      const body = new FormData();
      body.append('file', await squareJpeg(file), 'avatar.jpg');
      await rawFetch(uploadPath, { method: 'POST', body });
      await refresh();
      message.success(t.uploaded);
    } catch (e) {
      message.error(errorMessage(e), 6);
    } finally {
      setBusy(false);
    }
  };

  const remove = async () => {
    setBusy(true);
    try {
      await rawFetch(removePath, removeNeedsReason
        ? { method: 'POST', body: JSON.stringify({ reason }), headers: { 'Content-Type': 'application/json' } }
        : { method: 'POST' });
      await refresh();
      setRemoving(false);
      setReason('');
      message.success(t.removed);
    } catch (e) {
      message.error(errorMessage(e), 6);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Space align="center" size="middle">
      <Avatar size={96} src={url ?? undefined} icon={!url ? <UserOutlined /> : undefined} alt={t.alt} />
      {canEdit && (
        <Space direction="vertical" size={4}>
          <Upload accept={ACCEPT} showUploadList={false} beforeUpload={(file) => { void upload(file); return false; }}>
            <Button icon={<CameraOutlined />} loading={busy}>{url ? t.change : t.upload}</Button>
          </Upload>
          {url && <Button icon={<DeleteOutlined />} danger size="small" disabled={busy} onClick={() => setRemoving(true)}>{t.remove}</Button>}
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>{t.hint}</Typography.Text>
        </Space>
      )}
      <Modal open={removing} title={t.removeTitle} okText={t.remove} okButtonProps={{ danger: true, disabled: removeNeedsReason && !reason.trim(), loading: busy }}
        onOk={() => void remove()} onCancel={() => setRemoving(false)}>
        {removeNeedsReason
          ? <Input.TextArea rows={3} maxLength={500} placeholder={t.reason} aria-label={t.reason} value={reason} onChange={(e) => setReason(e.target.value)} />
          : <Typography.Text>{t.removeConfirm}</Typography.Text>}
      </Modal>
    </Space>
  );
}
