import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { vi } from '@/i18n/vi';
import { StatusTag, statusOptions } from './StatusTag';

describe('StatusTag (ui-gaps nhãn trạng thái)', () => {
  it('nháp đang chờ duyệt (pendingApproval) hiện "Chờ duyệt"; nháp chưa trình vẫn "Nháp"', () => {
    render(<><StatusTag status="Draft" pending /><StatusTag status="Draft" /><StatusTag status="Approved" pending /></>);
    expect(screen.getByText('Chờ duyệt')).toBeTruthy();
    expect(screen.getByText('Nháp')).toBeTruthy();
    expect(screen.getByText('Đã duyệt')).toBeTruthy(); // cờ chỉ áp cho Nháp
  });

  it('nhãn theo ngữ cảnh ghi đè nhãn chung', () => {
    render(<><StatusTag status="Returned" labels={vi.shared.assignmentStatus} /><StatusTag status="Paid" labels={vi.shared.receiptStatus} /></>);
    expect(screen.getByText('Đã thu hồi')).toBeTruthy();
    expect(screen.getByText('Đã thu đủ')).toBeTruthy();
    expect(statusOptions(['Failed'], vi.shared.probationStatus)).toEqual([{ value: 'Failed', label: 'Không đạt' }]);
  });

  it('mã ma trận năng lực có nhãn tiếng Việt', () => {
    render(<><StatusTag status="Met" /><StatusTag status="Not_Verified" /><StatusTag status="Missing" /></>);
    for (const t of ['Đạt yêu cầu', 'Chưa xác minh', 'Còn thiếu']) expect(screen.getByText(t)).toBeTruthy();
  });
});
