import { Button, DatePicker, Space, Table, TimePicker, Typography } from 'antd';
import type { Dayjs } from 'dayjs';
import { vi } from '@/i18n/vi';
import { dayjs } from '@/shared/dates';

/**
 * Lịch làm việc của chính sách SLA (FR-CASE-004) nhập bằng bảng ngày/khung giờ + ngày nghỉ thay cho JSON thô (ui-gaps 2026-11-22).
 * Giá trị vẫn là chuỗi JSON máy chủ đọc (SlaCalendar.Parse): {"days":{"Monday":[["08:00","17:00"]],…},"holidays":["2026-01-01"]}.
 */
export const DAYS = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'] as const;
type Day = (typeof DAYS)[number];
type Window = [string, string];
export interface SlaCalendar {
  days: Partial<Record<Day, Window[]>>;
  holidays: string[];
}

export const DEFAULT_SLA_CALENDAR: SlaCalendar = {
  days: Object.fromEntries(DAYS.map((d) => [d, d === 'Saturday' || d === 'Sunday' ? [] : [['07:30', '11:30'], ['13:00', '17:00']]])) as SlaCalendar['days'],
  holidays: [],
};

export function parseSlaCalendar(raw: string | null | undefined): SlaCalendar | null {
  if (!raw) return null;
  try {
    const parsed = JSON.parse(raw) as Partial<SlaCalendar>;
    if (!parsed || typeof parsed.days !== 'object') return null;
    return { days: parsed.days ?? {}, holidays: parsed.holidays ?? [] };
  } catch {
    return null;
  }
}

export const serializeSlaCalendar = (c: SlaCalendar) =>
  JSON.stringify({ days: Object.fromEntries(DAYS.map((d) => [d, c.days[d] ?? []])), holidays: [...c.holidays].sort() });

/** Kiểm tra giống máy chủ: giờ cuối sau giờ đầu, không chồng lấn, có ít nhất một khung giờ. Trả thông báo lỗi hoặc null. */
export function validateSlaCalendar(c: SlaCalendar | null): string | null {
  const t = vi.cs.calendarForm;
  if (!c) return t.invalid;
  let any = false;
  for (const d of DAYS) {
    const windows = [...(c.days[d] ?? [])].sort((a, b) => a[0].localeCompare(b[0]));
    for (let i = 0; i < windows.length; i++) {
      any = true;
      if (!windows[i][0] || !windows[i][1] || windows[i][1] <= windows[i][0]) return t.endAfterStart(t.days[d]);
      if (i > 0 && windows[i][0] < windows[i - 1][1]) return t.overlap(t.days[d]);
    }
  }
  return any ? null : t.noWindow;
}

/** Ô nhập cho Form.Item: value/onChange là chuỗi JSON. */
export function SlaCalendarField({ value, onChange }: { value?: string; onChange?: (v: string) => void }) {
  const t = vi.cs.calendarForm;
  const parsed = parseSlaCalendar(value);
  if (value && !parsed) {
    return (
      <Space direction="vertical">
        <Typography.Text type="danger">{t.invalid}</Typography.Text>
        <Button onClick={() => onChange?.(serializeSlaCalendar(DEFAULT_SLA_CALENDAR))}>{t.reset}</Button>
      </Space>
    );
  }
  const cal = parsed ?? DEFAULT_SLA_CALENDAR;
  const update = (next: SlaCalendar) => onChange?.(serializeSlaCalendar(next));
  const setWindows = (d: Day, windows: Window[]) => update({ ...cal, days: { ...cal.days, [d]: windows } });
  const toRange = (w: Window): [Dayjs, Dayjs] => [dayjs(w[0], 'HH:mm'), dayjs(w[1], 'HH:mm')];

  return (
    <Space direction="vertical" style={{ width: '100%' }}>
      <Table
        size="small"
        pagination={false}
        rowKey="day"
        dataSource={DAYS.map((day) => ({ day, windows: cal.days[day] ?? [] }))}
        columns={[
          { title: t.day, dataIndex: 'day', width: 110, render: (d: Day) => t.days[d] },
          {
            title: t.windows,
            render: (_, r) => (
              <Space wrap>
                {r.windows.length === 0 && <Typography.Text type="secondary">{t.dayOff}</Typography.Text>}
                {r.windows.map((w, i) => (
                  <Space.Compact key={i}>
                    <TimePicker.RangePicker
                      format="HH:mm"
                      minuteStep={5}
                      allowClear={false}
                      value={toRange(w)}
                      aria-label={`${t.days[r.day]} ${i + 1}`}
                      onChange={(range) => {
                        if (!range?.[0] || !range[1]) return;
                        const next = [...r.windows];
                        next[i] = [range[0].format('HH:mm'), range[1].format('HH:mm')];
                        setWindows(r.day, next);
                      }}
                    />
                    <Button danger onClick={() => setWindows(r.day, r.windows.filter((_, j) => j !== i))}>−</Button>
                  </Space.Compact>
                ))}
                <Button size="small" onClick={() => setWindows(r.day, [...r.windows, r.windows.length ? ['13:00', '17:00'] : ['07:30', '11:30']])}>
                  {t.addWindow}
                </Button>
              </Space>
            ),
          },
        ]}
      />
      <Space align="center" wrap>
        <Typography.Text>{t.holidays}:</Typography.Text>
        <DatePicker
          multiple
          format="DD/MM/YYYY"
          placeholder={t.holidaysPlaceholder}
          style={{ minWidth: 320 }}
          value={cal.holidays.map((h) => dayjs(h, 'YYYY-MM-DD'))}
          onChange={(dates: Dayjs[] | null) => update({ ...cal, holidays: (dates ?? []).map((d) => d.format('YYYY-MM-DD')) })}
        />
      </Space>
    </Space>
  );
}

/** Tóm tắt lịch để so sánh khi xung đột phiên bản: "Thứ Hai 07:30–11:30, 13:00–17:00; …; nghỉ lễ 2". */
export function summarizeSlaCalendar(raw: unknown): string {
  const c = parseSlaCalendar(typeof raw === 'string' ? raw : null);
  if (!c) return '—';
  const t = vi.cs.calendarForm;
  const days = DAYS.filter((d) => (c.days[d] ?? []).length).map((d) => `${t.days[d]} ${(c.days[d] ?? []).map((w) => `${w[0]}–${w[1]}`).join(', ')}`);
  return [...days, c.holidays.length ? `${t.holidays}: ${c.holidays.length}` : ''].filter(Boolean).join('; ');
}

/** Trạng thái hồ sơ được dừng SLA – chọn nhiều thay cho mảng JSON. */
export const PAUSABLE_STATUSES = ['Received', 'In_Progress', 'Waiting_Info', 'Pending_Approval', 'Resolved'] as const;
export const pauseStatesProps = {
  getValueProps: (v?: string) => {
    try {
      return { value: v ? (JSON.parse(v) as string[]) : [] };
    } catch {
      return { value: [] };
    }
  },
  normalize: (v: string[]) => JSON.stringify(v ?? []),
};
