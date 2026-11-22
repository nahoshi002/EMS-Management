import { screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi as vitest } from 'vitest';
import { renderWithProviders } from '@/test/render';

const LISTED = '11111111-1111-1111-1111-111111111111';
const OUTSIDE = '22222222-2222-2222-2222-222222222222';

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
const state = vitest.hoisted(() => ({ calls: [] as string[], canRead: true }));
vitest.hoisted(() => {
  const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    state.calls.push(url.pathname);
    if (url.pathname === '/api/v1/Employee') {
      return json({ items: [{ id: '11111111-1111-1111-1111-111111111111', code: 'NV01', name: 'Trong danh mục' }], pageNumber: 1, pageSize: 200, totalCount: 900 });
    }
    if (url.pathname === '/api/v1/Employee/22222222-2222-2222-2222-222222222222') {
      return json({ id: '22222222-2222-2222-2222-222222222222', code: 'NV850', name: 'Ngoài 200 người đầu' });
    }
    return new Response('{}', { status: 404 });
  }) as unknown as typeof fetch;
});
vitest.mock('@/auth/AuthContext', () => ({ useAuth: () => ({ can: () => state.canRead }) }));

const { EmployeeName } = await import('./EmployeeName');

beforeEach(() => {
  state.calls.length = 0;
  state.canRead = true;
});

describe('EmployeeName (ui-gaps #7)', () => {
  it('người trong danh mục tải sẵn → tên, không tra thêm', async () => {
    renderWithProviders(<EmployeeName id={LISTED} />);
    expect(await screen.findByText('NV01 · Trong danh mục')).toBeTruthy();
    expect(state.calls).toEqual(['/api/v1/Employee']);
  });

  it('người ngoài 200 người đầu → tra riêng theo ID và hiện tên thay vì mã rút gọn', async () => {
    renderWithProviders(<EmployeeName id={OUTSIDE} />);
    expect(await screen.findByText('NV850 · Ngoài 200 người đầu')).toBeTruthy();
    expect(state.calls).toContain(`/api/v1/Employee/${OUTSIDE}`);
  });

  it('thiếu quyền đọc nhân viên → hiện ID rút gọn, không gọi API', async () => {
    state.canRead = false;
    renderWithProviders(<EmployeeName id={OUTSIDE} />);
    expect(await screen.findByText('22222222')).toBeTruthy();
    expect(state.calls).toEqual([]);
  });

  it('không có nhân viên → chuỗi thay thế', () => {
    renderWithProviders(<EmployeeName id={null} fallback="—" />);
    expect(screen.getByText('—')).toBeTruthy();
  });
});
