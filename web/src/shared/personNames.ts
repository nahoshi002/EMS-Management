import { useSyncExternalStore } from 'react';
import { api, unwrap } from '@/api/client';

/**
 * Tên hiển thị của tài khoản ("Mã NV – Họ tên") qua GET /Person_Name (chỉ cần đăng nhập) – lỗi UI 2026-11-22: người dùng nghiệp vụ không có
 * IAM.User.Read chỉ thấy mã người phụ trách. Gom các mã cần tra trong cùng một nhịp render thành một lần gọi (tối đa 100 mã mỗi lần), giữ trong
 * bộ nhớ suốt phiên (mã tài khoản không đổi chủ).
 */
const BATCH = 100; // = ListPersonNamesQuery.MaxIds (giới hạn độ dài URL)
const names = new Map<string, string | null>(); // null = đã tra, không có (khác công ty/không tồn tại)
const queued = new Set<string>();
const listeners = new Set<() => void>();
let version = 0;
let timer: ReturnType<typeof setTimeout> | undefined;

function notify() {
  version++;
  listeners.forEach((l) => l());
}

async function flush() {
  timer = undefined;
  const ids = [...queued];
  queued.clear();
  for (let i = 0; i < ids.length; i += BATCH) {
    const batch = ids.slice(i, i + BATCH);
    try {
      const rows = await unwrap(api.GET('/api/v1/Person_Name', { params: { query: { Ids: batch } } }));
      const found = new Map(rows.map((r) => [r.userId, r.name]));
      batch.forEach((id) => names.set(id, found.get(id) ?? null));
    } catch {
      batch.forEach((id) => names.set(id, null)); // lỗi mạng/phiên: không gọi lại liên tục, hiện mã ngắn
    }
  }
  notify();
}

function request(id: string) {
  if (names.has(id) || queued.has(id)) return;
  queued.add(id);
  timer ??= setTimeout(() => void flush(), 0);
}

const subscribe = (l: () => void) => {
  listeners.add(l);
  return () => listeners.delete(l);
};

/** Trả hàm tra tên: undefined khi chưa có (đang tra hoặc không tìm thấy). Component tự vẽ lại khi tên về. */
export function usePersonNames(): (id: string | null | undefined) => string | undefined {
  useSyncExternalStore(subscribe, () => version);
  return (id) => {
    if (!id) return undefined;
    const n = names.get(id);
    if (n === undefined) request(id);
    return n ?? undefined;
  };
}

/** Ghi nhớ tên vừa có (vd từ kết quả tìm người) để nhãn ô chọn không phải tra lại. */
export function rememberPersonNames(rows: { userId: string; name: string }[]) {
  let changed = false;
  rows.forEach((r) => {
    if (names.get(r.userId) !== r.name) {
      names.set(r.userId, r.name);
      changed = true;
    }
  });
  if (changed) notify();
}

/** Chỉ dùng trong test. */
export function resetPersonNames() {
  names.clear();
  queued.clear();
  if (timer) clearTimeout(timer);
  timer = undefined;
  notify();
}
