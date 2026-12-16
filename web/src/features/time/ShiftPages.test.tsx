import { fireEvent, screen, waitFor } from '@testing-library/react';
import { describe, expect, it, vi as vitest } from 'vitest';
import { tx } from '@/i18n';

const STATE = vitest.hoisted(() => ({ requests: [] as string[] }));

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
vitest.hoisted(() => {
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    STATE.requests.push(`${input.method} ${url.pathname}${url.search}`);
    const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
    if (url.pathname === '/api/v1/Work_Schedule/Patterns') {
      return json([{ pattern: { id: 'p1', code: 'T2-T6', name: 'Hành chính', cycleLength: 7, status: 'Active' }, days: ['HC', 'HC', 'HC', 'HC', 'HC', null, null] }]);
    }
    if (url.pathname === '/api/v1/Work_Schedule') {
      return json([
        {
          schedule: { id: 's1', employeeId: 'e1', rotationPatternId: 'p1', effectiveFrom: '2026-12-01', effectiveTo: null, status: 'Active', rowVersion: 'AA==' },
          patternCode: 'T2-T6', patternName: 'Hành chính', employeeCode: 'NV01', employeeName: 'Nguyễn Văn A',
        },
        {
          schedule: { id: 's2', employeeId: 'e2', rotationPatternId: 'p1', effectiveFrom: '2026-11-01', effectiveTo: '2026-11-30', status: 'Ended', rowVersion: 'AA==' },
          patternCode: 'T2-T6', patternName: 'Hành chính', employeeCode: 'NV02', employeeName: 'Trần Thị B',
        },
      ]);
    }
    return json([]);
  }) as unknown as typeof fetch;
});

vitest.mock('@/auth/AuthContext', () => ({ useAuth: () => ({ can: () => true, me: { userId: 'u1' } }) }));
const { SchedulePage } = await import('./ShiftPages');
const { cellKey } = await import('./AttendanceGrid');
const { renderWithProviders } = await import('@/test/render');

describe('Lịch làm việc cố định và ca bổ sung (2026-12-11, TN-14)', { timeout: 15_000 }, () => {
  it('ô lưới: ngày chỉ có ca làm thêm mang ký hiệu LT; công nhập tay vẫn là NT', () => {
    const day = { origin: 'Calculated', status: 'Absent', overtimeOnly: true } as Parameters<typeof cellKey>[0];
    expect(cellKey(day)).toBe('Overtime_Only');
    expect(tx.time.grid.symbols.Overtime_Only).toBe('LT');
    expect(cellKey({ ...day, origin: 'Manual' })).toBe('Manual');
  });

  it('thẻ Lịch cố định: liệt kê lịch, chỉ lịch đang áp dụng có nút Kết thúc; mở hộp gán lịch đồng loạt', async () => {
    renderWithProviders(<SchedulePage />);
    expect(screen.getByRole('tab', { name: tx.time.fixed.tabDaily })).toBeTruthy();
    fireEvent.click(screen.getByRole('tab', { name: tx.time.fixed.tabFixed }));

    expect(await screen.findByText('NV01 · Nguyễn Văn A')).toBeTruthy();
    expect(screen.getByText(`01/12/2026 – ${tx.time.fixed.noEnd}`)).toBeTruthy();
    expect(screen.getByText('01/11/2026 – 30/11/2026')).toBeTruthy();
    expect(screen.getAllByRole('button', { name: tx.time.fixed.end })).toHaveLength(1);

    fireEvent.click(screen.getByRole('button', { name: tx.time.fixed.assign }));
    expect(await screen.findByText(tx.time.fixed.targetDepartment)).toBeTruthy();
    fireEvent.click(screen.getByText(tx.time.fixed.targetDepartment));
    await waitFor(() => expect(screen.getByText(tx.time.grid.department, { selector: 'label' })).toBeTruthy());
    expect(STATE.requests.some((r) => r.startsWith('GET /api/v1/Work_Schedule/Patterns'))).toBe(true);
  });
});
