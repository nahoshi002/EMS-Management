import { Empty, Tooltip, Typography, theme } from 'antd';
import { useMemo, useState } from 'react';
import { tx, locale } from '@/i18n';
import type { BarItem } from './charts';

/**
 * Các dạng biểu đồ bổ sung (2026-12-06 – chủ dự án: "đa dạng, có đối chiếu"), chọn theo việc của dữ liệu (dataviz):
 * - SegmentedBar: MỘT tổng chia ≤ 6 phần, đọc nhanh (thay cho biểu đồ tròn/donut);
 * - StackedBars: so sánh NHIỀU tổng trên cùng trục (đơn vị × tình trạng, loại hồ sơ × trạng thái);
 * - TrendArea: xu hướng theo thời gian (đường + vùng, rê chuột có đường dóng);
 * - DivergingBars: đối chiếu hai chiều quanh mốc 0 (vào ↔ ra theo đơn vị);
 * - FunnelChart: các bước lồng nhau, ghi tỉ lệ giữ lại so với bước trước;
 * - RatioStat: một tỉ lệ nổi bật (số lớn + thước + ngưỡng).
 * Màu danh tính: --ems-cat-1..6 theo thứ tự cố định (theme.ts categoricalFor – đã chạy kiểm tra bảng màu cho nền sáng và nền tối); phần gộp "Khác"
 * dùng xám. Chữ luôn dùng màu chữ, không dùng màu chuỗi; mỗi biểu đồ có role="img" + aria-label đọc đủ số liệu.
 */
export const CAT = [1, 2, 3, 4, 5, 6].map((i) => `var(--ems-cat-${i})`);
const OTHER = 'var(--ems-cat-other)';
const num = (v: number) => v.toLocaleString(locale(), { maximumFractionDigits: 2 });
const pct = (part: number, total: number) => (total > 0 ? `${Math.round((part / total) * 100)}%` : '—');

/** Gộp phần đuôi thành "Khác" khi quá `max` phần (không sinh thêm màu). */
function fold(items: BarItem[], max: number): (BarItem & { color: string })[] {
  const list = items.filter((x) => x.value > 0);
  const head = list.length > max ? list.slice(0, max - 1) : list;
  const rest = list.length > max ? list.slice(max - 1) : [];
  const out = head.map((x, i) => ({ ...x, color: CAT[i] }));
  if (rest.length > 0) out.push({ key: '__other', label: tx.charts.other(rest.length), value: rest.reduce((t, x) => t + x.value, 0), color: OTHER });
  return out;
}

/** Một tổng chia phần: thanh cao 28px, mỗi phần một khối, tỉ trọng in trong khối nếu đủ chỗ; chú giải tên + số bên dưới. */
export function SegmentedBar({ items, format = num, sort = true, max = 6, emptyText }: {
  items: BarItem[]; format?: (v: number) => string; sort?: boolean; max?: number; emptyText?: string;
}) {
  const parts = fold(sort ? [...items].sort((a, b) => b.value - a.value) : items, max);
  const total = parts.reduce((t, x) => t + x.value, 0);
  if (total === 0) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={emptyText ?? tx.charts.noData} />;
  return (
    <div role="img" aria-label={parts.map((p) => `${p.label}: ${format(p.value)} (${pct(p.value, total)})`).join('; ')}>
      <div className="ems-seg">
        {parts.map((p) => {
          const share = p.value / total;
          return (
            <Tooltip key={p.key} title={`${p.label}: ${format(p.value)} · ${pct(p.value, total)}`}>
              <div className="ems-seg-part" style={{ flexGrow: p.value, background: p.color }}>
                {share >= 0.1 && <span>{pct(p.value, total)}</span>}
              </div>
            </Tooltip>
          );
        })}
      </div>
      <ul className="ems-legend">
        {parts.map((p) => (
          <li key={p.key}>
            <span className="ems-swatch" style={{ background: p.color }} aria-hidden />
            <span className="ems-legend-name">{p.label}</span>
            <span className="ems-legend-value">{format(p.value)}</span>
          </li>
        ))}
      </ul>
    </div>
  );
}

export interface StackRow {
  key: string;
  label: string;
  values: number[];
}

/** Nhiều tổng trên cùng trục: mỗi dòng một thanh ngang chồng các phần (màu danh tính theo thứ tự `series`), số tổng ở cuối dòng. */
export function StackedBars({ rows, series, format = num, limit = 8 }: { rows: StackRow[]; series: string[]; format?: (v: number) => string; limit?: number }) {
  const shown = [...rows].sort((a, b) => sum(b.values) - sum(a.values)).slice(0, limit);
  const max = Math.max(1, ...shown.map((r) => sum(r.values)));
  if (shown.length === 0 || shown.every((r) => sum(r.values) === 0)) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={tx.charts.noData} />;
  const color = (i: number) => (i < CAT.length ? CAT[i] : OTHER);
  return (
    <div role="img" aria-label={shown.map((r) => `${r.label}: ${series.map((s, i) => `${s} ${format(r.values[i] ?? 0)}`).join(', ')}`).join('; ')}>
      <ul className="ems-legend ems-legend-top">
        {series.map((s, i) => (
          <li key={s}><span className="ems-swatch" style={{ background: color(i) }} aria-hidden /><span className="ems-legend-name">{s}</span></li>
        ))}
      </ul>
      {shown.map((r) => {
        const total = sum(r.values);
        return (
          <Tooltip key={r.key} title={<>{r.label}{series.map((s, i) => (r.values[i] ? <div key={s}>{s}: {format(r.values[i])}</div> : null))}</>}>
            <div className="ems-stack-row">
              <Typography.Text type="secondary" ellipsis className="ems-stack-label">{r.label}</Typography.Text>
              <div className="ems-stack-track">
                <div className="ems-stack-fill" style={{ width: `${(total / max) * 100}%` }}>
                  {r.values.map((v, i) => (v > 0 ? <div key={i} style={{ flexGrow: v, background: color(i) }} /> : null))}
                </div>
              </div>
              <span className="ems-stack-total">{format(total)}</span>
            </div>
          </Tooltip>
        );
      })}
    </div>
  );
}

const sum = (xs: number[]) => xs.reduce((t, x) => t + Math.max(x, 0), 0);

/** Xu hướng theo thời gian: đường 2px + vùng nhạt, mốc 0, 3 đường lưới mờ; rê chuột hiện đường dóng và số của điểm gần nhất. */
export function TrendArea({ points, format = num, height = 140, color = CAT[1] }: {
  points: { label: string; value: number }[]; format?: (v: number) => string; height?: number; color?: string;
}) {
  const { token } = theme.useToken();
  const [hover, setHover] = useState<number | null>(null);
  const W = 600;
  const pad = { t: 10, b: 4 };
  const max = Math.max(1, ...points.map((p) => p.value));
  const geo = useMemo(() => points.map((p, i) => ({
    x: points.length === 1 ? W / 2 : (i / (points.length - 1)) * W,
    y: pad.t + (1 - p.value / max) * (height - pad.t - pad.b),
  })), [points, max, height, pad.t, pad.b]);
  if (points.length === 0) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={tx.charts.noData} />;
  const line = geo.map((g, i) => `${i === 0 ? 'M' : 'L'}${g.x.toFixed(1)},${g.y.toFixed(1)}`).join(' ');
  const area = `${line} L${geo[geo.length - 1].x},${height} L${geo[0].x},${height} Z`;
  const onMove = (e: React.MouseEvent<SVGSVGElement>) => {
    const box = e.currentTarget.getBoundingClientRect();
    const x = ((e.clientX - box.left) / box.width) * W;
    let best = 0;
    geo.forEach((g, i) => { if (Math.abs(g.x - x) < Math.abs(geo[best].x - x)) best = i; });
    setHover(best);
  };
  const h = hover === null ? null : { p: points[hover], g: geo[hover] };
  return (
    <div className="ems-trend" role="img" aria-label={points.map((p) => `${p.label}: ${format(p.value)}`).join('; ')}>
      <div style={{ position: 'relative' }}>
        <svg viewBox={`0 0 ${W} ${height}`} preserveAspectRatio="none" width="100%" height={height} onMouseMove={onMove} onMouseLeave={() => setHover(null)}>
          {[0.25, 0.5, 0.75].map((f) => (
            <line key={f} x1={0} x2={W} y1={pad.t + f * (height - pad.t - pad.b)} y2={pad.t + f * (height - pad.t - pad.b)} stroke={token.colorBorderSecondary} strokeDasharray="3 4" vectorEffect="non-scaling-stroke" />
          ))}
          <line x1={0} x2={W} y1={height - 0.5} y2={height - 0.5} stroke={token.colorBorder} vectorEffect="non-scaling-stroke" />
          <path d={area} fill={color} opacity={0.14} />
          <path d={line} fill="none" stroke={color} strokeWidth={2} vectorEffect="non-scaling-stroke" strokeLinejoin="round" />
          {h && <line x1={h.g.x} x2={h.g.x} y1={0} y2={height} stroke={token.colorTextTertiary} strokeDasharray="2 3" vectorEffect="non-scaling-stroke" />}
        </svg>
        {h && (
          <>
            <span className="ems-trend-dot" style={{ left: `${(h.g.x / W) * 100}%`, top: h.g.y, background: color }} />
            <div className="ems-trend-tip" style={{ left: `${(h.g.x / W) * 100}%` }}>
              <b>{format(h.p.value)}</b> <span>{h.p.label}</span>
            </div>
          </>
        )}
      </div>
      <div className="ems-trend-axis">
        {points.map((p, i) => (
          <span key={p.label} style={{ visibility: points.length > 8 && i % 2 === 1 && i !== points.length - 1 ? 'hidden' : 'visible' }}>{p.label}</span>
        ))}
      </div>
    </div>
  );
}

export interface DivergingRow {
  key: string;
  label: string;
  left: number;
  right: number;
}

/** Đối chiếu hai chiều quanh mốc giữa: bên trái `leftName`, bên phải `rightName` (hai màu danh tính + chú giải), số ghi ở đầu thanh. */
export function DivergingBars({ rows, leftName, rightName, format = num, limit = 8 }: {
  rows: DivergingRow[]; leftName: string; rightName: string; format?: (v: number) => string; limit?: number;
}) {
  const shown = [...rows].sort((a, b) => b.left + b.right - (a.left + a.right)).filter((r) => r.left + r.right > 0).slice(0, limit);
  const max = Math.max(1, ...shown.flatMap((r) => [r.left, r.right]));
  if (shown.length === 0) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={tx.charts.noData} />;
  return (
    <div role="img" aria-label={shown.map((r) => `${r.label}: ${leftName} ${format(r.left)}, ${rightName} ${format(r.right)}`).join('; ')}>
      <div className="ems-div-head">
        <span><span className="ems-swatch" style={{ background: CAT[0] }} aria-hidden /> {leftName}</span>
        <span>{rightName} <span className="ems-swatch" style={{ background: CAT[1] }} aria-hidden /></span>
      </div>
      {shown.map((r) => (
        <Tooltip key={r.key} title={`${r.label}: ${leftName} ${format(r.left)} · ${rightName} ${format(r.right)}`}>
          <div className="ems-div-row">
            <div className="ems-div-side ems-div-left">
              <span className="ems-div-num">{r.left > 0 ? format(r.left) : ''}</span>
              <div className="ems-div-bar" style={{ width: `${(r.left / max) * 100}%`, background: CAT[0] }} />
            </div>
            <Typography.Text ellipsis className="ems-div-label">{r.label}</Typography.Text>
            <div className="ems-div-side">
              <div className="ems-div-bar" style={{ width: `${(r.right / max) * 100}%`, background: CAT[1] }} />
              <span className="ems-div-num">{r.right > 0 ? format(r.right) : ''}</span>
            </div>
          </div>
        </Tooltip>
      ))}
    </div>
  );
}

/** Phễu: các bước lồng nhau, thanh căn giữa (một màu), ghi số và tỉ lệ giữ lại so với bước trước. */
export function FunnelChart({ steps, format = num }: { steps: BarItem[]; format?: (v: number) => string }) {
  const max = Math.max(1, ...steps.map((s) => s.value));
  if (steps.every((s) => s.value === 0)) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={tx.charts.noData} />;
  return (
    <div role="img" aria-label={steps.map((s) => `${s.label}: ${format(s.value)}`).join('; ')} className="ems-funnel">
      {steps.map((s, i) => (
        <div key={s.key} className="ems-funnel-step">
          <div className="ems-funnel-meta">
            <span className="ems-funnel-name">{s.label}</span>
            <span className="ems-funnel-value">{format(s.value)}</span>
            {i > 0 && <span className="ems-funnel-rate">{tx.chartKit.kept(pct(s.value, steps[i - 1].value))}</span>}
          </div>
          <div className="ems-funnel-track">
            <div className="ems-funnel-bar" style={{ width: `${Math.max((s.value / max) * 100, s.value > 0 ? 2 : 0)}%`, opacity: 1 - i * 0.12 }} />
          </div>
        </div>
      ))}
    </div>
  );
}

/** Một tỉ lệ nổi bật: số % lớn, "phần/tổng", thước có vạch ngưỡng; dưới ngưỡng thì thước và chữ mang màu cảnh báo kèm chữ. */
export function RatioStat({ label, part, total, warnBelow, format = num }: { label: string; part: number; total: number; warnBelow?: number; format?: (v: number) => string }) {
  const { token } = theme.useToken();
  const ratio = total > 0 ? Math.min(1, Math.max(0, part / total)) : null;
  const low = ratio !== null && warnBelow !== undefined && ratio < warnBelow;
  return (
    <div className="ems-ratio" role="img" aria-label={`${label}: ${ratio === null ? '—' : pct(part, total)} (${format(part)}/${format(total)})`}>
      <div className="ems-ratio-label">{label}</div>
      <div className="ems-ratio-value" style={{ color: low ? token.colorWarning : undefined }}>{ratio === null ? '—' : pct(part, total)}</div>
      <div className="ems-ratio-track">
        {ratio !== null && <div className="ems-ratio-fill" style={{ width: `${ratio * 100}%`, background: low ? token.colorWarning : CAT[1] }} />}
        {warnBelow !== undefined && <span className="ems-ratio-target" style={{ left: `${warnBelow * 100}%` }} title={tx.chartKit.target(`${Math.round(warnBelow * 100)}%`)} />}
      </div>
      <div className="ems-ratio-caption">
        {`${format(part)}/${format(total)}`}
        {low && <span style={{ color: token.colorWarning, fontWeight: 600 }}> · {tx.charts.low}</span>}
        {warnBelow !== undefined && <span> · {tx.chartKit.target(`${Math.round(warnBelow * 100)}%`)}</span>}
      </div>
    </div>
  );
}
