import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { BarList, GroupedColumns, RateMeter } from './charts';

describe('biểu đồ báo cáo (ui-gaps 2026-11-22)', () => {
  it('BarList xếp hạng giảm dần, gộp phần quá giới hạn vào "Khác", nhãn đọc được toàn bộ số', () => {
    const items = Array.from({ length: 12 }, (_, i) => ({ key: `k${i}`, label: `Nhóm ${i}`, value: i + 1 }));
    render(<BarList items={items} />);
    const img = screen.getByRole('img');
    expect(img.getAttribute('aria-label')).toMatch(/^Nhóm 11: 12; Nhóm 10: 11/);
    expect(screen.getByText('Khác (2 nhóm)')).toBeTruthy();
    expect(img.getAttribute('aria-label')?.endsWith('Khác (2 nhóm): 3')).toBe(true); // 1 + 2 gộp vào Khác
    expect(screen.queryByText('Nhóm 0')).toBeNull();
  });

  it('BarList không xếp hạng giữ thứ tự (phễu) và báo không có số liệu khi toàn 0', () => {
    const { rerender } = render(<BarList sort={false} items={[{ key: 'a', label: 'Đăng ký', value: 10 }, { key: 'b', label: 'Đạt', value: 4 }]} />);
    expect(screen.getByRole('img').getAttribute('aria-label')).toBe('Đăng ký: 10; Đạt: 4');
    rerender(<BarList items={[{ key: 'a', label: 'A', value: 0 }]} />);
    expect(screen.getByText('Chưa có số liệu trong kỳ')).toBeTruthy();
  });

  it('RateMeter: tổng 0 → "—"; dưới ngưỡng → cảnh báo "thấp" bằng chữ', () => {
    const { rerender } = render(<RateMeter label="Đúng hạn" part={0} total={0} />);
    expect(screen.getByRole('img').getAttribute('aria-label')).toBe('Đúng hạn: —');
    rerender(<RateMeter label="Đúng hạn" part={64} total={100} warnBelow={0.9} />);
    expect(screen.getByText(/64\/100 · 64%/)).toBeTruthy();
    expect(screen.getByText('thấp')).toBeTruthy();
  });

  it('GroupedColumns hai chuỗi có chú giải và mô tả đủ số của từng tháng', () => {
    render(<GroupedColumns categories={['10/2026', '11/2026']} series={[{ name: 'Thu', values: [5, 0] }, { name: 'Chi', values: [3, 7] }]} />);
    expect(screen.getByText('Thu')).toBeTruthy();
    expect(screen.getByText('Chi')).toBeTruthy();
    expect(screen.getByRole('img').getAttribute('aria-label')).toBe('10/2026: Thu 5, Chi 3; 11/2026: Thu 0, Chi 7');
  });
});
