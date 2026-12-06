import { useSyncExternalStore } from 'react';
import { api, unwrap } from '@/api/client';

/**
 * Tên nhân viên ngoài danh mục tải sẵn: gom mọi mã cần tra trong cùng một nhịp vẽ thành MỘT lần gọi danh sách nhân viên (lọc id=a|b…, theo phạm vi
 * quyền) – tối ưu 2026-11-29: trước đây mỗi ô bảng gọi riêng GET /Employee/{id}. Giữ trong bộ nhớ suốt phiên.
 * Tách khỏi EmployeeName.tsx 2026-12-06 để `useEmployeeOptions().name` (hộp so sánh khi xung đột, chuỗi mô tả) cũng tra được người ngoài 200 người đầu.
 */
const BATCH = 100;
const labels = new Map<string, string | null>(); // null = đã tra, không thấy (ngoài phạm vi / không tồn tại)
const queued = new Set<string>();
const listeners = new Set<() => void>();
let version = 0;
let timer: ReturnType<typeof setTimeout> | undefined;

async function flush() {
  timer = undefined;
  const ids = [...queued];
  queued.clear();
  for (let i = 0; i < ids.length; i += BATCH) {
    const batch = ids.slice(i, i + BATCH);
    try {
      const page = await unwrap(api.GET('/api/v1/Employee', { params: { query: { Filter: [`id=${batch.join('|')}`], Page_Size: BATCH } } }));
      const found = new Map(page.items.map((e) => [e.id, `${e.code} · ${e.name}`]));
      batch.forEach((id) => labels.set(id, found.get(id) ?? null));
    } catch {
      batch.forEach((id) => labels.set(id, null)); // lỗi mạng/phiên: không gọi lại liên tục, hiện mã ngắn
    }
  }
  version++;
  listeners.forEach((l) => l());
}

/** Nhãn đã tra (chuỗi), null = không thấy, undefined = chưa tra (đã xếp hàng tra theo lô). */
export function employeeLabel(id: string): string | null | undefined {
  const label = labels.get(id);
  if (label !== undefined || queued.has(id)) return label;
  queued.add(id);
  timer ??= setTimeout(() => void flush(), 0);
  return undefined;
}

const subscribe = (l: () => void) => {
  listeners.add(l);
  return () => listeners.delete(l);
};

/** Component dùng nhãn tra theo lô gọi hook này để vẽ lại khi có kết quả. */
export function useEmployeeLabelsVersion(): number {
  return useSyncExternalStore(subscribe, () => version);
}
