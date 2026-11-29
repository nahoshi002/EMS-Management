/** Tiện ích chữ dùng chung (gộp 2026-11-29). */

/** Bỏ dấu tiếng Việt + chữ thường – gồm cả "đ/Đ" (NFD không tách được): "dong" khớp "Đông". */
export function fold(s: string): string {
  return s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase();
}

/** Mã định danh (GUID). */
export const UUID_RE = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
