import { CheckCircleOutlined, ExclamationCircleOutlined, ReloadOutlined, RightOutlined, WarningOutlined } from '@ant-design/icons';
import { useQuery } from '@tanstack/react-query';
import { Alert, Button, Card, Col, Empty, Row, Space, Spin, Tooltip, Typography, theme } from 'antd';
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
// Một màu cho mọi thanh (đại lượng, không phải danh tính) – đã kiểm tra tương phản với nền trắng.
const BAR = 'var(--ems-primary)'; // theo màu chính của theme đang dùng (nền tối 2026-12-06)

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

/** Mức độ: biểu tượng + chữ (không chỉ dựa vào màu). Info không gắn nhãn. */
function SeverityTag({ severity }: { severity: string }) {
  const { token } = theme.useToken();
  if (severity === 'Info') return null;
  const [icon, color] =
    severity === 'Danger' ? [<ExclamationCircleOutlined key="i" />, token.colorError]
    : severity === 'Warning' ? [<WarningOutlined key="i" />, token.colorWarning]
    : [<CheckCircleOutlined key="i" />, token.colorSuccess];
  return (
    <Typography.Text style={{ fontSize: 12 }} type="secondary">
      <span style={{ color, marginRight: 4 }}>{icon}</span>
      {d.severity[severity] ?? severity}
    </Typography.Text>
  );
}

/** Danh sách thanh ngang (một màu): tên – thanh – số, các thanh chung mốc 0. */
function MeterList({ points }: { points: Point[] }) {
  const { token } = theme.useToken();
  const max = Math.max(1, ...points.map((p) => p.value));
  return (
    <div style={{ marginTop: 8 }}>
      {points.map((p) => (
        <Tooltip key={p.label} title={`${pointLabel(p.label)}: ${p.value.toLocaleString(locale())}`}>
          <div style={{ display: 'grid', gridTemplateColumns: 'minmax(0, 1fr) 2fr 40px', gap: 8, alignItems: 'center', padding: '2px 0' }}>
            <Typography.Text type="secondary" ellipsis style={{ fontSize: 12 }}>{pointLabel(p.label)}</Typography.Text>
            <div style={{ height: 8, background: token.colorFillSecondary, borderRadius: 4 }}>
              <div style={{ width: `${(p.value / max) * 100}%`, minWidth: p.value > 0 ? 4 : 0, height: 8, background: BAR, borderRadius: 4 }} />
            </div>
            <Typography.Text style={{ fontSize: 12, textAlign: 'right', fontVariantNumeric: 'tabular-nums' }}>{p.value.toLocaleString(locale())}</Typography.Text>
          </div>
        </Tooltip>
      ))}
    </div>
  );
}

/** Cột theo tháng (một màu, mốc 0 chung, đầu cột bo 4px); rê chuột xem số. */
function MonthColumns({ points, title }: { points: Point[]; title: string }) {
  const { token } = theme.useToken();
  const max = Math.max(1, ...points.map((p) => p.value));
  return (
    <div style={{ marginTop: 8 }} role="img" aria-label={`${title}: ${points.map((p) => `${pointLabel(p.label)} ${p.value}`).join(', ')}`}>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>{title}</Typography.Text>
      <div style={{ display: 'flex', alignItems: 'flex-end', gap: 2, height: 56, borderBottom: `1px solid ${token.colorBorderSecondary}` }}>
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
    <div style={{ marginTop: 8 }}>
      <div style={{ height: 8, background: token.colorFillSecondary, borderRadius: 4 }}>
        <div style={{ width: `${ratio * 100}%`, height: 8, background: color, borderRadius: 4 }} />
      </div>
      <Typography.Text type="secondary" style={{ fontSize: 12 }}>{`${Math.round((value / total) * 100)}% · ${d.outOf(formatAmount(total, null))}`}</Typography.Text>
    </div>
  );
}

function WidgetTile({ w }: { w: Widget }) {
  const navigate = useNavigate();
  const label = d.widgets[w.key] ?? w.key;
  const series = w.series ?? [];
  const byMonth = series.length > 0 && series.every((p) => /^\d{4}-\d{2}$/.test(p.label));
  // Biểu đồ theo tháng toàn 0 thì ẩn (không vẽ khung trống).
  const monthly = byMonth && series.some((p) => p.value > 0);
  const monthlyEmpty = byMonth && !monthly;
  const isMeter = w.key === 'FIN.Budget_Used' && w.total;
  const { token } = theme.useToken();
  // Viền trái theo mức độ (kèm nhãn chữ SeverityTag – không chỉ dựa vào màu); ô thông tin giữ viền trung tính.
  const accent = w.severity === 'Danger' ? token.colorError : w.severity === 'Warning' ? token.colorWarning : w.severity === 'Ok' ? token.colorSuccess : token.colorBorderSecondary;
  return (
    <Card size="small" hoverable={!!w.link} onClick={() => w.link && navigate(w.link)} data-widget={w.key}
      style={{ height: '100%', borderLeft: `3px solid ${accent}` }}
      role={w.link ? 'link' : undefined} aria-label={`${label}: ${formatValue(w)}`}>
      <Space direction="vertical" size={0} style={{ width: '100%' }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8 }}>
          <Typography.Text type="secondary">{label}</Typography.Text>
          {w.link && <RightOutlined style={{ color: token.colorTextQuaternary, fontSize: 12, marginTop: 4 }} aria-hidden />}
        </div>
        <Space align="baseline" wrap>
          <Typography.Text strong style={{ fontSize: 28, lineHeight: 1.3, fontVariantNumeric: 'tabular-nums' }}>{formatValue(w)}</Typography.Text>
          {!isMeter && !!w.total && w.key !== 'CRM.Satisfaction_30d' && (
            <Typography.Text type="secondary">{d.outOf(w.total.toLocaleString(locale()))}</Typography.Text>
          )}
        </Space>
        <SeverityTag severity={w.severity} />
        {isMeter && <Meter value={w.value ?? 0} total={w.total!} severity={w.severity} />}
        {monthly && <MonthColumns points={series} title={d.hiresTitle} />}
        {!monthly && !monthlyEmpty && series.length > 0 && <MeterList points={series} />}
      </Space>
    </Card>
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
    <Space direction="vertical" size="large" style={{ width: '100%' }}>
      <Card styles={{ body: { padding: '16px 24px' } }}>
        <Space style={{ width: '100%', justifyContent: 'space-between' }} wrap>
          <div>
            <Typography.Title level={3} style={{ marginTop: 0, marginBottom: 4 }}>{tx.home.welcome(me?.loginName ?? '')}</Typography.Title>
            <Typography.Text type="secondary">{d.scopeHint}</Typography.Text>
          </div>
          <Space>
            {q.data && <Typography.Text type="secondary">{d.updatedAt(formatDateTime(q.data.generatedAt))}</Typography.Text>}
            <Button icon={<ReloadOutlined />} loading={q.isFetching} onClick={() => q.refetch()}>{d.reload}</Button>
          </Space>
        </Space>
      </Card>
      {q.error && <Alert type="error" showIcon message={errorMessage(q.error)} />}
      {q.data && q.data.failedModules.length > 0 && <Alert type="warning" showIcon message={d.failed(q.data.failedModules.join(', '))} />}
      {q.isLoading && <Spin size="large" style={{ display: 'block', marginTop: 48 }} />}
      {q.data && widgets.length === 0 && <Empty description={d.empty} />}
      {groups.map((g) => (
        <section key={g.key} aria-label={d.groups[g.key] ?? g.key}>
          <Typography.Title level={5} style={{ marginTop: 0, marginBottom: 12, color: 'var(--ems-text-heading)' }}>{d.groups[g.key] ?? g.key}</Typography.Title>
          <Row gutter={[16, 16]}>
            {g.items.map((w) => (
              <Col key={w.key} xs={24} sm={12} lg={8} xxl={6}>
                <WidgetTile w={w} />
              </Col>
            ))}
          </Row>
        </section>
      ))}
    </Space>
  );
}
