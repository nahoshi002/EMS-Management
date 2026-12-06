import { Typography } from 'antd';
import type { ReactNode } from 'react';
import { tx } from '@/i18n';

/**
 * Hiển thị giá trị cho người đọc (rà soát 2026-12-06): không để lộ JSON thô, thẻ HTML dạng chữ hay dấu mã đa ngôn ngữ.
 * - HTML (nội dung email…) → chữ thường giữ xuống dòng (stripHtml) hoặc khung xem trước cách ly (HtmlPreview);
 * - JSON → danh sách "tên: giá trị" (ReadableValue);
 * - chuỗi LocalizedText (⁣i18n:{"T":…,"A":[…]}) → câu đã điền tham số.
 * Không dùng dangerouslySetInnerHTML: HTML do người dùng soạn chỉ hiện trong iframe sandbox (không chạy script, CSP chặn tải ngoài trừ ảnh).
 */

const HTML_RE = /<\/?[a-z][a-z0-9]*(\s[^>]*)?\/?>/i;
const LOCALIZED_PREFIX = '⁣i18n:';

export const looksLikeHtml = (s: string) => HTML_RE.test(s) || /&(nbsp|amp|lt|gt|quot|#\d+);/i.test(s);

/** HTML → chữ: <br>, </p>, </div>, </li> thành xuống dòng; giải mã &amp;… bằng DOMParser (không thực thi gì). */
export function stripHtml(html: string): string {
  const marked = html
    .replace(/<\s*br\s*\/?>/gi, '\n')
    .replace(/<\/\s*(p|div|li|h[1-6]|tr)\s*>/gi, '\n')
    .replace(/<\s*li[^>]*>/gi, '• ');
  let text: string;
  if (typeof DOMParser !== 'undefined') {
    text = new DOMParser().parseFromString(marked, 'text/html').body.textContent ?? '';
  } else {
    text = marked.replace(/<[^>]+>/g, '').replace(/&nbsp;/g, ' ').replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&amp;/g, '&');
  }
  return text.replace(/\n{3,}/g, '\n\n').trim();
}

/** Rút gọn để so sánh/xem nhanh: bỏ thẻ rồi cắt `max` ký tự. */
export function textSnippet(value: unknown, max = 120): string {
  if (value === null || value === undefined || value === '') return '—';
  const s = toReadableText(String(value));
  return s.length > max ? `${s.slice(0, max)}…` : s;
}

/** LocalizedText đã mã hóa → câu tiếng Việt gốc đã điền {0}, {1}… (máy chủ mới dịch theo người xem; đây là phương án hiển thị dự phòng). */
export function decodeLocalized(s: string): string {
  if (!s.startsWith(LOCALIZED_PREFIX)) return s;
  try {
    const { T, A } = JSON.parse(s.slice(LOCALIZED_PREFIX.length)) as { T: string; A?: unknown[] };
    return T.replace(/\{(\d+)\}/g, (_, i: string) => String(A?.[Number(i)] ?? ''));
  } catch {
    return s;
  }
}

function tryJson(s: string): unknown {
  const t = s.trim();
  if (!(t.startsWith('{') && t.endsWith('}')) && !(t.startsWith('[') && t.endsWith(']'))) return undefined;
  try {
    return JSON.parse(t);
  } catch {
    return undefined;
  }
}

/** Tên khóa kỹ thuật → nhãn dễ đọc: camelCase / snake_case → các từ, viết hoa chữ đầu. */
export function humanizeKey(key: string): string {
  const words = key.replace(/_/g, ' ').replace(/([a-z0-9])([A-Z])/g, '$1 $2').trim();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

function scalar(v: unknown): string {
  if (v === null || v === undefined || v === '') return '—';
  if (typeof v === 'boolean') return v ? tx.common.yes : tx.common.no;
  if (typeof v === 'string') return toReadableText(v);
  return String(v);
}

/** Chuỗi bất kỳ → chữ đọc được (một dòng hoặc nhiều dòng), dùng cho chỗ chỉ nhận text (Tooltip, so sánh xung đột…). */
export function toReadableText(value: string): string {
  const s = decodeLocalized(value);
  const json = tryJson(s);
  if (json !== undefined) return jsonToLines(json).join('; ');
  return looksLikeHtml(s) ? stripHtml(s) : s;
}

function jsonToLines(v: unknown, depth = 0): string[] {
  if (Array.isArray(v)) {
    if (v.every((x) => typeof x !== 'object' || x === null)) return [v.map(scalar).join(', ') || '—'];
    return v.flatMap((x, i) => (depth > 1 ? [`#${i + 1}`] : jsonToLines(x, depth + 1).map((l) => `${i + 1}. ${l}`)));
  }
  if (v && typeof v === 'object') {
    return Object.entries(v as Record<string, unknown>).map(([k, x]) =>
      typeof x === 'object' && x !== null ? `${humanizeKey(k)}: ${jsonToLines(x, depth + 1).join(', ')}` : `${humanizeKey(k)}: ${scalar(x)}`);
  }
  return [scalar(v)];
}

/** Giá trị chuỗi hiển thị trong bảng/thẻ: JSON → danh sách nhãn: giá trị; HTML → chữ giữ xuống dòng; còn lại giữ nguyên. */
export function ReadableValue({ value, empty = '—' }: { value: string | null | undefined; empty?: ReactNode }) {
  if (value === null || value === undefined || value === '') return <>{empty}</>;
  const s = decodeLocalized(value);
  const json = tryJson(s);
  if (json !== undefined) {
    const lines = jsonToLines(json);
    return (
      <ul className="ems-readable-list">
        {lines.map((l, i) => {
          const at = l.indexOf(': ');
          return at > 0
            ? <li key={i}><Typography.Text type="secondary">{l.slice(0, at)}:</Typography.Text> {l.slice(at + 2)}</li>
            : <li key={i}>{l}</li>;
        })}
      </ul>
    );
  }
  if (looksLikeHtml(s)) return <span style={{ whiteSpace: 'pre-wrap' }}>{stripHtml(s)}</span>;
  return <span style={{ whiteSpace: 'pre-wrap' }}>{s}</span>;
}

/**
 * Xem trước nội dung HTML (email) đúng như người nhận thấy, cách ly hoàn toàn: iframe sandbox không cho script/form/điều hướng,
 * CSP trong tài liệu chỉ cho ảnh (https/data) và style nội tuyến. Nội dung không phải HTML → hiện như chữ.
 */
export function HtmlPreview({ html, minHeight = 160 }: { html: string | null | undefined; minHeight?: number }) {
  if (!html) return <Typography.Text type="secondary">—</Typography.Text>;
  if (!looksLikeHtml(html)) return <Typography.Paragraph style={{ whiteSpace: 'pre-wrap', marginBottom: 0 }}>{html}</Typography.Paragraph>;
  const doc = `<!doctype html><html><head><meta charset="utf-8">`
    + `<meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src https: data:; style-src 'unsafe-inline'">`
    + `<style>body{margin:12px;font:14px/1.55 "Segoe UI",system-ui,sans-serif;color:#1f2937;background:#fff;word-wrap:break-word}img{max-width:100%}</style>`
    + `</head><body>${html}</body></html>`;
  return (
    <iframe
      title={tx.readable.previewTitle}
      sandbox=""
      referrerPolicy="no-referrer"
      srcDoc={doc}
      className="ems-html-preview"
      style={{ minHeight }}
      onLoad={(e) => {
        // Cao theo nội dung (sandbox không script nên đọc kích thước từ trang cha; cùng nguồn rỗng → có thể đọc được hoặc giữ chiều cao tối thiểu).
        try {
          const h = e.currentTarget.contentDocument?.body?.scrollHeight;
          if (h) e.currentTarget.style.height = `${Math.min(Math.max(h + 24, minHeight), 640)}px`;
        } catch {
          /* không đọc được – giữ chiều cao tối thiểu */
        }
      }}
    />
  );
}
