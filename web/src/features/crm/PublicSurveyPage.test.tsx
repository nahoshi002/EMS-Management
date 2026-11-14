import { fireEvent, render, screen } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { describe, expect, it, vi as vitest } from 'vitest';
import { vi } from '@/i18n/vi';

const STATE = vitest.hoisted(() => ({ answered: null as null | { score: number; comment: string | null } }));

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
vitest.hoisted(() => {
  const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
  const page = (state: string, score: number | null) => ({
    organisationName: 'Công ty A', contactName: 'Trần Khách', question: 'Anh/chị hài lòng thế nào?', state, score, expiresAt: '2026-11-28T00:00:00Z',
  });
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    if (url.pathname === '/api/v1/Public/Survey/ma-dung') {
      if (input.method === 'POST') {
        STATE.answered = (await input.json()) as { score: number; comment: string | null };
        return json(page('Answered', STATE.answered.score));
      }
      return json(page('Open', null));
    }
    if (url.pathname === '/api/v1/Public/Survey/da-tra-loi') return json(page('Answered', 5));
    return json({ title: 'Not Found', status: 404 }, 404);
  }) as unknown as typeof fetch;
});

const { createQueryClient, Providers, routes } = await import('@/App');

function renderAt(path: string) {
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  render(
    <Providers client={createQueryClient()}>
      <RouterProvider router={router} />
    </Providers>,
  );
  return router;
}

const t = vi.crm.publicSurvey;

describe('khảo sát hài lòng công khai (chốt 2026-11-14)', () => {
  it('không cần đăng nhập: chọn mức hài lòng, góp ý, gửi một lần', async () => {
    const router = renderAt('/survey/ma-dung');
    expect(await screen.findByText(t.greeting('Trần Khách'), undefined, { timeout: 5000 })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/survey/ma-dung'); // không chuyển sang /login
    fireEvent.click(screen.getByRole('button', { name: t.submit }));
    expect(await screen.findByText(t.pickScore)).toBeInTheDocument();
    fireEvent.click(screen.getAllByRole('radio')[3]); // 4 sao
    fireEvent.change(screen.getByLabelText(t.comment), { target: { value: 'Rất tốt' } });
    fireEvent.click(screen.getByRole('button', { name: t.submit }));
    expect(await screen.findByText(t.thanks)).toBeInTheDocument();
    expect(STATE.answered).toEqual({ score: 4, comment: 'Rất tốt' });
  });

  it('đã trả lời → lời cảm ơn kèm điểm', async () => {
    renderAt('/survey/da-tra-loi');
    expect(await screen.findByText(t.thanksDetail(5), undefined, { timeout: 5000 })).toBeInTheDocument();
  });

  it('mã sai báo đường dẫn không hợp lệ', async () => {
    renderAt('/survey/ma-sai');
    expect(await screen.findByText(t.notFound, undefined, { timeout: 5000 })).toBeInTheDocument();
  });
});
