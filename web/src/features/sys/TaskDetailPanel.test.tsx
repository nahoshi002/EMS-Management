import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { describe, expect, it, vi as vitest } from 'vitest';
import { renderWithProviders } from '@/test/render';
import { tx } from '@/i18n';

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
const fetchMock = vitest.hoisted(() => {
  const mock = vitest.fn<(input: Request) => Promise<Response>>();
  globalThis.fetch = mock as unknown as typeof fetch;
  return mock;
});

const { DecideModal } = await import('./ApprovalInboxPage');

const task = {
  id: '11111111-1111-1111-1111-111111111111', workflowInstanceId: '22222222-2222-2222-2222-222222222222', assignedUserId: '33333333-3333-3333-3333-333333333333',
  delegationId: null, stepCode: 'TRUONG_PHONG', decision: null, reason: null, decidedAt: null, status: 'Pending', createdAt: '2026-12-05T01:00:00+00:00',
  updatedAt: null, rowVersion: 'AAA=',
};
const item = { task, resourceType: 'Leave_Request', resourceId: '44444444-4444-4444-4444-444444444444', viaDelegationId: null };

describe('Chi tiết việc duyệt (bước 4, 2026-12-06)', () => {
  it('chỉ tải khi bấm xem; hiện trường (che trường nhạy cảm) và lịch sử duyệt kèm lý do', async () => {
    fetchMock.mockResolvedValueOnce(new Response(JSON.stringify({
      item, instanceStatus: 'In_Review', submittedBy: 'NV01 · Nguyễn Văn A', submittedAt: '2026-12-05T01:00:00Z',
      summary: [
        { column: 'Leave_Request_Reason', label: 'Lý do nghỉ', kind: 'Text', value: 'Việc gia đình', masked: false, reference: null },
        { column: 'Employee_Salary', label: 'Lương cơ bản', kind: 'Decimal', value: '••••••', masked: true, reference: null },
      ],
      history: [
        { stepCode: 'B1', stepName: 'Tổ trưởng', order: 1, assignedTo: 'NV03 · Tổ trưởng', status: 'Completed', decision: 'Returned', reason: 'Thiếu giấy', decidedAt: '2026-12-04T02:00:00Z' },
        { stepCode: 'B2', stepName: 'Trưởng phòng', order: 2, assignedTo: 'NV02 · Trưởng phòng', status: 'Pending', decision: null, reason: null, decidedAt: null },
      ],
    }), { status: 200, headers: { 'Content-Type': 'application/json' } }));

    renderWithProviders(<MemoryRouter><DecideModal target={{ item, decision: 'Approved' }} onClose={vitest.fn()} /></MemoryRouter>);
    expect(fetchMock).not.toHaveBeenCalled();
    await userEvent.click(screen.getByRole('button', { name: tx.approval.showDetail }));

    expect(await screen.findByText('Việc gia đình')).toBeInTheDocument();
    expect(screen.getByText('Lương cơ bản')).toBeInTheDocument();
    expect(screen.getByTitle(tx.approval.masked)).toHaveTextContent('••••••');
    expect(screen.getByText('Thiếu giấy')).toBeInTheDocument();
    expect(screen.getByText(tx.approval.decisions.Returned)).toBeInTheDocument();
    expect(new URL(fetchMock.mock.calls[0][0].url).pathname).toBe(`/api/v1/Workflow_Task/${task.id}`);
  });
});
