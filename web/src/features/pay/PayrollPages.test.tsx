import { act, fireEvent, screen, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { tx } from '@/i18n';

// Rà soát A3 (2026-12-11): hủy kỳ lương nháp (lý do + If-Match). Dữ liệu giả; quyền: mọi quyền trừ khi test đặt lại.
const perms = vi.hoisted(() => ({ allowed: (_code: string): boolean => true }));
vi.mock('@/auth/AuthContext', () => ({ useAuth: () => ({ can: (code: string) => perms.allowed(code), me: { userId: 'u1' } }) }));

// openapi-fetch giữ tham chiếu fetch lúc tạo client → bộ điều phối đặt trước khi import.
const dispatch = vi.hoisted(() => {
  const state: { handler: (request: Request) => Promise<Response> } = { handler: async () => new Response(null, { status: 500 }) };
  globalThis.fetch = ((input: RequestInfo | URL, init?: RequestInit) =>
    state.handler(input instanceof Request ? input : new Request(String(input), init))) as typeof fetch;
  return state;
});

const { PeriodDrawer } = await import('./PayrollPages');
const { renderWithProviders } = await import('@/test/render');

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
const PERIOD = {
  id: 'p1', attendancePeriodId: 'a1', salaryPolicyId: 's1', code: '2026-11', versionNumber: 1, status: 'Draft',
  createdAt: '2026-12-01T01:00:00Z', updatedAt: null, rowVersion: 'AAA=', pendingApproval: false,
};

type Call = { path: string; method: string; body: string; ifMatch: string | null };

function route(period: typeof PERIOD) {
  const calls: Call[] = [];
  dispatch.handler = async (request) => {
    const path = new URL(request.url).pathname;
    calls.push({ path, method: request.method, body: request.method === 'GET' ? '' : await request.clone().text(), ifMatch: request.headers.get('If-Match') });
    if (request.method === 'POST' && path === '/api/v1/Payroll_Period/p1/Cancel') return json({ ...period, status: 'Cancelled' });
    if (path === '/api/v1/Payroll_Period/p1') return json(period);
    if (path.endsWith('/Review')) return json({ previousPeriodCode: null, rows: [] });
    return json([]);
  };
  return calls;
}

describe('kỳ lương: nút Hủy kỳ lương (A3)', { timeout: 40_000 }, () => {
  it('kỳ nháp chưa trình, có quyền PAY.PayrollPeriod.Manage → hiện nút; hủy gửi lý do và If-Match', async () => {
    perms.allowed = () => true;
    const calls = route(PERIOD);
    renderWithProviders(<PeriodDrawer periodId="p1" onClose={() => {}} />);
    const button = await screen.findByRole('button', { name: tx.pay.cancelPeriod }, { timeout: 15_000 });
    await act(async () => { fireEvent.click(button); });
    fireEvent.change(await screen.findByLabelText(tx.shared.reason, {}, { timeout: 10_000 }), { target: { value: 'Lập nhầm chính sách' } });
    const ok = screen.getAllByRole('button', { name: tx.pay.cancelPeriod }).at(-1)!;
    await act(async () => { fireEvent.click(ok); });
    await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/Payroll_Period/p1/Cancel')).toBe(true));
    const post = calls.find((c) => c.method === 'POST' && c.path.endsWith('/Cancel'))!;
    expect(JSON.parse(post.body)).toEqual({ reason: 'Lập nhầm chính sách' });
    expect(post.ifMatch).toBe('"AAA="');
  });

  it.each([
    ['kỳ đã duyệt', { ...PERIOD, status: 'Approved' }],
    ['kỳ nháp đang chờ duyệt', { ...PERIOD, pendingApproval: true }],
    ['kỳ đã hủy', { ...PERIOD, status: 'Cancelled' }],
  ])('%s → không hiện nút', async (_, period) => {
    perms.allowed = () => true;
    route(period);
    renderWithProviders(<PeriodDrawer periodId="p1" onClose={() => {}} />);
    await screen.findByText(`${tx.pay.periods} ${period.code} v1`, {}, { timeout: 15_000 });
    expect(screen.queryByRole('button', { name: tx.pay.cancelPeriod })).toBeNull();
  });

  it('không có quyền PAY.PayrollPeriod.Manage → không hiện nút', async () => {
    perms.allowed = (code) => code !== 'PAY.PayrollPeriod.Manage';
    route(PERIOD);
    renderWithProviders(<PeriodDrawer periodId="p1" onClose={() => {}} />);
    await screen.findByText(`${tx.pay.periods} ${PERIOD.code} v1`, {}, { timeout: 15_000 });
    expect(screen.queryByRole('button', { name: tx.pay.cancelPeriod })).toBeNull();
  });
});
