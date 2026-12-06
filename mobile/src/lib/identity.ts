import { api, unwrap, type Schemas } from '@/api/client';
import { appendPhoto, postForm, type Photo } from './face';

/**
 * Xác thực CCCD trên app (bước 6 – chủ dự án chốt 2026-12-06; Android và iOS dùng chung): quét QR trên thẻ bằng camera sau, chụp hai mặt, gửi lên máy chủ;
 * máy chủ lập đề nghị sửa thông tin (FR-HR-008) kèm ảnh thẻ làm chứng từ, app trình duyệt ngay. Không quét được QR thì máy chủ tự đọc QR từ ảnh.
 */
export type IdentityCheck = Schemas['IdentityCheckViewDto'];

/**
 * Chuỗi QR trông như CCCD (số 12 chữ số | … ≥ 7 trường) – để bỏ qua mã QR khác lọt vào khung (mã sản phẩm, website…).
 * Máy chủ vẫn kiểm đầy đủ (CccdQrParser) – đây chỉ là lọc nhanh trên máy.
 */
export function looksLikeCccd(data: string | null | undefined): boolean {
  const parts = (data ?? '').trim().split('|');
  return parts.length >= 7 && /^\d{12}$/.test(parts[0]!.trim()) && parts[2]!.trim() !== '';
}

/** Họ tên trong chuỗi QR (hiện cho người dùng thấy app đã đọc đúng thẻ). */
export const qrName = (data: string) => data.split('|')[2]?.trim() ?? '';

export async function submitIdentity(input: { qr: string | null; front: Photo; back: Photo; updateProfile: boolean }): Promise<IdentityCheck> {
  const form = new FormData();
  await appendPhoto(form, 'front', input.front);
  await appendPhoto(form, 'back', input.back);
  if (input.qr) form.append('qr', input.qr);
  form.append('updateProfile', String(input.updateProfile));
  return postForm<IdentityCheck>('/api/v1/Employee_Change_Request/Identity', form);
}

/** Gửi ảnh rồi trình duyệt luôn (ảnh thẻ đã là chứng từ) – lỗi trình duyệt thì đề nghị còn ở nháp, người dùng bấm "Trình duyệt" lại. */
export async function submitIdentityAndSend(input: Parameters<typeof submitIdentity>[0]): Promise<IdentityCheck> {
  const check = await submitIdentity(input);
  await unwrap(api.POST('/api/v1/Employee_Change_Request/{id}/Submit', { params: { path: { id: check.changeRequestId } } }));
  return check;
}
