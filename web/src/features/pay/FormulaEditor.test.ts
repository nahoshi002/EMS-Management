import { describe, expect, it } from 'vitest';
import { campaignVariables } from '@/features/eml/CampaignDrawer';
import { DEFAULT_SLA_CALENDAR, findSlaCalendarProblem, parseSlaCalendar, serializeSlaCalendar, validateSlaCalendar } from '@/features/case/SlaCalendarField';
import { fromFormulaValues, itemsToRecord, toFormulaValues } from './FormulaEditor';

/** ui-gaps 2026-11-22: form thay ô JSON phải sinh đúng JSON máy chủ đang đọc (không đổi API). */
describe('công thức lương ↔ form', () => {
  const stored = JSON.stringify({
    standardDays: 26, standardHoursPerDay: 8, baseSalaryByPosition: { BS: 12000000, DD: 8000000 }, paidLeaveTypes: ['Annual', 'Sick'],
    allowances: [{ code: 'TRUC', amount: 500000, positions: ['BS'], prorated: true }, { code: 'AN', amount: 730000, prorated: false }],
    overtimeMultiplier: 1.5, deductions: [{ code: 'BHXH', rate: 0.08, base: 'BaseSalary' }, { code: 'CD', rate: 0.01, base: 'Gross' }], anomalyChangeRatio: 0.2,
  });

  it('đọc rồi ghi lại giữ nguyên nội dung (tỷ lệ hiển thị theo %)', () => {
    const values = toFormulaValues(stored);
    expect(values.deductions[0]).toEqual({ code: 'BHXH', ratePercent: 8, base: 'BaseSalary' });
    expect(values.anomalyPercent).toBe(20);
    expect(values.baseSalaries).toEqual([{ position: 'BS', amount: 12000000 }, { position: 'DD', amount: 8000000 }]);
    expect(fromFormulaValues(values)).toEqual({
      ...JSON.parse(stored),
      allowances: [{ code: 'TRUC', amount: 500000, positions: ['BS'], prorated: true }, { code: 'AN', amount: 730000, prorated: false }],
    });
  });

  it('bỏ dòng bậc lương chưa nhập mã; khoản chạy thử thành bảng mã → tiền', () => {
    const v = toFormulaValues(stored);
    expect(fromFormulaValues({ ...v, baseSalaries: [...v.baseSalaries, { position: ' ', amount: 1 }] }).baseSalaryByPosition).toEqual({ BS: 12000000, DD: 8000000 });
    expect(itemsToRecord([{ code: 'THUONG', amount: 500000 }, { code: '', amount: 1 }])).toEqual({ THUONG: 500000 });
    expect(itemsToRecord([])).toBeNull();
  });
});

describe('lịch làm việc SLA ↔ form', () => {
  it('mặc định hợp lệ; ghi đủ 7 ngày theo dạng máy chủ đọc', () => {
    const json = serializeSlaCalendar(DEFAULT_SLA_CALENDAR);
    const parsed = JSON.parse(json);
    expect(Object.keys(parsed.days)).toEqual(['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday']);
    expect(parsed.days.Monday).toEqual([['07:30', '11:30'], ['13:00', '17:00']]);
    expect(validateSlaCalendar(parseSlaCalendar(json))).toBeNull();
  });

  it('chỉ ra đúng ngày và khung giờ gây lỗi (chỉ tô đỏ ô đó – lỗi UI 2026-11-22)', () => {
    const overlap = findSlaCalendarProblem({ days: { Monday: [['07:30', '11:30']], Tuesday: [['13:00', '17:00'], ['08:00', '14:00']] }, holidays: [] });
    expect(overlap).toMatchObject({ day: 'Tuesday', windows: [1, 0] }); // chỉ số gốc, không theo thứ tự đã sắp xếp
    expect(findSlaCalendarProblem({ days: { Friday: [['08:00', '12:00'], ['17:00', '13:00']] }, holidays: [] })).toMatchObject({ day: 'Friday', windows: [1] });
    expect(findSlaCalendarProblem({ days: {}, holidays: [] })?.day).toBeUndefined();
  });

  it('báo lỗi như máy chủ: chồng lấn, giờ cuối trước giờ đầu, không có khung giờ', () => {
    expect(validateSlaCalendar({ days: { Monday: [['08:00', '12:00'], ['11:00', '13:00']] }, holidays: [] })).toMatch(/chồng lấn/);
    expect(validateSlaCalendar({ days: { Monday: [['12:00', '08:00']] }, holidays: [] })).toMatch(/sau giờ bắt đầu/);
    expect(validateSlaCalendar({ days: {}, holidays: [] })).toMatch(/ít nhất một khung giờ/);
    expect(parseSlaCalendar('{"x":1')).toBeNull();
  });
});

describe('biến email', () => {
  it('lấy biến {{TenBien}} trong tiêu đề và nội dung, không trùng', () => {
    expect(campaignVariables('Chào {{HoTen}}', '<p>{{ HoTen }} – lịch {{Ngay_Kham}}; {{1sai}}</p>')).toEqual(['HoTen', 'Ngay_Kham']);
  });
});

describe('tóm tắt để so sánh khi xung đột phiên bản', () => {
  it('lịch SLA: ngày làm việc + khung giờ + số ngày nghỉ lễ', async () => {
    const { summarizeSlaCalendar } = await import('@/features/case/SlaCalendarField');
    const raw = JSON.stringify({ days: { Monday: [['07:30', '11:30']], Sunday: [] }, holidays: ['2026-09-02'] });
    expect(summarizeSlaCalendar(raw)).toBe('Thứ Hai 07:30–11:30; Ngày nghỉ lễ: 1');
    expect(summarizeSlaCalendar('x')).toBe('—');
  });

  it('công thức lương: thông số chính, bậc lương, phụ cấp, khấu trừ', async () => {
    const { summarizeFormula } = await import('./FormulaEditor');
    const s = summarizeFormula(toFormulaValues(JSON.stringify({ standardDays: 26, baseSalaryByPosition: { BS: 1000 }, deductions: [{ code: 'BHXH', rate: 0.08 }] })));
    expect(s).toContain('BS=1.000');
    expect(s).toContain('BHXH 8%');
  });
});
