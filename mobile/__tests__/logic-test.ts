import { dateToVnText, vnTextToDate } from '@/components/DateTimeField';
import { normalizeServerUrl } from '@/api/client';
import { ApiError, errorMessage } from '@/api/problem';
import { isValidSession } from '@/auth/session';
import { describePunch } from '@/components/PunchCard';
import { eligibilityMessage } from '@/app/equipment';
import { leaveRange } from '@/app/leave';
import { addDays, formatDate, formatDateTime, formatRelative, isTime, parseVnDate, todayVn, vnDateTime } from '@/lib/dates';
import { buildPunchRequest } from '@/lib/punch';

describe('ngày giờ theo Asia/Ho_Chi_Minh (NFR-TIME-001)', () => {
  it('hiển thị UTC theo giờ Việt Nam, qua mốc nửa đêm', () => {
    expect(formatDateTime('2026-11-14T17:30:00Z')).toBe('15/11/2026 00:30');
    expect(todayVn(new Date('2026-11-14T16:59:00Z'))).toBe('2026-11-14');
    expect(todayVn(new Date('2026-11-14T17:00:00Z'))).toBe('2026-11-15');
    expect(formatDate('2026-02-28')).toBe('28/02/2026');
  });

  it('đọc ngày dd/mm/yyyy, từ chối ngày không tồn tại; giờ HH:mm', () => {
    expect(parseVnDate('5/1/2026')).toBe('2026-01-05');
    expect(parseVnDate('29/02/2026')).toBeNull();
    expect(parseVnDate('2026-01-05')).toBeNull();
    expect(isTime('07:30')).toBe(true);
    expect(isTime('24:00')).toBe(false);
    expect(addDays('2026-12-31', 1)).toBe('2027-01-01');
    expect(vnDateTime('2026-11-20', '08:00')).toBe('2026-11-20T08:00:00+07:00');
  });

  it('khoảng nghỉ phép [đầu ngày bắt đầu, đầu ngày sau ngày kết thúc)', () => {
    expect(leaveRange('20/11/2026', '21/11/2026')).toEqual({ startAt: '2026-11-20T00:00:00+07:00', endAt: '2026-11-22T00:00:00+07:00' });
    expect(leaveRange('21/11/2026', '20/11/2026')).toBeNull();
  });

  it('thời gian tương đối của thông báo: phút / giờ / ngày, quá 7 ngày thì ngày giờ đầy đủ', () => {
    const now = new Date('2026-11-22T03:00:00Z');
    const ago = (m: number) => new Date(now.getTime() - m * 60_000).toISOString();
    expect(formatRelative(ago(0), now)).toBe('Vừa xong');
    expect(formatRelative(ago(5), now)).toBe('5 phút trước');
    expect(formatRelative(ago(120), now)).toBe('2 giờ trước');
    expect(formatRelative(ago(3 * 24 * 60), now)).toBe('3 ngày trước');
    expect(formatRelative(ago(8 * 24 * 60), now)).toBe('14/11/2026 10:00');
  });
});

describe('lượt chấm công GPS (KT-05)', () => {
  it('làm tròn toạ độ 6 chữ số, độ chính xác mét, giữ cờ vị trí giả', () => {
    const r = buildPunchRequest({ latitude: 16.46751239, longitude: 107.59064561, accuracy: 12.6, mocked: true, problem: null }, 'id-1',
      new Date('2026-11-14T01:00:00Z'), 'android');
    expect(r).toEqual({ clientEventId: 'id-1', clientTime: '2026-11-14T01:00:00.000Z', latitude: 16.467512, longitude: 107.590646, accuracyMeters: 13,
      isMocked: true, deviceInfo: 'android' });
  });

  it('không có vị trí vẫn gửi (máy chủ đánh dấu chờ duyệt, không chặn)', () => {
    const r = buildPunchRequest({ latitude: null, longitude: null, accuracy: null, mocked: false, problem: 'denied' }, 'id-2', new Date(), null);
    expect([r.latitude, r.longitude, r.accuracyMeters]).toEqual([null, null, null]);
  });

  const result = (status: string, reviewReason: string | null) => ({
    punch: { occurredAt: '2026-11-14T00:05:00Z', status, reviewReason }, geofenceName: 'Cơ sở chính', employeeCode: 'NV1', employeeName: 'A',
  }) as never;

  it('thông điệp kết quả: nhận ngay / chờ duyệt kèm lý do', () => {
    expect(describePunch(result('Accepted', null), null)).toEqual({ text: 'Đã chấm công lúc 07:05 tại Cơ sở chính.', tone: 'success' });
    const pending = describePunch(result('Pending_Review', 'Outside_Zone'), 'denied');
    expect(pending.tone).toBe('warning');
    expect(pending.text).toContain('chưa cho phép dùng vị trí');
    expect(pending.text).toContain('ngoài vùng chấm công');
  });
});

describe('lỗi và phiên', () => {
  it('ưu tiên lỗi trường, 403 không chi tiết → câu chung', () => {
    expect(errorMessage(new ApiError(400, { title: 'Sai', fieldErrors: { note: ['Nhập lý do loại lượt chấm.'] } }))).toBe('Nhập lý do loại lượt chấm.');
    expect(errorMessage(new ApiError(403, { title: 'Forbidden' }))).toBe('Bạn không có quyền thực hiện thao tác này.');
    expect(errorMessage(new TypeError('Network request failed'))).toContain('Không kết nối được máy chủ');
  });

  it('409 chưa đủ điều kiện dùng thiết bị → liệt kê lý do', () => {
    const error = new ApiError(409, { title: 'Không đủ điều kiện', eligibility: { reasons: [{ message: 'Giấy kiểm định hết hạn' }] } });
    expect(eligibilityMessage(error)).toBe('Thiết bị chưa đủ điều kiện sử dụng: Giấy kiểm định hết hạn');
  });

  it('địa chỉ máy chủ và hạn phiên', () => {
    expect(normalizeServerUrl(' 192.168.1.10:5080/ ')).toBe('http://192.168.1.10:5080');
    expect(normalizeServerUrl('https://ems.vn')).toBe('https://ems.vn');
    expect(isValidSession({ accessToken: 't', expiresAt: '2026-11-14T00:00:00Z' }, Date.parse('2026-11-13T23:00:00Z'))).toBe(true);
    expect(isValidSession({ accessToken: 't', expiresAt: '2026-11-14T00:00:00Z' }, Date.parse('2026-11-14T01:00:00Z'))).toBe(false);
  });
});

describe('mở tệp văn bản', () => {
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const { downloadErrorMessage, formatSize, safeFileName } = require('@/lib/documents') as typeof import('@/lib/documents');

  it('tên tệp an toàn giữ đuôi, dung lượng dễ đọc', () => {
    expect(safeFileName('Quyết định: 05/QĐ-KCC.pdf')).toBe('Quyết định_ 05_QĐ-KCC.pdf');
    expect(safeFileName('   ')).toBe('tep');
    expect(formatSize(512)).toBe('512 B');
    expect(formatSize(12_500)).toBe('12 KB');
    expect(formatSize(3_565_158)).toBe('3,4 MB');
  });

  it('lỗi tải theo mã HTTP', () => {
    expect(downloadErrorMessage(new Error('UnableToDownload: server responded 403'))).toBe('Bạn không có quyền thực hiện thao tác này.');
    expect(downloadErrorMessage(new Error('UnableToDownload: 404'))).toBe('Không tìm thấy tệp văn bản trên máy chủ.');
    expect(downloadErrorMessage(new Error('timeout'))).toContain('Không kết nối được máy chủ');
  });
});

describe('ô chọn ngày (DateField) – chuyển dd/mm/yyyy ↔ ngày', () => {
  it('đọc đúng ngày hợp lệ, từ chối ngày không tồn tại hoặc sai định dạng', () => {
    const d = vnTextToDate('29/02/2028');
    expect(d && dateToVnText(d)).toBe('29/02/2028');
    expect(vnTextToDate('30/02/2027')).toBeNull();
    expect(vnTextToDate('2027-02-01')).toBeNull();
    expect(dateToVnText(new Date(2026, 0, 5))).toBe('05/01/2026');
  });
});
