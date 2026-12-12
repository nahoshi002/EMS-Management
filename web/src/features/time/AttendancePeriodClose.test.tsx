import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import { tx } from '@/i18n';

// C6 (chốt 2026-12-12): khóa kỳ công không chặn vì ngày thiếu lượt chưa giải trình – chỉ cảnh báo, liệt kê mã, tên, ngày.
vi.mock('@/auth/AuthContext', () => ({ useAuth: () => ({ can: () => true, me: { userId: 'u1' } }) }));

const dispatch = vi.hoisted(() => {
  const state: { handler: (request: Request) => Promise<Response> } = { handler: async () => new Response(null, { status: 500 }) };
  globalThis.fetch = ((input: RequestInfo | URL, init?: RequestInit) =>
    state.handler(input instanceof Request ? input : new Request(String(input), init))) as typeof fetch;
  return state;
});

const { AttendancePeriodsPage } = await import('./AttendancePages');
const { renderWithProviders } = await import('@/test/render');

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
const PERIOD = {
  id: 'ap1', code: '2026-11', startDate: '2026-11-01', endDate: '2026-11-30', versionNumber: 1, status: 'Open',
  createdAt: '2026-11-01T00:00:00Z', updatedAt: null, rowVersion: 'AAA=',
};

function route(incompleteDays: unknown[]) {
  const calls: { method: string; path: string; ifMatch: string | null }[] = [];
  dispatch.handler = async (request) => {
    const path = new URL(request.url).pathname;
    calls.push({ method: request.method, path, ifMatch: request.headers.get('If-Match') });
    if (request.method === 'POST' && path === '/api/v1/Attendance_Period/ap1/Close') return json({ ...PERIOD, status: 'Locked', incompleteDays });
    if (path === '/api/v1/Attendance_Period') return json([PERIOD]);
    return json([]);
  };
  return calls;
}

async function lockPeriod() {
  renderWithProviders(<MemoryRouter><AttendancePeriodsPage /></MemoryRouter>);
  const button = await screen.findByRole('button', { name: tx.time.close }, { timeout: 15_000 });
  await act(async () => { fireEvent.click(button); });
  const confirm = await screen.findByRole('button', { name: tx.common.confirm }, { timeout: 10_000 });
  await act(async () => { fireEvent.click(confirm); });
}

describe('khóa kỳ công: cảnh báo ngày thiếu lượt (C6)', { timeout: 40_000 }, () => {
  it('còn ngày thiếu lượt → khóa xong và hiện danh sách mã, tên, ngày (không chặn)', async () => {
    const calls = route([
      { attendanceId: 'x1', employeeId: 'e1', employeeCode: 'NV01', employeeName: 'Nguyễn Văn A', workDate: '2026-11-05' },
      { attendanceId: 'x2', employeeId: 'e2', employeeCode: 'NV02', employeeName: 'Trần Thị B', workDate: '2026-11-12' },
    ]);
    await lockPeriod();
    const title = await screen.findByText(tx.time.incompleteTitle('2026-11', 2), {}, { timeout: 10_000 });
    const dialog = title.closest('.ant-modal') as HTMLElement;
    expect(within(dialog).getByText('NV01')).toBeTruthy();
    expect(within(dialog).getByText('Trần Thị B')).toBeTruthy();
    expect(within(dialog).getByText('05/11/2026')).toBeTruthy();
    const post = calls.find((c) => c.method === 'POST')!;
    expect(post.ifMatch).toBe('"AAA="');
  });

  it('không có ngày thiếu lượt → không hiện cảnh báo', async () => {
    const calls = route([]);
    await lockPeriod();
    await waitFor(() => expect(calls.some((c) => c.method === 'POST')).toBe(true));
    await waitFor(() => expect(screen.queryByText(tx.time.incompleteHint)).toBeNull());
  });
});
