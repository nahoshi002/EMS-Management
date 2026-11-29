import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi as vitest } from 'vitest';
import { vi } from '@/i18n/vi';
import { renderWithProviders } from '@/test/render';

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
const fetchMock = vitest.hoisted(() => {
  const mock = vitest.fn<(input: Request) => Promise<Response>>();
  globalThis.fetch = mock as unknown as typeof fetch;
  return mock;
});

const { DecideModal } = await import('./ApprovalInboxPage');

const item = {
  task: {
    id: '11111111-1111-1111-1111-111111111111',
    workflowInstanceId: '22222222-2222-2222-2222-222222222222',
    assignedUserId: '33333333-3333-3333-3333-333333333333',
    delegationId: null,
    stepCode: 'TRUONG_PHONG',
    decision: null,
    reason: null,
    decidedAt: null,
    status: 'Pending',
    createdAt: '2026-11-12T01:00:00+00:00',
    updatedAt: null,
    rowVersion: 'AAA=',
  },
  resourceType: 'Document',
  resourceId: '44444444-4444-4444-4444-444444444444',
  viaDelegationId: null,
};

function open(decision: 'Approved' | 'Rejected' | 'Returned') {
  const onClose = vitest.fn();
  renderWithProviders(
    <MemoryRouter>
      <DecideModal target={{ item, decision }} onClose={onClose} />
    </MemoryRouter>,
  );
  return onClose;
}

describe('Hộp việc duyệt – quyết định (API-SYS-07)', () => {
  it('từ chối mà không nêu lý do thì không gọi API', async () => {
    open('Rejected');
    await userEvent.click(screen.getByRole('button', { name: vi.approval.reject }));
    expect(await screen.findByText(vi.approval.reasonRequired)).toBeInTheDocument();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('duyệt không cần lý do; gửi decision=Approved, reason=null', async () => {
    fetchMock.mockResolvedValueOnce(
      new Response(JSON.stringify({ ...item.task, status: 'Completed', decision: 'Approved' }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      }),
    );
    const onClose = open('Approved');
    await userEvent.click(screen.getByRole('button', { name: vi.approval.approve }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());

    const request = fetchMock.mock.calls[0][0];
    expect(request.method).toBe('POST');
    expect(new URL(request.url).pathname).toBe(`/api/v1/Workflow_Task/${item.task.id}/Decide`);
    expect(await request.json()).toEqual({ decision: 'Approved', reason: null });
  });

  it('trả bổ sung gửi kèm lý do đã cắt khoảng trắng', async () => {
    fetchMock.mockResolvedValueOnce(
      new Response(JSON.stringify({ ...item.task, status: 'Completed', decision: 'Returned' }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      }),
    );
    const onClose = open('Returned');
    await userEvent.type(screen.getByLabelText(vi.approval.reason), '  Thiếu phụ lục  ');
    await userEvent.click(screen.getByRole('button', { name: vi.approval.return }));
    await waitFor(() => expect(onClose).toHaveBeenCalled());
    const request = fetchMock.mock.calls.at(-1)![0];
    expect(await request.json()).toEqual({ decision: 'Returned', reason: 'Thiếu phụ lục' });
  });
});
