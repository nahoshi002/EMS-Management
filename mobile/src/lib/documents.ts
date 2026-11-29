import { Directory, File, Paths } from 'expo-file-system';
import * as Sharing from 'expo-sharing';
import { authHeader, currentServer } from '@/api/client';
import { vi } from '@/i18n/vi';

// Mở tệp văn bản trên app (bổ sung GĐ 7, 2026-11-15): tải phiên bản qua API-DOC-07 (máy chủ kiểm quyền và ghi nhật ký tải như web – FR-DOC-006, SQ11)
// vào thư mục tạm của app, rồi mở bằng trình xem của hệ điều hành (Quick Look trên iOS, ứng dụng xem tệp trên Android). Máy không xem được loại tệp
// → bảng chọn ứng dụng. Mỗi lần mở đều tải lại (quyền có thể đã bị thu hồi); tệp tạm bị xóa khi đăng xuất.

const FOLDER = 'ems-documents';

export class DocumentOpenError extends Error {}

/** Tên tệp an toàn cho hệ thống tệp, giữ phần mở rộng (iOS cần đuôi tệp để nhận dạng loại). */
export function safeFileName(name: string): string {
  const cleaned = name.replace(/[\\/:*?"<>|\u0000-\u001f]/g, '_').trim();
  return (cleaned || 'tep').slice(-120);
}

/** Lỗi tải ("UnableToDownload … 403") → câu cho người dùng. */
export function downloadErrorMessage(error: unknown): string {
  const text = error instanceof Error ? error.message : String(error);
  if (/\b(401|403)\b/.test(text)) return vi.errors.forbidden;
  if (/\b404\b/.test(text)) return vi.work.fileMissing;
  return vi.errors.network;
}

function folder(): Directory {
  const dir = new Directory(Paths.cache, FOLDER);
  dir.create({ intermediates: true, idempotent: true });
  return dir;
}

export async function openDocumentVersion(versionId: string, fileName: string, mimeType: string): Promise<void> {
  const target = new File(folder(), `${versionId.slice(0, 8)}-${safeFileName(fileName)}`);
  let file: File;
  try {
    file = await File.downloadFileAsync(`${currentServer()}/api/v1/Document_Version/${versionId}/Download`, target, {
      headers: await authHeader(),
      idempotent: true,
    });
  } catch (error) {
    throw new DocumentOpenError(downloadErrorMessage(error));
  }
  if (await File.canPreview(file, { mimeType })) {
    await File.preview(file, { title: fileName, mimeType });
    return;
  }
  if (await Sharing.isAvailableAsync()) {
    await Sharing.shareAsync(file.uri, { mimeType, dialogTitle: fileName });
    return;
  }
  throw new DocumentOpenError(vi.work.cannotOpen);
}

/** Đăng xuất: xóa mọi tệp văn bản đã tải về máy. */
export function clearDownloadedDocuments(): void {
  try {
    const dir = new Directory(Paths.cache, FOLDER);
    if (dir.exists) dir.delete();
  } catch {
    /* thư mục tạm – hệ điều hành cũng tự dọn */
  }
}

/** Dung lượng dễ đọc: 512 B, 12 KB, 3,4 MB. */
export function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${Math.round(bytes / 1024)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1).replace('.', ',')} MB`;
}
