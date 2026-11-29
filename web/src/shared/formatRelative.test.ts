import { describe, expect, it } from 'vitest';
import { formatDateTime, formatRelative } from './dates';

describe('formatRelative (danh sách thông báo)', () => {
  const now = new Date('2026-11-22T10:00:00+07:00');
  const ago = (minutes: number) => new Date(now.getTime() - minutes * 60_000).toISOString();

  it('vừa xong / phút / giờ / ngày, quá 7 ngày thì ngày giờ đầy đủ', () => {
    expect(formatRelative(ago(0), now)).toBe('Vừa xong');
    expect(formatRelative(ago(5), now)).toBe('5 phút trước');
    expect(formatRelative(ago(59), now)).toBe('59 phút trước');
    expect(formatRelative(ago(60), now)).toBe('1 giờ trước');
    expect(formatRelative(ago(23 * 60 + 59), now)).toBe('23 giờ trước');
    expect(formatRelative(ago(24 * 60), now)).toBe('1 ngày trước');
    expect(formatRelative(ago(6 * 24 * 60), now)).toBe('6 ngày trước');
    expect(formatRelative(ago(7 * 24 * 60), now)).toBe(formatDateTime(ago(7 * 24 * 60)));
    expect(formatRelative(null, now)).toBe('');
  });
});
