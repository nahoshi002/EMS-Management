// NFR-TIME-001: máy chủ lưu UTC, giao diện hiển thị theo Asia/Ho_Chi_Minh. Việt Nam không có giờ mùa hè (luôn UTC+7) nên tính trực tiếp, không phụ thuộc
// dữ liệu múi giờ của Intl trên từng máy Android.

import { vi } from '@/i18n/vi';

const OFFSET_MS = 7 * 60 * 60 * 1000;
const pad = (n: number) => String(n).padStart(2, '0');

function vnParts(value: string | Date) {
  const d = new Date(new Date(value).getTime() + OFFSET_MS);
  return { y: d.getUTCFullYear(), m: d.getUTCMonth() + 1, day: d.getUTCDate(), h: d.getUTCHours(), min: d.getUTCMinutes(), dow: d.getUTCDay() };
}

/** "14/11/2026 08:05" */
export function formatDateTime(value: string | null | undefined): string {
  if (!value) return '';
  const p = vnParts(value);
  return `${pad(p.day)}/${pad(p.m)}/${p.y} ${pad(p.h)}:${pad(p.min)}`;
}

/** "08:05" */
export function formatTime(value: string | null | undefined): string {
  if (!value) return '';
  const p = vnParts(value);
  return `${pad(p.h)}:${pad(p.min)}`;
}

/** Ngày thuần (yyyy-MM-dd) → "14/11/2026" – không dịch múi giờ. */
export function formatDate(value: string | null | undefined): string {
  if (!value) return '';
  const [y, m, d] = value.slice(0, 10).split('-');
  return `${d}/${m}/${y}`;
}

/** Hôm nay theo giờ Việt Nam, dạng yyyy-MM-dd. */
export function todayVn(now: Date = new Date()): string {
  const p = vnParts(now);
  return `${p.y}-${pad(p.m)}-${pad(p.day)}`;
}

/** Cộng ngày cho chuỗi yyyy-MM-dd. */
export function addDays(date: string, days: number): string {
  const d = new Date(`${date}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

/** Đầu ngày yyyy-MM-dd theo giờ Việt Nam → ISO có múi giờ +07:00 (dùng cho đơn nghỉ, đặt lịch). */
export function vnDateTime(date: string, time: string): string {
  return `${date}T${time.length === 5 ? `${time}:00` : time}+07:00`;
}

const WEEKDAYS = ['CN', 'T2', 'T3', 'T4', 'T5', 'T6', 'T7'];

export function weekday(date: string): string {
  return WEEKDAYS[new Date(`${date.slice(0, 10)}T00:00:00Z`).getUTCDay()];
}

/** "dd/mm/yyyy" → "yyyy-MM-dd" (null nếu sai hoặc ngày không tồn tại). */
export function parseVnDate(text: string): string | null {
  const m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})$/.exec(text.trim());
  if (!m) return null;
  const [d, mo, y] = [Number(m[1]), Number(m[2]), Number(m[3])];
  const date = new Date(Date.UTC(y, mo - 1, d));
  if (date.getUTCFullYear() !== y || date.getUTCMonth() !== mo - 1 || date.getUTCDate() !== d) return null;
  return date.toISOString().slice(0, 10);
}

/** "HH:mm" hợp lệ (00:00–23:59). */
export function isTime(text: string): boolean {
  return /^([01]\d|2[0-3]):[0-5]\d$/.test(text.trim());
}

/** Thời gian tương đối cho danh sách thông báo: Vừa xong / N phút / N giờ / N ngày trước (dưới 7 ngày), xa hơn thì ngày giờ đầy đủ. */
export function formatRelative(value: string | null | undefined, now: Date = new Date()): string {
  if (!value) return '';
  const minutes = Math.floor((now.getTime() - new Date(value).getTime()) / 60_000);
  if (minutes < 1) return vi.notifications.justNow;
  if (minutes < 60) return vi.notifications.minutesAgo(minutes);
  if (minutes < 24 * 60) return vi.notifications.hoursAgo(Math.floor(minutes / 60));
  if (minutes < 7 * 24 * 60) return vi.notifications.daysAgo(Math.floor(minutes / (24 * 60)));
  return formatDateTime(value);
}
