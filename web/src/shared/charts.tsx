import { Card, Empty, Space, Tooltip, Typography, theme } from 'antd';
import type { ReactNode } from 'react';
import { tx, locale } from '@/i18n';

/**
 * Biểu đồ dùng chung cho các trang báo cáo (ui-gaps 2026-11-22) – vẽ bằng div/CSS, không thêm thư viện.
 * Quy ước (dataviz): một màu cho đại lượng một chuỗi; hai chuỗi dùng màu danh tính cố định theo thứ tự + chú giải; mốc 0 chung; đầu thanh bo
 * 4px; số ghi trực tiếp, chữ dùng màu chữ (không dùng màu chuỗi); rê chuột xem chi tiết; role="img" + aria-label đọc được toàn bộ số liệu.
 */
// Danh tính chuỗi 1–2 theo bộ màu chủ đề (theme.ts seriesFor – đã kiểm CVD/tương phản cho cả nền sáng và nền tối), qua biến CSS.
export const SERIES = ['var(--ems-series-1)', 'var(--ems-series-2)'] as const;
const BAR = SERIES[0];
const num = (v: number) => v.toLocaleString(locale(), { maximumFractionDigits: 2 });

export interface BarItem {
  key: string;
  label: string;
  value: number;
}

/** Khung một biểu đồ: tiêu đề + nội dung, cao bằng nhau khi đặt cạnh nhau. */
export function ChartCard({ title, extra, children }: { title: string; extra?: ReactNode; children: ReactNode }) {
  return (
    <Card size="small" title={title} extra={extra} style={{ height: '100%' }}>
      {children}
    </Card>
  );
}

/** Thanh ngang xếp hạng theo nhóm (một màu, chung mốc 0): nhãn – thanh – số. */
export function BarList({ items, format = num, sort = true, emptyText, limit = 10 }: {
  items: BarItem[]; format?: (v: number) => string; sort?: boolean; emptyText?: string;
  /** Khi xếp hạng: chỉ hiện N nhóm lớn nhất, phần còn lại gộp "Khác" (không sinh thêm thanh vô hạn). */
  limit?: number;
}) {
  const { token } = theme.useToken();
  const sorted = sort ? [...items].sort((a, b) => b.value - a.value) : items;
  const rows = sort && sorted.length > limit
    ? [...sorted.slice(0, limit), { key: '__other', label: tx.charts.other(sorted.length - limit), value: sorted.slice(limit).reduce((t, r) => t + r.value, 0) }]
    : sorted;
  if (rows.length === 0 || rows.every((r) => r.value === 0)) {
    return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={emptyText ?? tx.charts.noData} />;
  }
  const max = Math.max(...rows.map((r) => r.value), 1);
  return (
    <div role="img" aria-label={rows.map((r) => `${r.label}: ${format(r.value)}`).join('; ')}>
      {rows.map((r) => (
        <Tooltip key={r.key} title={`${r.label}: ${format(r.value)}`}>
          <div style={{ display: 'grid', gridTemplateColumns: 'minmax(80px, 1fr) 2fr minmax(48px, auto)', gap: 8, alignItems: 'center', padding: '3px 0' }}>
            <Typography.Text type="secondary" ellipsis style={{ fontSize: 13 }}>{r.label}</Typography.Text>
            <div style={{ height: 10, background: token.colorFillSecondary, borderRadius: 4 }}>
              <div style={{ width: `${(Math.max(r.value, 0) / max) * 100}%`, minWidth: r.value > 0 ? 4 : 0, height: 10, background: BAR, borderRadius: 4 }} />
            </div>
            <Typography.Text style={{ fontSize: 13, textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>{format(r.value)}</Typography.Text>
          </div>
        </Tooltip>
      ))}
    </div>
  );
}

/** Tỉ lệ một phần / tổng (vd đúng hạn, hoàn thành): thanh + "phần/tổng · %". Tổng 0 → "—". */
export function RateMeter({ label, part, total, format = num, warnBelow }: { label: string; part: number; total: number; format?: (v: number) => string; warnBelow?: number }) {
  const { token } = theme.useToken();
  const ratio = total > 0 ? Math.min(1, Math.max(0, part / total)) : null;
  const low = ratio !== null && warnBelow !== undefined && ratio < warnBelow;
  const text = ratio === null ? '—' : `${format(part)}/${format(total)} · ${Math.round(ratio * 100)}%`;
  return (
    <div style={{ padding: '4px 0' }} role="img" aria-label={`${label}: ${text}`}>
      <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8 }}>
        <Typography.Text type="secondary" style={{ fontSize: 13 }}>{label}</Typography.Text>
        <Typography.Text style={{ fontSize: 13, fontVariantNumeric: 'tabular-nums' }}>
          {text}{low && <Typography.Text type="warning" style={{ fontSize: 12, marginLeft: 6 }}>{tx.charts.low}</Typography.Text>}
        </Typography.Text>
      </div>
      <div style={{ height: 8, background: token.colorFillSecondary, borderRadius: 4, marginTop: 4 }}>
        {ratio !== null && <div style={{ width: `${ratio * 100}%`, minWidth: part > 0 ? 4 : 0, height: 8, background: low ? token.colorWarning : BAR, borderRadius: 4 }} />}
      </div>
    </div>
  );
}

export interface ColumnSeries {
  name: string;
  values: number[];
}

/** Cột nhóm theo danh mục (vd tháng) cho tối đa 2 chuỗi cùng đơn vị – chú giải luôn hiện; rê chuột vào nhóm xem số của mọi chuỗi. */
export function GroupedColumns({ categories, series, format = num, height = 160 }: { categories: string[]; series: ColumnSeries[]; format?: (v: number) => string; height?: number }) {
  const { token } = theme.useToken();
  const max = Math.max(1, ...series.flatMap((s) => s.values.map((v) => Math.max(v, 0))));
  if (categories.length === 0) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={tx.charts.noData} />;
  const label = categories.map((c, i) => `${c}: ${series.map((s) => `${s.name} ${format(s.values[i] ?? 0)}`).join(', ')}`).join('; ');
  return (
    <div role="img" aria-label={label}>
      {series.length > 1 && (
        <Space size="middle" style={{ marginBottom: 8 }}>
          {series.map((s, i) => (
            <Space key={s.name} size={4}>
              <span style={{ display: 'inline-block', width: 10, height: 10, borderRadius: 2, background: SERIES[i] }} />
              <Typography.Text type="secondary" style={{ fontSize: 12 }}>{s.name}</Typography.Text>
            </Space>
          ))}
        </Space>
      )}
      <div style={{ display: 'flex', alignItems: 'flex-end', gap: 8, height, borderBottom: `1px solid ${token.colorBorderSecondary}` }}>
        {categories.map((c, i) => (
          <Tooltip key={`${i}-${c}`} title={<>{c}{series.map((s) => <div key={s.name}>{s.name}: {format(s.values[i] ?? 0)}</div>)}</>}>
            <div style={{ flex: 1, height: '100%', display: 'flex', alignItems: 'flex-end', justifyContent: 'center', gap: 2 }}>
              {series.map((s, j) => {
                const v = Math.max(s.values[i] ?? 0, 0);
                return <div key={s.name} style={{ width: '100%', maxWidth: 28, height: `${(v / max) * 100}%`, minHeight: v > 0 ? 2 : 0, background: SERIES[j], borderRadius: '4px 4px 0 0' }} />;
              })}
            </div>
          </Tooltip>
        ))}
      </div>
      <div style={{ display: 'flex', gap: 8 }}>
        {categories.map((c, i) => (
          <Typography.Text key={`${i}-${c}`} type="secondary" ellipsis style={{ flex: 1, textAlign: 'center', fontSize: 12 }}>{c}</Typography.Text>
        ))}
      </div>
    </div>
  );
}

/** {key,count}[] của API báo cáo → mục biểu đồ; nhãn mặc định dịch trạng thái (tx.status), không có thì giữ khóa. */
export function countItems(rows: { key: string; count: number }[], label?: (key: string) => string): BarItem[] {
  return rows.map((r) => ({ key: r.key, label: label?.(r.key) ?? (tx.status as Record<string, string>)[r.key] ?? r.key, value: r.count }));
}

/** Thanh nhỏ trong ô bảng: tỉ lệ value/max + số (vd tiến độ %, giờ công so với người nhiều nhất). */
export function InlineBar({ value, max, text }: { value: number; max: number; text: string }) {
  const { token } = theme.useToken();
  const ratio = max > 0 ? Math.min(1, Math.max(0, value / max)) : 0;
  return (
    <div style={{ display: 'grid', gridTemplateColumns: 'minmax(48px, 1fr) auto', gap: 8, alignItems: 'center' }} aria-label={text}>
      <div style={{ height: 8, background: token.colorFillSecondary, borderRadius: 4 }}>
        <div style={{ width: `${ratio * 100}%`, minWidth: value > 0 ? 4 : 0, height: 8, background: BAR, borderRadius: 4 }} />
      </div>
      <Typography.Text style={{ fontSize: 13, fontVariantNumeric: 'tabular-nums' }}>{text}</Typography.Text>
    </div>
  );
}

/**
 * Thanh tỉ lệ hai phần trên cùng một tổng (vd ngân sách: đã chi + đã cam kết / tổng). Hai màu danh tính cố định + chú giải bằng chữ;
 * khe 2px giữa hai phần; vượt tổng thì thanh đầy và chữ báo vượt.
 */
export function StackedMeter({ label, parts, total, format = num }: {
  label: string; parts: [ColumnSeries['name'], number][]; total: number; format?: (v: number) => string;
}) {
  const { token } = theme.useToken();
  const used = parts.reduce((t, [, v]) => t + Math.max(v, 0), 0);
  const scale = Math.max(total, used, 1);
  const over = used > total;
  const text = `${parts.map(([n, v]) => `${n} ${format(v)}`).join(' · ')} / ${format(total)}`;
  return (
    <div style={{ padding: '6px 0' }} role="img" aria-label={`${label}: ${text}`}>
      <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' }}>
        <Typography.Text style={{ fontSize: 13 }}>{label}</Typography.Text>
        <Typography.Text type="secondary" style={{ fontSize: 12, fontVariantNumeric: 'tabular-nums' }}>
          {text}{total > 0 && ` · ${Math.round((used / total) * 100)}%`}
          {over && <Typography.Text type="danger" style={{ fontSize: 12, marginLeft: 6 }}>{tx.charts.over}</Typography.Text>}
        </Typography.Text>
      </div>
      <div style={{ display: 'flex', gap: 2, height: 10, background: token.colorFillSecondary, borderRadius: 4, marginTop: 4, overflow: 'hidden' }}>
        {parts.map(([n, v], i) => (
          <Tooltip key={n} title={`${n}: ${format(v)}`}>
            <div style={{ width: `${(Math.max(v, 0) / scale) * 100}%`, background: SERIES[i], minWidth: v > 0 ? 3 : 0 }} />
          </Tooltip>
        ))}
      </div>
    </div>
  );
}

/** Chú giải cho các thanh nhiều phần (đặt một lần trên nhóm thanh). */
export function SeriesLegend({ names }: { names: string[] }) {
  return (
    <Space size="middle" style={{ marginBottom: 4 }}>
      {names.map((n, i) => (
        <Space key={n} size={4}>
          <span style={{ display: 'inline-block', width: 10, height: 10, borderRadius: 2, background: SERIES[i] }} />
          <Typography.Text type="secondary" style={{ fontSize: 12 }}>{n}</Typography.Text>
        </Space>
      ))}
    </Space>
  );
}
