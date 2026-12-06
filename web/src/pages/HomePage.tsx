import {
  AlertOutlined, AppstoreOutlined, CheckCircleOutlined, CustomerServiceOutlined, DollarOutlined, ExclamationCircleOutlined, FileTextOutlined,
  FundOutlined, ProjectOutlined, ReadOutlined, ReloadOutlined, RightOutlined, ScheduleOutlined, SettingOutlined, ShoppingCartOutlined,
  TeamOutlined, ToolOutlined, UserOutlined, WalletOutlined, WarningOutlined,
} from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Col, Empty, Row, Skeleton, Space, Tooltip, Typography, theme } from 'antd';
import type { ReactNode } from 'react';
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
// Biểu tượng nhận nhanh từng nhóm (giao diện 2026-12-06) – chỉ trang trí, tên nhóm luôn ghi bằng chữ.
const GROUP_ICON: Record<string, ReactNode> = {
  Me: <UserOutlined />, Workforce: <ScheduleOutlined />, HR: <TeamOutlined />, Payroll: <WalletOutlined />, Training: <ReadOutlined />,
  Equipment: <ToolOutlined />, Supply: <ShoppingCartOutlined />, Finance: <DollarOutlined />, Customer: <CustomerServiceOutlined />,
  Risk: <AlertOutlined />, Project: <ProjectOutlined />, Document: <FileTextOutlined />, Leadership: <FundOutlined />, System: <SettingOutlined />,
  Other: <AppstoreOutlined />,
};
// Một màu cho mọi thanh (đại lượng, không phải danh tính): chuỗi 1 của bộ màu chủ đề (đã kiểm tương phản nền sáng/tối).
const BAR = 'var(--ems-series-1)';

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

/** Màu trạng thái theo mức độ (dành riêng cho trạng thái – không dùng làm màu chuỗi). */
function useSeverityColor() {
  const { token } = theme.useToken();
  return (severity: string): { fg: string; bg: string } | null =>
    severity === 'Danger' ? { fg: token.colorError, bg: token.colorErrorBg }
    : severity === 'Warning' ? { fg: token.colorWarning, bg: token.colorWarningBg }
    : severity === 'Ok' ? { fg: token.colorSuccess, bg: token.colorSuccessBg }
    : null;
}

/** Mức độ: biểu tượng + chữ trong viên nhãn (không chỉ dựa vào màu). Info không gắn nhãn. */
function SeverityTag({ severity }: { severity: string }) {
  const colorOf = useSeverityColor();
  const c = colorOf(severity);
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
    <div style={{ marginTop: 10 }}>
      {points.map((p) => (
        <Tooltip key={p.label} title={`${pointLabel(p.label)}: ${p.value.toLocaleString(locale())}`}>
          <div style={{ display: 'grid', gridTemplateColumns: 'minmax(0, 1fr) 2fr 40px', gap: 8, alignItems: 'center', padding: '3px 0' }}>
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
    <div style={{ marginTop: 10 }} role="img" aria-label={`${title}: ${points.map((p) => `${pointLabel(p.label)} ${p.value}`).join(', ')}`}>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>{title}</Typography.Text>
      <div style={{ display: 'flex', alignItems: 'flex-end', gap: 2, height: 64, borderBottom: `1px solid ${token.colorBorderSecondary}`, marginTop: 4 }}>
        {points.map((p) => (
          <Tooltip key={p.label} title={`${pointLabel(p.label)}: ${p.value.toLocaleString(locale())}`}>
            <div style={{ flex: 1, height: '100%', display: 'flex', alignItems: 'flex-end', justifyContent: 'center' }}>
              <div style={{ width: '100%', maxWidth: 24, height: `${(p.value / max) * 100}%`, minHeight: p.value > 0 ? 2 : 0, background: BAR, borderRadius: '4px 4px 0 0' }} />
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
    <div style={{ marginTop: 10 }}>
      <div style={{ height: 8, background: token.colorFillSecondary, borderRadius: 4 }}>
        <div style={{ width: `${ratio * 100}%`, height: 8, background: color, borderRadius: 4, transition: 'width .4s ease' }} />
      </div>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>{`${Math.round((value / total) * 100)}% · ${d.outOf(formatAmount(total, null))}`}</Typography.Text>
    </div>
  );
}

function WidgetTile({ w, icon, accent }: { w: Widget; icon: ReactNode; accent: boolean }) {
  const navigate = useNavigate();
  const colorOf = useSeverityColor();
  const label = d.widgets[w.key] ?? w.key;
  const series = w.series ?? [];
  const byMonth = series.length > 0 && series.every((p) => /^\d{4}-\d{2}$/.test(p.label));
  // Biểu đồ theo tháng toàn 0 thì ẩn (không vẽ khung trống).
  const monthly = byMonth && series.some((p) => p.value > 0);
  const monthlyEmpty = byMonth && !monthly;
  const isMeter = w.key === 'FIN.Budget_Used' && w.total;
  const { token } = theme.useToken();
  // Vạch trên cùng chỉ cho ô cần chú ý / cần xử lý (kèm nhãn chữ SeverityTag – không chỉ dựa vào màu); ô ổn và ô thông tin không có vạch.
  const tileAccent = w.severity === 'Danger' || w.severity === 'Warning' ? colorOf(w.severity)?.fg ?? 'transparent' : 'transparent';
  return (
    <Card size="small" hoverable={!!w.link} onClick={() => w.link && navigate(w.link)} data-widget={w.key}
      className="ems-tile" style={{ height: '100%', ['--ems-tile-accent' as string]: tileAccent }}
      styles={{ body: { padding: 16 } }}
      role={w.link ? 'link' : undefined} aria-label={`${label}: ${formatValue(w)}`}>
      <div style={{ display: 'flex', alignItems: 'flex-start', gap: 10 }}>
        <span className={accent ? 'ems-icon-chip ems-accent' : 'ems-icon-chip'} aria-hidden>{icon}</span>
        <Typography.Text type="secondary" style={{ flex: 1, minWidth: 0, lineHeight: 1.35, paddingTop: 5 }}>{label}</Typography.Text>
        {w.link && <RightOutlined style={{ color: token.colorTextQuaternary, fontSize: 12, marginTop: 8 }} aria-hidden />}
      </div>
      <div style={{ marginTop: 10 }}>
        <Space align="baseline" wrap size={6}>
          <span className="ems-tile-value">{formatValue(w)}</span>
          {!isMeter && !!w.total && w.key !== 'CRM.Satisfaction_30d' && (
            <Typography.Text type="secondary">{d.outOf(w.total.toLocaleString(locale()))}</Typography.Text>
          )}
        </Space>
        <div style={{ minHeight: 4 }}><SeverityTag severity={w.severity} /></div>
        {isMeter && <Meter value={w.value ?? 0} total={w.total!} severity={w.severity} />}
        {monthly && <MonthColumns points={series} title={d.hiresTitle} />}
        {!monthly && !monthlyEmpty && series.length > 0 && <MeterList points={series} />}
      </div>
    </Card>
  );
}

/** Băng chào: lời chào theo buổi, ngày hôm nay, số ô cần xử lý (giao diện 2026-12-06). */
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

/** Trang chủ = trang tổng quan theo quyền (chốt 2026-11-14). */
export function HomePage() {
  const { me } = useAuth();
  const q = useQuery({ queryKey: ['dashboard'], queryFn: () => unwrap(api.GET('/api/v1/Me/Dashboard')) });
  const widgets = q.data?.widgets ?? [];
  // Trong nhóm: ô cần xử lý ngay, cần chú ý lên trước; còn lại giữ thứ tự máy chủ (theo phân hệ).
  const rank = (w: Widget) => ({ Danger: 0, Warning: 1 } as Record<string, number>)[w.severity] ?? 2;
  const sorted = [...widgets].sort((a, b) => rank(a) - rank(b));
  const groups = GROUP_ORDER.map((g) => ({ key: g, items: sorted.filter((w) => w.group === g) }))
    .concat([{ key: 'Other', items: sorted.filter((w) => !GROUP_ORDER.includes(w.group)) }])
    .filter((g) => g.items.length > 0);

  return (
    <Space direction="vertical" size={24} style={{ width: '100%' }}>
      <Hero name={me?.loginName ?? ''} widgets={q.data ? widgets : null} generatedAt={q.data?.generatedAt} loading={q.isFetching} onReload={() => void q.refetch()} />
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {q.data && q.data.failedModules.length > 0 && <Alert type="warning" showIcon message={d.failed(q.data.failedModules.join(', '))} />}
      {q.isLoading && (
        <Row gutter={[16, 16]}>
          {Array.from({ length: 6 }, (_, i) => (
            <Col key={i} xs={24} sm={12} lg={8} xxl={6}><Card size="small"><Skeleton active paragraph={{ rows: 2 }} /></Card></Col>
          ))}
        </Row>
      )}
      {q.data && widgets.length === 0 && <Card><Empty description={d.empty} /></Card>}
      {groups.map((g, gi) => (
        <section key={g.key} aria-label={d.groups[g.key] ?? g.key} className="ems-rise" style={{ animationDelay: `${Math.min(gi, 6) * 40}ms` }}>
          <h2 className="ems-section-title">
            <span>{d.groups[g.key] ?? g.key}</span>
            <span className="ems-section-count" aria-hidden>{g.items.length}</span>
          </h2>
          <Row gutter={[16, 16]}>
            {g.items.map((w) => (
              <Col key={w.key} xs={24} sm={12} lg={8} xxl={6}>
                <WidgetTile w={w} icon={GROUP_ICON[g.key] ?? GROUP_ICON.Other} accent={gi % 2 === 1} />
              </Col>
            ))}
          </Row>
        </section>
      ))}
    </Space>
  );
}
