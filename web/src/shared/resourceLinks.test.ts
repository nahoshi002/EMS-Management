import { describe, expect, it } from 'vitest';
import { resourceHref } from './resourceLinks';

describe('liên kết hồ sơ nguồn từ hộp việc duyệt / thông báo', () => {
  it('TIME/PAY mở đúng màn hình', () => {
    expect(resourceHref('Leave_Request', 'a')).toBe('/time/leaves?open=a');
    expect(resourceHref('Leave_Request_Cancellation', 'b')).toBe('/time/leaves?open=b');
    expect(resourceHref('Attendance', 'c')).toBe('/time/attendance?open=c');
    expect(resourceHref('Payroll_Period', 'd')).toBe('/pay/periods?open=d');
    expect(resourceHref('Salary_Policy', 'e')).toBe('/pay/policies?open=e');
  });

  it('FIN/PUR/INV mở đúng màn hình', () => {
    expect(resourceHref('Purchase_Order', 'p')).toBe('/pur/orders?open=p');
    expect(resourceHref('Finance_Request', 'f')).toBe('/fin/requests?open=f');
    expect(resourceHref('Stock_Count', 's')).toBe('/inv/counts?open=s');
  });

  it('hợp đồng/quyết định mở hồ sơ nhân viên theo tham số riêng', () => {
    expect(resourceHref('Employee_Contract', 'x')).toBe('/hr/employees?contract=x');
    expect(resourceHref('Employee_Decision', 'y')).toBe('/hr/employees?decision=y');
  });

  it('loại chưa có màn hình → không có liên kết', () => {
    expect(resourceHref('Payroll_Adjustment', 'z')).toBeNull();
    expect(resourceHref('Risk_Review', 'z')).toBeNull();
  });
});