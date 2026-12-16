import { api, authHeader, currentServer, unwrap, type Schemas } from '@/api/client';
import { toApiError } from '@/api/problem';
import { language } from '@/i18n';
import { appendPhoto, postForm, type Photo } from './face';

/**
 * Tải tệp đính kèm trên app (TN-12, đề xuất sau 2026-12-10): chọn nơi đính kèm → (nhân viên của hồ sơ) → chụp ảnh giấy tờ bằng camera sau → lưu thẳng vào sổ
 * văn bản theo cấu hình của nơi đính kèm (loại, hướng, mẫu tên). Máy chủ tự trình duyệt theo chế độ duyệt của loại và cấp số tự động khi phát hành – như web.
 * Gắn văn bản vào hồ sơ nghiệp vụ (hợp đồng, chứng chỉ…) vẫn làm trên web bằng ô "Chọn văn bản có sẵn".
 */
export type AttachmentProfile = Schemas['AttachmentProfileViewDto'];
export type AttachmentUploadResult = Schemas['AttachmentUploadResultDto'];
export type EmployeeOption = { id: string; code: string; name: string };

/** Nơi đính kèm giống web (web/src/i18n/vi.ts → document.attachmentContexts); thứ tự = thứ tự hiện trên app. */
export const ATTACHMENT_CONTEXTS = [
  'CER.Credential', 'HR.Contract', 'HR.Decision', 'HR.OnboardingTask', 'HR.OffboardingTask', 'TRN.CourseResult', 'TRN.CommitmentSigned',
  'TRN.CommitmentCollection', 'PUR.Quotation', 'PUR.OrderContract', 'PUR.OrderAcceptance', 'PUR.SupplierRating', 'INV.StockCount', 'PRJ.MilestoneAcceptance',
] as const;

/** Nơi đính kèm gắn với một nhân viên: hỏi nhân viên để điền mẫu tên và lấy đơn vị quản lý theo đơn vị chính của người đó. */
export const needsEmployee = (context: string) => /^(HR|CER|TRN)\./.test(context);

/** Điền mẫu tên văn bản như web (renderNameTemplate): token thiếu dữ liệu bị bỏ, khoảng trắng/gạch thừa được gọn lại. */
export function renderNameTemplate(template: string | null | undefined, employee: EmployeeOption | null, today: Date = new Date()): string {
  if (!template?.trim()) return '';
  const day = new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Ho_Chi_Minh', day: '2-digit', month: '2-digit', year: 'numeric' }).format(today);
  const values: Record<string, string> = { ma_nv: employee?.code ?? '', ten_nv: employee?.name ?? '', ma_ho_so: '', ngay: day };
  return template
    .replace(/\{(\w+)\}/g, (_, k: string) => values[k] ?? '')
    .replace(/\s+/g, ' ')
    .replace(/\s*[–-]\s*$/u, '')
    .trim()
    .slice(0, 255);
}

/** Cấu hình của nơi đính kèm; null = chưa cấu hình (máy chủ trả 204) → app không tải được, dùng hộp thêm văn bản đầy đủ trên web. */
export async function getAttachmentProfile(context: string): Promise<AttachmentProfile | null> {
  const response = await globalThis.fetch(`${currentServer()}/api/v1/Document_Attachment_Profile/By_Context/${encodeURIComponent(context)}`, {
    headers: { ...(await authHeader()), Accept: 'application/json', 'Accept-Language': language },
  });
  if (response.status === 204) return null;
  if (!response.ok) throw await toApiError(response);
  return (await response.json()) as AttachmentProfile;
}

/** Tìm nhân viên theo mã/tên (cần quyền xem nhân sự – máy chủ lọc theo phạm vi). */
export async function searchEmployees(text: string): Promise<EmployeeOption[]> {
  const page = await unwrap(api.GET('/api/v1/Employee', { params: { query: { Search: text.trim(), Page_Size: 20, Sort_By: 'code' } } }));
  return page.items.map((e) => ({ id: e.id, code: e.code, name: e.name }));
}

/** Gửi ảnh giấy tờ: máy chủ tạo văn bản theo nơi đính kèm, tự trình duyệt / phát hành và trả số đã cấp (nếu có). */
export async function uploadAttachment(context: string, name: string, employeeId: string | null, photo: Photo): Promise<AttachmentUploadResult> {
  const form = new FormData();
  await appendPhoto(form, 'file', photo, `${fileStem(name)}.jpg`);
  form.append('context', context);
  form.append('name', name);
  if (employeeId) form.append('subjectEmployeeId', employeeId);
  return postForm<AttachmentUploadResult>('/api/v1/Document_Registry/Attachment', form);
}

/** Tên tệp ảnh theo tên văn bản (bỏ ký tự hệ thống tệp không nhận). */
export function fileStem(name: string): string {
  return (name.replace(/[\\/:*?"<>|\u0000-\u001f]/g, '_').trim() || 'tai-lieu').slice(0, 120);
}
