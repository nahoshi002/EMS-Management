import { useSyncExternalStore } from 'react';
import { api, unwrap } from '@/api/client';
import { useAuth } from '@/auth/AuthContext';
import { P } from '@/auth/permissions';
import { useEmployeeOptions } from './lookups';
import { UUID_RE } from './text';

/**
 * Tên nhân viên ngoài danh mục tải sẵn: gom mọi mã cần tra trong cùng một nhịp vẽ thành MỘT lần gọi danh sách nhân viên (lọc id=a|b…, theo phạm vi
 * quyền) – tối ưu 2026-11-29: trước đây mỗi ô bảng gọi riêng GET /Employee/{id}. Giữ trong bộ nhớ suốt phiên.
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

function request(id: string) {
  if (labels.has(id) || queued.has(id)) return;
  queued.add(id);
  timer ??= setTimeout(() => void flush(), 0);
}

const subscribe = (l: () => void) => {
  listeners.add(l);
  return () => listeners.delete(l);
};

/**
 * Tên nhân viên trong bảng/chi tiết: lấy từ danh mục tải sẵn (200 người đầu theo mã); người ngoài danh mục thì tra theo lô (ui-gaps #7).
 * Thiếu quyền HR.Employee.Read → hiện ID rút gọn như cũ.
 */
export function EmployeeName({ id, fallback = '' }: { id: string | null | undefined; fallback?: string }) {
  const { can } = useAuth();
  const list = useEmployeeOptions();
  useSyncExternalStore(subscribe, () => version);
  if (!id) return <>{fallback}</>;
  const listed = list.byId(id);
  if (listed) return <>{listed}</>;
  if (list.loaded && UUID_RE.test(id) && can(P.employee.read)) {
    const label = labels.get(id);
    if (label) return <>{label}</>;
    if (label === undefined) request(id);
  }
  return <>{id.slice(0, 8)}</>;
}
