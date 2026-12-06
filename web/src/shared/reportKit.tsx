import { Alert, DatePicker, Tooltip } from 'antd';
import type { Dayjs } from 'dayjs';
import type { ReactNode } from 'react';
import { errorMessage } from '@/api/problem';
import { tx } from '@/i18n';

/**
 * Khung trang báo cáo dùng chung (giao diện 2026-12-06). Mỗi báo cáo theo cùng thứ tự đọc:
 *   1. Đầu trang: biểu tượng + tên + câu "báo cáo trả lời câu hỏi gì", nút tải Excel/PDF/ký số bên phải.
 *   2. Thanh lọc (kỳ, đơn vị…).
 *   3. Thẻ chỉ số: con số chính; chỉ số cần xử lý mang màu trạng thái + biểu tượng + chữ (không chỉ dựa vào màu).
 *   4. "Cần xử lý trước": danh sách việc quá hạn / vượt ngưỡng – người có quyền hành động thấy ngay, không phải cuộn.
 *   5. "Phân tích": biểu đồ theo loại dữ liệu (xếp hạng → thanh ngang; tỉ lệ → thước; hai chuỗi theo nhóm → cột nhóm;
 *      kế hoạch/thực hiện → thanh chồng; phễu → thanh giữ thứ tự bước).
 *   6. "Số liệu chi tiết": bảng đầy đủ, cuối trang.
 * Kiểu ở global.css (.ems-report*).
 */
export function ReportShell({ icon, title, description, filters, actions, error, footer, children }: {
  icon: ReactNode;
  title: string;
  description?: string;
  filters?: ReactNode;
  actions?: ReactNode;
  error?: unknown;
  /** Cơ sở tính / thời điểm lập – dòng nhỏ cuối trang. */
  footer?: ReactNode;
  children?: ReactNode;
}) {
  return (
    <div className="ems-report">
      <header className="ems-report-head">
        <div className="ems-report-title">
          <span className="ems-icon-chip ems-report-icon" aria-hidden>{icon}</span>
          <div style={{ minWidth: 0 }}>
            <h2>{title}</h2>
            {description && <p>{description}</p>}
          </div>
        </div>
        {actions && <div className="ems-report-actions">{actions}</div>}
      </header>
      {filters && <div className="ems-report-filters">{filters}</div>}
      {!!error && <Alert type="error" showIcon message={errorMessage(error)} />}
      {children}
      {footer && <div className="ems-report-footer">{footer}</div>}
    </div>
  );
}

/** Nhóm nội dung có tiêu đề nhỏ (Cần xử lý trước / Phân tích / Số liệu chi tiết). */
export function ReportSection({ title, extra, children }: { title: string; extra?: ReactNode; children: ReactNode }) {
  return (
    <section className="ems-report-section" aria-label={title}>
      <div className="ems-report-section-head">
        <h3>{title}</h3>
        {extra}
      </div>
      {children}
    </section>
  );
}

export type KpiTone = 'default' | 'good' | 'warning' | 'danger' | 'accent';

export interface KpiItem {
  key?: string;
  label: string;
  value: ReactNode;
  icon?: ReactNode;
  /** warning / danger chỉ đặt khi chỉ số thật sự cần xử lý (vd > 0) – kèm chữ trạng thái. */
  tone?: KpiTone;
  hint?: ReactNode;
}

/** Hàng thẻ chỉ số: lưới tự giãn đều theo chiều rộng (không chừa ô trống khi số thẻ lẻ), xuống dòng khi hẹp. */
export function KpiGrid({ items }: { items: KpiItem[] }) {
  return (
    <div className="ems-kpi-grid">
      {items.map((k) => <Kpi key={k.key ?? k.label} {...k} />)}
    </div>
  );
}

const TONE_LABEL: Partial<Record<KpiTone, () => string>> = {
  warning: () => tx.reportKit.toneWarning,
  danger: () => tx.reportKit.toneDanger,
};

function Kpi({ label, value, icon, tone = 'default', hint }: KpiItem) {
  const status = TONE_LABEL[tone]?.();
  return (
    <div className={`ems-kpi ems-kpi-${tone}`} role="group" aria-label={`${label}: ${typeof value === 'string' || typeof value === 'number' ? value : ''}`}>
      <div className="ems-kpi-top">
        {icon && <span className={`ems-icon-chip ems-kpi-chip`} aria-hidden>{icon}</span>}
        <Tooltip title={label}><span className="ems-kpi-label">{label}</span></Tooltip>
      </div>
      <div className="ems-kpi-value">{value}</div>
      {(status || hint) && (
        <div className="ems-kpi-hint">
          {status && <span className="ems-kpi-status">{status}</span>}
          {hint}
        </div>
      )}
    </div>
  );
}

/** Chọn kỳ báo cáo (từ – đến) trên thanh lọc. */
export function PeriodFilter({ value, onChange, label = tx.reportKit.period }: { value: [Dayjs, Dayjs]; onChange: (v: [Dayjs, Dayjs]) => void; label?: string }) {
  return (
    <>
      <span className="ems-filter-label">{label}</span>
      <DatePicker.RangePicker format="DD/MM/YYYY" value={value} allowClear={false} onChange={(v) => v?.[0] && v[1] && onChange([v[0], v[1]])} />
    </>
  );
}

/** Chọn mức cảnh báo theo giá trị: > 0 thì mang tone, = 0 giữ trung tính. */
export const toneIf = (value: number | null | undefined, tone: KpiTone): KpiTone => ((value ?? 0) > 0 ? tone : 'default');
