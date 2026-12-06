import {
  AlertOutlined, AppstoreOutlined, CheckCircleOutlined, CustomerServiceOutlined, DollarOutlined, ExclamationCircleOutlined, FileTextOutlined,
  FundOutlined, ProjectOutlined, ReadOutlined, ReloadOutlined, RightOutlined, ScheduleOutlined, SettingOutlined, ShoppingCartOutlined,
  TeamOutlined, ToolOutlined, UserOutlined, WalletOutlined, WarningOutlined,
} from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Col, Empty, Row, Skeleton, Space, Tooltip, Typography, theme } from 'antd';
import { useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { api, unwrap, type Schemas } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { useAuth } from '@/auth/AuthContext';
import { formatDateTime } from '@/shared/dates';
import { formatAmount } from '@/shared/format';
import { tx, locale } from '@/i18n';

type Widget = Schemas['DashboardWidgetDto'];
type Point = Schemas['DashboardPointDto'];

const d = tx.home.dashboard;
const GROUP_ORDER = ['Me', 'Workforce', 'HR', 'Payroll', 'Training', 'Equipment', 'Supply', 'Finance', 'Customer', 'Risk', 'Project', 'Document', 'Leadership', 'System'];
// Biểu tượng nhận nhanh từng nhóm – chỉ trang trí, tên nhóm luôn ghi bằng chữ.
const GROUP_ICON: Record<string, ReactNode> = {
  Me: <UserOutlined />, Workforce: <ScheduleOutlined />, HR: <TeamOutlined />, Payroll: <WalletOutlined />, Training: <ReadOutlined />,
  Equipment: <ToolOutlined />, Supply: <ShoppingCartOutlined />, Finance: <DollarOutlined />, Customer: <CustomerServiceOutlined />,
  Risk: <AlertOutlined />, Project: <ProjectOutlined />, Document: <FileTextOutlined />, Leadership: <FundOutlined />, System: <SettingOutlined />,
  Other: <AppstoreOutlined />,
};
// Một màu cho mọi thanh (đại lượng, không phải danh tính): chuỗi 1 của bộ màu chủ đề (đã kiểm tương phản nền sáng/tối).
const BAR = 'var(--ems-series-1)';
const FILTER_KEY = 'ems.home.group';

function pointLabel(label: string): string {
  if (/^\d{4}-\d{2}$/.test(label)) return `${label.slice(5)}/${label.slice(0, 4)}`;
  if (/^[1-5]$/.test(label)) return d.score(label);
  return d.points[label] ?? (tx.status as Record<string, string>)[label] ?? label;
}

function formatValue(w: Widget): string {
  if (w.value === null || w.value === undefined) return '—';
  if (w.key === 'CRM.Satisfaction_30d') return `${w.value.toLocaleString(locale(), { maximumFractionDigits: 2 })}/5`;
  if (w.unit === 'h') return tx.misc.hours(w.value.toLocaleString(locale(), { maximumFractionDigits: 1 }));
  if (w.unit) return formatAmount(w.value, w.unit);
  if (w.key === 'PAY.Latest_Gross') return formatAmount(w.value);
  return w.value.toLocaleString(locale());
}

const widgetLabel = (w: Widget) => d.widgets[w.key] ?? w.key;
/** Ô có biểu đồ (chuỗi số liệu hoặc thước ngân sách) → thẻ lớn; còn lại → thẻ chỉ số gọn. */
const hasChart = (w: Widget) => (w.key === 'FIN.Budget_Used' && !!w.total) || (w.series ?? []).some((p) => p.value > 0);
/** Mức độ của máy chủ → kiểu thẻ chỉ số dùng chung với trang báo cáo (.ems-kpi-*). */
// "Ổn" giữ thẻ trung tính (chỉ viên nhãn chữ) – vạch màu chỉ dành cho ô cần chú ý / cần xử lý, tránh rối mắt.
const toneOf = (severity: string) => (severity === 'Danger' ? 'danger' : severity === 'Warning' ? 'warning' : 'default');

/** Mức độ: biểu tượng + chữ trong viên nhãn (không chỉ dựa vào màu). Info không gắn nhãn. */
function SeverityTag({ severity }: { severity: string }) {
  const { token } = theme.useToken();
  const c = severity === 'Danger' ? { fg: token.colorError, bg: token.colorErrorBg }
    : severity === 'Warning' ? { fg: token.colorWarning, bg: token.colorWarningBg }
    : severity === 'Ok' ? { fg: token.colorSuccess, bg: token.colorSuccessBg }
    : null;
  if (!c) return null;
  const icon = severity === 'Danger' ? <ExclamationCircleOutlined /> : severity === 'Warning' ? <WarningOutlined /> : <CheckCircleOutlined />;
  return (
    <span className="ems-severity" style={{ color: c.fg, background: c.bg }}>
      {icon}
      <Typography.Text style={{ fontSize: 12, color: 'inherit' }}>{d.severity[severity] ?? severity}</Typography.Text>
    </span>
  );
}

/** Danh sách thanh ngang (một màu): tên – thanh – số, các thanh chung mốc 0. */
function MeterList({ points }: { points: Point[] }) {
  const { token } = theme.useToken();
  const max = Math.max(1, ...points.map((p) => p.value));
  return (
    <div style={{ marginTop: 12 }}>
      {points.map((p) => (
        <Tooltip key={p.label} title={`${pointLabel(p.label)}: ${p.value.toLocaleString(locale())}`}>
          <div style={{ display: 'grid', gridTemplateColumns: 'minmax(0, 1fr) 2fr 44px', gap: 10, alignItems: 'center', padding: '4px 0' }}>
            <Typography.Text type="secondary" ellipsis style={{ fontSize: 12 }}>{pointLabel(p.label)}</Typography.Text>
            <div style={{ height: 8, background: token.colorFillSecondary, borderRadius: 4 }}>
              <div style={{ width: `${(p.value / max) * 100}%`, minWidth: p.value > 0 ? 4 : 0, height: 8, background: BAR, borderRadius: 4, transition: 'width .4s ease' }} />
            </div>
            <Typography.Text style={{ fontSize: 12, textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>{p.value.toLocaleString(locale())}</Typography.Text>
          </div>
        </Tooltip>
      ))}
    </div>
  );
}

/** Cột theo tháng (một màu, mốc 0 chung, đầu cột bo 4px, khe 2px giữa cột); rê chuột xem số. */
function MonthColumns({ points, title }: { points: Point[]; title: string }) {
  const { token } = theme.useToken();
  const max = Math.max(1, ...points.map((p) => p.value));
  return (
    <div style={{ marginTop: 12 }} role="img" aria-label={`${title}: ${points.map((p) => `${pointLabel(p.label)} ${p.value}`).join(', ')}`}>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>{title}</Typography.Text>
      <div style={{ display: 'flex', alignItems: 'flex-end', gap: 2, height: 88, borderBottom: `1px solid ${token.colorBorderSecondary}`, marginTop: 6 }}>
        {points.map((p) => (
          <Tooltip key={p.label} title={`${pointLabel(p.label)}: ${p.value.toLocaleString(locale())}`}>
            <div style={{ flex: 1, height: '100%', display: 'flex', alignItems: 'flex-end', justifyContent: 'center' }}>
              <div style={{ width: '100%', maxWidth: 28, height: `${(p.value / max) * 100}%`, minHeight: p.value > 0 ? 2 : 0, background: BAR, borderRadius: '4px 4px 0 0' }} />
            </div>
          </Tooltip>
        ))}
      </div>
      <div style={{ display: 'flex', gap: 2 }}>
        {points.map((p) => (
          <Typography.Text key={p.label} type="secondary" style={{ flex: 1, textAlign: 'center', fontSize: 11 }}>{pointLabel(p.label).slice(0, 2)}</Typography.Text>
        ))}
      </div>
    </div>
  );
}

/** Thước tỉ lệ (đã dùng / tổng): phần đã dùng mang mức độ. */
function Meter({ value, total, severity }: { value: number; total: number; severity: string }) {
  const { token } = theme.useToken();
  const ratio = Math.min(1, value / total);
  const color = severity === 'Danger' ? token.colorError : severity === 'Warning' ? token.colorWarning : BAR;
  return (
    <div style={{ marginTop: 12 }}>
      <div style={{ height: 10, background: token.colorFillSecondary, borderRadius: 5 }}>
        <div style={{ width: `${ratio * 100}%`, height: 10, background: color, borderRadius: 5, transition: 'width .4s ease' }} />
      </div>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>{`${Math.round((value / total) * 100)}% · ${d.outOf(formatAmount(total, null))}`}</Typography.Text>
    </div>
  );
}

/** Ô thống kê: thẻ chỉ số gọn (giống trang báo cáo) hoặc thẻ biểu đồ khi ô có chuỗi số liệu. */
function WidgetTile({ w, icon }: { w: Widget; icon: ReactNode }) {
  const navigate = useNavigate();
  const label = widgetLabel(w);
  const series = w.series ?? [];
  const byMonth = series.length > 0 && series.every((p) => /^\d{4}-\d{2}$/.test(p.label));
  const monthly = byMonth && series.some((p) => p.value > 0);
  const monthlyEmpty = byMonth && !monthly;
  const isMeter = w.key === 'FIN.Budget_Used' && w.total;
  const chart = hasChart(w);
  const open = () => w.link && navigate(w.link);
  return (
    <div
      className={`ems-kpi ems-kpi-${toneOf(w.severity)} ems-tile-card${w.link ? ' ems-clickable' : ''}${chart ? ' ems-tile-chart' : ''}`}
      data-widget={w.key}
      role={w.link ? 'link' : undefined}
      tabIndex={w.link ? 0 : undefined}
      aria-label={`${label}: ${formatValue(w)}`}
      onClick={open}
      onKeyDown={(e) => { if (e.key === 'Enter') open(); }}
    >
      <div className="ems-kpi-top">
        <span className="ems-icon-chip ems-kpi-chip" aria-hidden>{icon}</span>
        <span className="ems-kpi-label" style={{ flex: 1 }}>{label}</span>
        {w.link && <RightOutlined className="ems-tile-arrow" aria-hidden />}
      </div>
      <Space align="baseline" wrap size={6} style={{ marginTop: 8 }}>
        <span className="ems-kpi-value" style={{ marginTop: 0 }}>{formatValue(w)}</span>
        {!isMeter && !!w.total && w.key !== 'CRM.Satisfaction_30d' && (
          <Typography.Text type="secondary">{d.outOf(w.total.toLocaleString(locale()))}</Typography.Text>
        )}
      </Space>
      <div style={{ minHeight: 4, marginTop: 4 }}><SeverityTag severity={w.severity} /></div>
      {isMeter && <Meter value={w.value ?? 0} total={w.total!} severity={w.severity} />}
      {monthly && <MonthColumns points={series} title={d.hiresTitle} />}
      {/* Chuỗi toàn 0 thì không vẽ thanh rỗng (ô hiện như thẻ chỉ số gọn). */}
      {chart && !monthly && !monthlyEmpty && series.length > 0 && <MeterList points={series} />}
    </div>
  );
}

/** Băng chào: lời chào theo buổi, ngày hôm nay, số ô cần xử lý. */
function Hero({ name, widgets, generatedAt, loading, onReload }: {
  name: string; widgets: Widget[] | null; generatedAt?: string; loading: boolean; onReload: () => void;
}) {
  const now = new Date();
  const today = now.toLocaleDateString(locale(), { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
  const count = (s: string) => widgets?.filter((w) => w.severity === s).length ?? 0;
  const stats = widgets && widgets.length > 0
    ? [
        { key: 'danger', value: count('Danger'), label: tx.home.stats.danger, icon: <ExclamationCircleOutlined /> },
        { key: 'warning', value: count('Warning'), label: tx.home.stats.warning, icon: <WarningOutlined /> },
        { key: 'tiles', value: widgets.length, label: tx.home.stats.tiles, icon: <AppstoreOutlined /> },
      ]
    : [];
  return (
    <section className="ems-hero ems-rise">
      <div style={{ display: 'flex', justifyContent: 'space-between', gap: 16, flexWrap: 'wrap', position: 'relative', zIndex: 1 }}>
        <div style={{ minWidth: 0 }}>
          <div className="ems-hero-eyebrow">{tx.home.greeting(now.getHours())} · {today}</div>
          <h1>{tx.home.welcome(name)}</h1>
          <div className="ems-hero-hint">{d.scopeHint}</div>
        </div>
        <Space className="ems-hero-actions" align="start" wrap>
          {generatedAt && <span style={{ color: 'rgba(255,255,255,0.78)', fontSize: 12, lineHeight: '32px' }}>{d.updatedAt(formatDateTime(generatedAt))}</span>}
          <Button icon={<ReloadOutlined />} loading={loading} onClick={onReload}>{d.reload}</Button>
        </Space>
      </div>
      {stats.length > 0 && (
        <div className="ems-hero-stats">
          {stats.map((s) => (
            <div key={s.key} className="ems-hero-stat">
              <b>{s.value.toLocaleString(locale())}</b>
              <span>{s.icon} {s.label}</span>
            </div>
          ))}
        </div>
      )}
    </section>
  );
}

/** Khung "Cần xử lý" bên phải: ô nguy cấp rồi cần chú ý; bấm mở danh sách đã lọc. Chữ ghép "tên · số" để đọc liền một dòng. */
function PriorityPanel({ widgets }: { widgets: Widget[] }) {
  const navigate = useNavigate();
  const { token } = theme.useToken();
  const items = widgets.filter((w) => w.severity === 'Danger' || w.severity === 'Warning')
    .sort((a, b) => (a.severity === b.severity ? 0 : a.severity === 'Danger' ? -1 : 1));
  return (
    <Card size="small" className="ems-priority" title={<span><AlertOutlined style={{ color: 'var(--ems-accent)', marginRight: 8 }} />{tx.home.priority.title}</span>}>
      <Typography.Paragraph type="secondary" style={{ fontSize: 12, marginBottom: 8 }}>{tx.home.priority.hint}</Typography.Paragraph>
      {items.length === 0 ? (
        <div className="ems-priority-empty"><CheckCircleOutlined style={{ color: token.colorSuccess, fontSize: 20 }} /> {tx.home.priority.empty}</div>
      ) : (
        <ul className="ems-priority-list">
          {items.map((w) => {
            const danger = w.severity === 'Danger';
            return (
              <li key={w.key}>
                <button type="button" disabled={!w.link} onClick={() => w.link && navigate(w.link)}>
                  <span className="ems-priority-icon" style={{ color: danger ? token.colorError : token.colorWarning, background: danger ? token.colorErrorBg : token.colorWarningBg }}>
                    {danger ? <ExclamationCircleOutlined /> : <WarningOutlined />}
                  </span>
                  <span className="ems-priority-text">{`${widgetLabel(w)} · ${formatValue(w)}`}</span>
                  {w.link && <RightOutlined style={{ fontSize: 11, color: token.colorTextQuaternary }} aria-hidden />}
                </button>
              </li>
            );
          })}
        </ul>
      )}
    </Card>
  );
}

function readFilter(): string {
  try {
    return localStorage.getItem(FILTER_KEY) ?? 'all';
  } catch {
    return 'all';
  }
}

/**
 * Trang chủ = trang tổng quan theo quyền (chốt 2026-11-14). Bố cục bảng điều khiển (2026-12-06, kiểu Microsoft 365 admin / Google Admin):
 * băng chào → dải lọc theo lĩnh vực → cột chính (mỗi lĩnh vực: thẻ chỉ số gọn, thẻ biểu đồ rộng hơn) + cột phải cố định "Cần xử lý".
 */
export function HomePage() {
  const { me } = useAuth();
  const q = useQuery({ queryKey: ['dashboard'], queryFn: () => unwrap(api.GET('/api/v1/Me/Dashboard')) });
  const [filter, setFilterState] = useState(readFilter);
  const widgets = q.data?.widgets ?? [];
  // Trong nhóm: ô cần xử lý ngay, cần chú ý lên trước; còn lại giữ thứ tự máy chủ (theo phân hệ).
  const rank = (w: Widget) => ({ Danger: 0, Warning: 1 } as Record<string, number>)[w.severity] ?? 2;
  const sorted = [...widgets].sort((a, b) => rank(a) - rank(b));
  const groups = GROUP_ORDER.map((g) => ({ key: g, items: sorted.filter((w) => w.group === g) }))
    .concat([{ key: 'Other', items: sorted.filter((w) => !GROUP_ORDER.includes(w.group)) }])
    .filter((g) => g.items.length > 0);
  const active = groups.some((g) => g.key === filter) ? filter : 'all';
  const shown = active === 'all' ? groups : groups.filter((g) => g.key === active);
  const setFilter = (value: string) => {
    setFilterState(value);
    try {
      localStorage.setItem(FILTER_KEY, value);
    } catch {
      /* trình duyệt chặn lưu trữ */
    }
  };

  return (
    <Space direction="vertical" size={20} style={{ width: '100%' }}>
      <Hero name={me?.loginName ?? ''} widgets={q.data ? widgets : null} generatedAt={q.data?.generatedAt} loading={q.isFetching} onReload={() => void q.refetch()} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {q.data && q.data.failedModules.length > 0 && <Alert type="warning" showIcon message={d.failed(q.data.failedModules.join(', '))} />}
      {q.isLoading && (
        <div className="ems-kpi-grid">
          {Array.from({ length: 8 }, (_, i) => <Card key={i} size="small"><Skeleton active paragraph={{ rows: 2 }} /></Card>)}
        </div>
      )}
      {q.data && widgets.length === 0 && <Card><Empty description={d.empty} /></Card>}
      {groups.length > 1 && (
        <div className="ems-chips" role="toolbar" aria-label={tx.home.filter.label}>
          {[{ key: 'all', text: `${tx.home.filter.all} · ${widgets.length}`, alert: false },
            ...groups.map((g) => ({ key: g.key, text: `${d.groups[g.key] ?? g.key} · ${g.items.length}`, alert: g.items.some((w) => w.severity === 'Danger') }))]
            .map((c) => (
              <button key={c.key} type="button" className={`ems-chip${active === c.key ? ' ems-chip-active' : ''}`} aria-pressed={active === c.key} onClick={() => setFilter(c.key)}>
                {c.key !== 'all' && <span aria-hidden className="ems-chip-icon">{GROUP_ICON[c.key] ?? GROUP_ICON.Other}</span>}
                {c.text}
                {c.alert && <span className="ems-chip-dot" aria-hidden />}
              </button>
            ))}
        </div>
      )}
      {widgets.length > 0 && (
        <Row gutter={[20, 20]}>
          <Col xs={24} xl={17} xxl={18}>
            <Space direction="vertical" size={24} style={{ width: '100%' }}>
              {shown.map((g, gi) => {
                const icon = GROUP_ICON[g.key] ?? GROUP_ICON.Other;
                const plain = g.items.filter((w) => !hasChart(w));
                const charts = g.items.filter(hasChart);
                return (
                  <section key={g.key} aria-label={d.groups[g.key] ?? g.key} className="ems-rise" style={{ animationDelay: `${Math.min(gi, 6) * 40}ms` }}>
                    <h2 className="ems-section-title">
                      <span className="ems-icon-chip" aria-hidden>{icon}</span>
                      <span>{d.groups[g.key] ?? g.key}</span>
                      <span className="ems-section-count" aria-hidden>{g.items.length}</span>
                    </h2>
                    {/* Thứ tự trong nhóm giữ theo mức độ (nguy cấp trước) cho cả ô số và ô biểu đồ. */}
                    {plain.length > 0 && (
                      <div className="ems-tile-grid">
                        {plain.map((w) => <WidgetTile key={w.key} w={w} icon={icon} />)}
                      </div>
                    )}
                    {charts.length > 0 && (
                      <div className="ems-chart-grid" style={{ marginTop: plain.length > 0 ? 12 : 0 }}>
                        {charts.map((w) => <WidgetTile key={w.key} w={w} icon={icon} />)}
                      </div>
                    )}
                  </section>
                );
              })}
            </Space>
          </Col>
          {/* Cột phải giãn hết chiều cao hàng để khung "Cần xử lý" đứng yên khi cuộn (position: sticky). */}
          <Col xs={24} xl={7} xxl={6} style={{ alignSelf: 'stretch' }}>
            <div className="ems-side-sticky">
              <PriorityPanel widgets={widgets} />
            </div>
          </Col>
        </Row>
      )}
    </Space>
  );
}
