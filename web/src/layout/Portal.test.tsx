import { render, screen } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { describe, expect, it, vi as vitest } from 'vitest';
import { vi } from '@/i18n/vi';

const USER = vitest.hoisted(() => ({ type: 'Partner', permissions: [] as string[] }));

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
vitest.hoisted(() => {
  const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    if (url.pathname === '/api/v1/Me') {
      return json({ userId: 'u1', companyId: 'c1', loginName: 'khach01', type: USER.type, permissions: USER.permissions, employeeId: null });
    }
    if (url.pathname === '/api/v1/Portal/Case') {
      return json([{ id: 'k1', number: 'HS-20261114-0001', type: 'Phan_Anh', status: 'Waiting_Info', createdAt: '2026-11-14T01:00:00Z', submittedByMe: true, rowVersion: 'AA==' }]);
    }
    if (url.pathname === '/api/v1/Portal/Profile') {
      return json({ customerId: 'c', partnerCode: 'KH01', partnerName: 'Công ty A', taxNumber: null, email: null, contactId: 'p1', contactName: 'Trần Liên Hệ',
        contacts: [{ id: 'p1', name: 'Trần Liên Hệ', email: 'lh@a.example', phone: null, isMe: true }] });
    }
    return json({ items: [], pageNumber: 1, pageSize: 20, totalCount: 0 });
  }) as unknown as typeof fetch;
});

const { createQueryClient, Providers, routes } = await import('@/App');
const { tokenStore } = await import('@/auth/tokenStore');

function renderAt(path: string, type: string, permissions: string[]) {
  USER.type = type;
  USER.permissions = permissions;
  tokenStore.set({ accessToken: 't', expiresAt: new Date(Date.now() + 3_600_000).toISOString() });
  const router = createMemoryRouter(routes, { initialEntries: [path] });
  render(
    <Providers client={createQueryClient()}>
      <RouterProvider router={router} />
    </Providers>,
  );
  return router;
}

const EXT = ['CRM.Portal.Read', 'CASE.Portal.Use'];

describe('cổng EXT (chốt 2026-11-14)', () => {
  it('tài khoản đối tác vào trang chủ được chuyển sang cổng, thấy hồ sơ của tổ chức theo nhãn dành cho khách hàng', async () => {
    const router = renderAt('/', 'Partner', EXT);
    expect(await screen.findByText('HS-20261114-0001', undefined, { timeout: 5000 })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/portal');
    expect(screen.getByText(vi.portal.statuses.Waiting_Info)).toBeInTheDocument();
    expect(screen.queryByText(vi.nav.home)).not.toBeInTheDocument(); // không có menu nội bộ
  });

  it('thông tin tổ chức chỉ đọc', async () => {
    renderAt('/portal/profile', 'Partner', EXT);
    expect(await screen.findByText('KH01 – Công ty A', undefined, { timeout: 5000 })).toBeInTheDocument();
    expect(screen.getByText(vi.portal.readOnly)).toBeInTheDocument();
  });

  it('tài khoản nhân viên không dùng khu cổng', async () => {
    const router = renderAt('/portal', 'Employee', []);
    expect(await screen.findByText(vi.home.welcome('khach01'), undefined, { timeout: 5000 })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe('/');
  });
});
