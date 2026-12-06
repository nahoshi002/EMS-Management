import { tx } from '@/i18n';

/**
 * Giá trị hiển thị cho người đọc trên app (rà soát 2026-12-06, cùng quy tắc bản web shared/readable.tsx): không lộ JSON thô, thẻ HTML dạng chữ,
 * dấu mã đa ngôn ngữ hay mã trạng thái kỹ thuật. Chỉ trả chữ (React Native không hiển thị HTML).
 */
const HTML_RE = /<\/?[a-z][a-z0-9]*(\s[^>]*)?\/?>/i;
const LOCALIZED_PREFIX = '⁣i18n:';
const ENTITIES: Record<string, string> = { nbsp: ' ', amp: '&', lt: '<', gt: '>', quot: '"', apos: "'" };

export function stripHtml(html: string): string {
  return html
    .replace(/<\s*br\s*\/?>/gi, '\n')
    .replace(/<\/\s*(p|div|li|h[1-6]|tr)\s*>/gi, '\n')
    .replace(/<\s*li[^>]*>/gi, '• ')
    .replace(/<[^>]+>/g, '')
    .replace(/&(#\d+|[a-z]+);/gi, (m, e: string) => (e.startsWith('#') ? String.fromCharCode(Number(e.slice(1))) : ENTITIES[e.toLowerCase()] ?? m))
    .replace(/\n{3,}/g, '\n\n')
    .trim();
}

function decodeLocalized(s: string): string {
  if (!s.startsWith(LOCALIZED_PREFIX)) return s;
  try {
    const { T, A } = JSON.parse(s.slice(LOCALIZED_PREFIX.length)) as { T: string; A?: unknown[] };
    return T.replace(/\{(\d+)\}/g, (_, i: string) => String(A?.[Number(i)] ?? ''));
  } catch {
    return s;
  }
}

const humanizeKey = (key: string) => {
  const w = key.replace(/_/g, ' ').replace(/([a-z0-9])([A-Z])/g, '$1 $2').trim();
  return w.charAt(0).toUpperCase() + w.slice(1);
};

function lines(v: unknown): string[] {
  if (Array.isArray(v)) return v.every((x) => typeof x !== 'object' || x === null) ? [v.map(scalar).join(', ')] : v.flatMap((x, i) => lines(x).map((l) => `${i + 1}. ${l}`));
  if (v && typeof v === 'object') {
    return Object.entries(v as Record<string, unknown>).map(([k, x]) => `${humanizeKey(k)}: ${typeof x === 'object' && x !== null ? lines(x).join(', ') : scalar(x)}`);
  }
  return [scalar(v)];
}

function scalar(v: unknown): string {
  if (v === null || v === undefined || v === '') return '—';
  if (typeof v === 'boolean') return v ? tx.approval.yes : tx.approval.no;
  return typeof v === 'string' ? toReadableText(v) : String(v);
}

/** Chuỗi bất kỳ → chữ đọc được: JSON → các dòng "Tên: giá trị"; HTML → chữ giữ xuống dòng; LocalizedText → câu đã điền tham số. */
export function toReadableText(value: string): string {
  const s = decodeLocalized(value);
  const t = s.trim();
  if ((t.startsWith('{') && t.endsWith('}')) || (t.startsWith('[') && t.endsWith(']'))) {
    try {
      return lines(JSON.parse(t)).join('\n');
    } catch {
      /* không phải JSON */
    }
  }
  return HTML_RE.test(s) ? stripHtml(s) : s;
}

/** Mã trạng thái → nhãn: gộp các bảng trạng thái sẵn có của app; không có thì tách từ (Pending_Approval → "Pending approval"). */
export function enumLabel(code: string): string {
  const all: Record<string, string> = {
    ...tx.roster.statuses, ...tx.maintenance.statuses, ...tx.requests.statuses, ...tx.swaps.statuses, ...tx.leave.statuses,
  };
  return all[code] ?? humanizeKey(code);
}
