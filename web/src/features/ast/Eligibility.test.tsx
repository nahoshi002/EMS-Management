import { screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { ApiError, toApiError } from '@/api/problem';
import { vi } from '@/i18n/vi';
import { renderWithProviders } from '@/test/render';
import { eligibilityOf, NotEligibleAlert, type EligibilityResult } from './Eligibility';

const blocked: EligibilityResult = {
  logId: 'l1',
  equipmentId: 'e1',
  bookingId: null,
  evaluatedAt: '2026-11-12T02:00:00+00:00',
  useFrom: '2026-11-13T01:00:00+00:00',
  useTo: '2026-11-13T03:00:00+00:00',
  result: 'Undetermined',
  isEligible: false,
  reasons: [
    {
      code: 'CERTIFICATE_MISSING',
      message: 'Chưa có giấy kiểm định còn hiệu lực cho khoảng sử dụng.',
      kind: 'Inspection',
      requirementId: 'r1',
      certificateId: null,
      from: null,
      to: null,
    },
  ],
};

describe('Điều kiện sử dụng thiết bị (SQ06, BR-EQC)', () => {
  it('đọc kết quả đánh giá từ 409 NotEligible (extension eligibility)', async () => {
    const response = new Response(JSON.stringify({ status: 409, title: 'Xung đột trạng thái', errorCode: 'AST_NOT_ELIGIBLE', eligibility: blocked }), {
      status: 409,
    });
    const error = await toApiError(response);
    expect(eligibilityOf(error)?.result).toBe('Undetermined');
    expect(eligibilityOf(new ApiError(409, { title: 'khác' }))).toBeNull();
  });

  it('"Chưa xác định" cũng hiện là bị chặn, kèm từng lý do', () => {
    renderWithProviders(<NotEligibleAlert result={blocked} />);
    expect(screen.getByText(vi.ast.notEligibleTitle)).toBeInTheDocument();
    expect(screen.getByText(vi.status.Undetermined)).toBeInTheDocument();
    expect(screen.getByText(blocked.reasons[0].message)).toBeInTheDocument();
  });
});
