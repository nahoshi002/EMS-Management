import { fireEvent, screen, waitFor } from '@testing-library/react';
import { describe, expect, it, vi as vitest } from 'vitest';
import { tx } from '@/i18n';

const STATE = vitest.hoisted(() => ({ queries: [] as string[] }));

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
vitest.hoisted(() => {
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
    if (url.pathname === '/api/v1/Attendance/Grid') {
      STATE.queries.push(url.search);
      const day = (id: string, workDate: string, status: string, extra: object = {}) => ({
        id, employeeId: 'e1', shiftAssignmentId: null, periodId: 'p1', workDate, workedMinutes: 480, approvedOvertimeMinutes: 0, ruleVersion: 'TIME-2',
        status, createdAt: '2026-11-01T00:00:00Z', updatedAt: null, rowVersion: 'AA==', pendingApproval: false, origin: 'Calculated', shiftCode: 'HC',
        clockIn: { at: '2026-11-02T00:55:00Z', kind: 'Time_Clock' }, clockOut: { at: '2026-11-02T10:02:00Z', kind: 'Mobile' }, lateMinutes: 0, earlyMinutes: 0,
        ...extra,
      });
      return json({
        periodId: url.searchParams.has('From') ? null : 'p1', periodCode: url.searchParams.has('From') ? null : 'T11', startDate: '2026-11-01',
        endDate: url.searchParams.has('From') ? '2026-11-04' : '2026-11-03', pageNumber: 1, pageSize: 20, totalCount: 1,
        rows: [{
          employeeId: 'e1', employeeCode: 'NV01', employeeName: 'Nguyễn Văn A', workedMinutes: 960, overtimeMinutes: 0,
          statusCounts: { Present: 1, Late_Or_Early: 1 },
          days: [day('a1', '2026-11-02', 'Present'), day('a2', '2026-11-03', 'Late_Or_Early', { lateMinutes: 25 }), day('a3', '2026-11-01', 'Present', { origin: 'Manual' }),
            ...(url.searchParams.has('From') ? [day('00000000-0000-0000-0000-000000000000', '2026-11-04', 'Absent', { provisional: true })] : [])],
        }],
      });
    }
    return json({});
  }) as unknown as typeof fetch;
});

const { AttendanceGrid, cellKey, gridParams } = await import('./AttendanceGrid');
const base = { search: '', departmentId: null, employeeIds: [] as string[] };
const { renderWithProviders } = await import('@/test/render');

describe('Bảng công dạng lưới (2026-12-11)', () => {
  it('ký hiệu ô: công nhập tay luôn là NT, còn lại theo trạng thái', () => {
    const base = { origin: 'Calculated', status: 'Present' } as Parameters<typeof cellKey>[0];
    expect(cellKey(base)).toBe('Present');
    expect(cellKey({ ...base, origin: 'Manual' })).toBe('Manual');
    expect(cellKey({ ...base, status: 'Draft' })).toBe('Manual');
    expect(cellKey({ ...base, status: 'Absent' })).toBe('Absent');
  });

  it('mỗi nhân viên một dòng, mỗi ngày một ô có ký hiệu; bấm ô mở chi tiết ngày công', async () => {
    const opened: string[] = [];
    renderWithProviders(<AttendanceGrid filter={{ ...base, mode: 'period', periodId: 'p1', search: 'NV01' }} onOpen={(id) => opened.push(id)} />);
    expect(await screen.findByText('NV01')).toBeTruthy();
    expect(screen.getByText('Nguyễn Văn A')).toBeTruthy();
    expect(STATE.queries.at(-1)).toContain('Search=NV01');

    const late = screen.getByRole('button', { name: `03/11/2026 ${tx.time.grid.symbolNames.Late_Or_Early}` });
    expect(late.textContent).toBe(tx.time.grid.symbols.Late_Or_Early);
    expect(screen.getByRole('button', { name: `01/11/2026 ${tx.time.grid.symbolNames.Manual}` }).textContent).toBe(tx.time.grid.symbols.Manual);
    fireEvent.click(late);
    await waitFor(() => expect(opened).toEqual(['a2']));
    expect(screen.getByText(tx.time.minutes(960))).toBeTruthy(); // tổng giờ công cuối dòng
  });

  it('theo khoảng ngày: gửi From/To + nhiều nhân viên; ô tạm tính có dấu * và không mở chi tiết', async () => {
    expect(gridParams({ ...base, mode: 'range', from: '2026-11-01', to: '2026-11-04', employeeIds: ['e1', 'e2'], departmentId: 'd1' }))
      .toEqual({ From: '2026-11-01', To: '2026-11-04', Employee_ID: ['e1', 'e2'], Department_ID: 'd1' });
    expect(gridParams({ ...base, mode: 'period', periodId: 'p1', from: '2026-11-01', to: '2026-11-04' })).toEqual({ Attendance_Period_ID: 'p1' });
    const opened: string[] = [];
    renderWithProviders(<AttendanceGrid filter={{ ...base, mode: 'range', from: '2026-11-01', to: '2026-11-04', employeeIds: ['e1', 'e2'] }}
      onOpen={(id) => opened.push(id)} />);
    const cell = await screen.findByRole('button', { name: `04/11/2026 ${tx.time.grid.symbolNames.Absent} (${tx.time.grid.provisional})` });
    expect(cell.textContent).toBe(`${tx.time.grid.symbols.Absent}*`);
    expect(STATE.queries.at(-1)).toContain('Employee_ID=e1&Employee_ID=e2');
    fireEvent.click(cell);
    expect(opened).toEqual([]);
  });
});
