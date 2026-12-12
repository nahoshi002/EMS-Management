import { act, fireEvent, screen, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { tx } from '@/i18n';
import type { Schemas } from '@/api/client';

// C9 (chốt 2026-12-12): kiểm kê không chênh lệch đóng thẳng (200, không quy trình); A9: đợt Posting_Failed hiện lỗi, sửa / trình lại / hủy được.
vi.mock('@/auth/AuthContext', () => ({ useAuth: () => ({ can: () => true, me: { userId: 'u1' } }) }));

const dispatch = vi.hoisted(() => {
  const state: { handler: (request: Request) => Promise<Response> } = { handler: async () => new Response(null, { status: 500 }) };
  globalThis.fetch = ((input: RequestInfo | URL, init?: RequestInit) =>
    state.handler(input instanceof Request ? input : new Request(String(input), init))) as typeof fetch;
  return state;
});

const { CountDrawer, countSubmitMessage } = await import('./StockOperations');
const { renderWithProviders } = await import('@/test/render');

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
const COUNT = {
  id: 'sc1', warehouseId: 'w1', number: 'KK-01', countDate: '2026-12-10', status: 'Counting', resultDocumentId: null,
  createdAt: '2026-12-10T01:00:00Z', updatedAt: null, rowVersion: 'AAA=',
};
const LINE = {
  line: { id: 'l1', stockCountId: 'sc1', itemId: 'i1', stockLotId: null, systemQuantity: 5, countedQuantity: 5, reason: null, createdAt: '2026-12-10T01:00:00Z', updatedAt: null, rowVersion: 'AAA=' },
  itemCode: 'VT01', lotNumber: null, difference: 0,
};
const detail = (count: typeof COUNT, postingErrors: Schemas['StockCountPostingErrorDto'][] = []): Schemas['StockCountDetailDto'] => ({ count, lines: [LINE], adjustmentMovementId: null, postingErrors });
const WORKFLOW = {
  id: 'wf1', workflowVersionId: 'v1', resourceType: 'Stock_Count', resourceId: 'sc1', resourceVersion: 'AAA=', status: 'Pending',
  createdAt: '2026-12-10T02:00:00Z', updatedAt: null, rowVersion: 'AAA=',
};

describe('kiểm kê: trình / đóng không chênh lệch (C9)', { timeout: 40_000 }, () => {
  it('kết quả không kèm quy trình → "Đã đóng, không có chênh lệch"; có quy trình → "Đã trình duyệt"', () => {
    const closed = { count: detail({ ...COUNT, status: 'Posted' }), workflow: null };
    expect(countSubmitMessage(closed)).toBe(tx.inv.closedNoVariance);
    expect(countSubmitMessage({ count: detail({ ...COUNT, status: 'Submitted' }), workflow: WORKFLOW })).toBe(tx.common.submitted);
  });

  it('trình đợt không chênh lệch (200) → báo đã đóng và hiện trạng thái mới', async () => {
    let current = detail(COUNT);
    dispatch.handler = async (request) => {
      const path = new URL(request.url).pathname;
      if (request.method === 'POST' && path === '/api/v1/Stock_Count/sc1/Submit') {
        current = detail({ ...COUNT, status: 'Posted' });
        return json({ count: current, workflow: null });
      }
      if (path === '/api/v1/Stock_Count/sc1') return json(current);
      return json([]);
    };
    renderWithProviders(<CountDrawer countId="sc1" onClose={() => {}} />);
    const submit = await screen.findByRole('button', { name: tx.common.submit }, { timeout: 15_000 });
    await act(async () => { fireEvent.click(submit); });
    const ok = screen.getAllByRole('button', { name: tx.common.submit }).at(-1)!;
    await act(async () => { fireEvent.click(ok); });
    expect(await screen.findByText(tx.inv.closedNoVariance, {}, { timeout: 10_000 })).toBeTruthy();
    await waitFor(() => expect(screen.getAllByText(tx.status.Posted).length).toBeGreaterThan(0));
  });

  it('đợt Posting_Failed → hiện lỗi ghi điều chỉnh và cho ghi số đếm, trình lại, hủy', async () => {
    const failed = detail({ ...COUNT, status: 'Posting_Failed' }, [
      { id: 'e1', stockCountId: 'sc1', code: 'Serial_In_Other_Warehouse', message: 'Sê-ri SN01 đang có tồn ở kho khác.', createdAt: '2026-12-11T03:00:00Z', updatedAt: null, rowVersion: 'AAA=' },
    ]);
    dispatch.handler = async (request) => (new URL(request.url).pathname === '/api/v1/Stock_Count/sc1' ? json(failed) : json([]));
    renderWithProviders(<CountDrawer countId="sc1" onClose={() => {}} />);
    expect(await screen.findByText(tx.inv.postingErrors, {}, { timeout: 15_000 })).toBeTruthy();
    expect(screen.getByText(/Sê-ri SN01 đang có tồn ở kho khác/)).toBeTruthy();
    expect(screen.getAllByText(tx.status.Posting_Failed).length).toBeGreaterThan(0);
    expect(screen.getByRole('button', { name: tx.inv.recordCount })).toBeTruthy();
    expect(screen.getByRole('button', { name: tx.common.submit })).toBeTruthy();
    expect(screen.getByRole('button', { name: tx.shared.cancel })).toBeTruthy();
  });
});
