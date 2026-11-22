import { screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi as vitest } from 'vitest';
import { renderWithProviders } from '@/test/render';

const A = '11111111-1111-1111-1111-111111111111';
const B = '22222222-2222-2222-2222-222222222222';
const MISSING = '33333333-3333-3333-3333-333333333333';

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
const state = vitest.hoisted(() => ({ calls: [] as string[], canReadUsers: false }));
vitest.hoisted(() => {
  const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    state.calls.push(url.pathname + url.search);
    if (url.pathname === '/api/v1/Person_Name') {
      const known: Record<string, string> = { '11111111-1111-1111-1111-111111111111': 'NV01 – Nguyễn Văn A', '22222222-2222-2222-2222-222222222222': 'NV02 – Trần Thị B' };
      return json(url.searchParams.getAll('Ids').filter((id) => known[id]).map((userId) => ({ userId, name: known[userId] })));
    }
    if (url.pathname === '/api/v1/User') return json({ items: [], pageNumber: 1, pageSize: 200, totalCount: 0 });
    return new Response('{}', { status: 404 });
  }) as unknown as typeof fetch;
});
vitest.mock('@/auth/AuthContext', () => ({ useAuth: () => ({ can: () => state.canReadUsers }) }));

const { useUserOptions } = await import('./lookups');
const { resetPersonNames } = await import('./personNames');

function Owners({ ids }: { ids: string[] }) {
  const users = useUserOptions();
  return <>{ids.map((id) => <div key={id}>{users.name(id)}</div>)}</>;
}

beforeEach(() => {
  state.calls.length = 0;
  state.canReadUsers = false;
  resetPersonNames();
});

describe('tên người dùng không cần IAM.User.Read (lỗi UI 2026-11-22)', () => {
  it('nhiều mã trên cùng màn → một lần gọi /Person_Name, hiện họ tên', async () => {
    renderWithProviders(<Owners ids={[A, B, A]} />);
    expect(await screen.findAllByText('NV01 – Nguyễn Văn A')).toHaveLength(2);
    expect(screen.getByText('NV02 – Trần Thị B')).toBeTruthy();
    expect(state.calls.filter((c) => c.startsWith('/api/v1/Person_Name'))).toHaveLength(1);
    expect(state.calls.some((c) => c.startsWith('/api/v1/User'))).toBe(false);
  });

  it('mã không tra được → mã rút gọn, không gọi lại khi màn khác cần cùng mã', async () => {
    renderWithProviders(<Owners ids={[MISSING]} />);
    expect(await screen.findByText('33333333')).toBeTruthy();
    await new Promise((r) => setTimeout(r, 10));
    renderWithProviders(<Owners ids={[MISSING]} />); // màn khác dùng lại bộ đệm
    await new Promise((r) => setTimeout(r, 10));
    expect(state.calls.filter((c) => c.startsWith('/api/v1/Person_Name'))).toHaveLength(1);
  });
});
