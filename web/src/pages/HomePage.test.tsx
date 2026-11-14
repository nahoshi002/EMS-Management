import { fireEvent, render, screen, within } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router-dom';
import { describe, expect, it, vi as vitest } from 'vitest';
import { vi } from '@/i18n/vi';

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
vitest.hoisted(() => {
  const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    if (url.pathname === '/api/v1/Me') {
      return json({ userId: 'u1', companyId: 'c1', loginName: 'truongkhoa', type: 'Employee', permissions: ['CER.EmployeeCredential.Read'], employeeId: null });
    }
    if (url.pathname === '/api/v1/Me/Dashboard') {
      return json({
        generatedAt: '2026-11-14T07:00:00Z',
        failedModules: ['FIN'],
        widgets: [
          { key: 'EML.My_Unread_Notifications', group: 'Me', value: 3, severity: 'Info', link: '/notifications' },
          { key: 'CER.Credentials_Expiring', group: 'HR', value: 0, severity: 'Ok', link: '/cer/credentials' },
          { key: 'CER.Credentials_Expired', group: 'HR', value: 2, severity: 'Danger', link: '/cer/credentials' },
          { key: 'CASE.Open', group: 'Customer', value: 5, severity: 'Info', link: '/case/cases', series: [{ label: 'Received', value: 3 }, { label: 'In_Progress', value: 2 }] },
          { key: 'FIN.Budget_Used', group: 'Finance', value: 950, total: 1000, severity: 'Warning', link: '/fin/budgets', unit: 'VND' },
        ],
      });
    }
    return json({ items: [], pageNumber: 1, pageSize: 20, totalCount: 0 });
  }) as unknown as typeof fetch;
});

const { createQueryClient, Providers, routes } = await import('@/App');
const { tokenStore } = await import('@/auth/tokenStore');

function renderHome() {
  tokenStore.set({ accessToken: 't', expiresAt: new Date(Date.now() + 3_600_000).toISOString() });
  const router = createMemoryRouter(routes, { initialEntries: ['/'] });
  render(
    <Providers client={createQueryClient()}>
      <RouterProvider router={router} />
    </Providers>,
  );
  return router;
}

const d = vi.home.dashboard;
const tile = (key: string) => document.querySelector(`[data-widget="${key}"]`) as HTMLElement;

describe('trang tổng quan theo quyền (chốt 2026-11-14)', () => {
  it('nhóm ô theo lĩnh vực, ô cần xử lý lên trước, mức độ có chữ, phân hệ lỗi được báo', async () => {
    renderHome();
    expect(await screen.findByText(d.widgets['CER.Credentials_Expired'], undefined, { timeout: 5000 })).toBeInTheDocument();
    expect(screen.getByText(d.groups.Me)).toBeInTheDocument();
    expect(screen.getByText(d.failed('FIN'))).toBeInTheDocument();
    // Trong nhóm HR: "đã hết hạn" (nguy cấp) đứng trước "sắp hết hạn" (ổn).
    const hr = screen.getByRole('region', { name: d.groups.HR });
    const order = [...hr.querySelectorAll('[data-widget]')].map((e) => e.getAttribute('data-widget'));
    expect(order).toEqual(['CER.Credentials_Expired', 'CER.Credentials_Expiring']);
    expect(within(tile('CER.Credentials_Expired')).getByText(d.severity.Danger)).toBeInTheDocument();
    // Biểu đồ trạng thái dịch nhãn; ngân sách hiện tỉ lệ đã dùng.
    expect(within(tile('CASE.Open')).getByText(vi.status.In_Progress)).toBeInTheDocument();
    expect(within(tile('FIN.Budget_Used')).getByText(/95%/)).toBeInTheDocument();
  });

  it('bấm vào ô mở danh sách tương ứng', async () => {
    const router = renderHome();
    await screen.findByText(d.widgets['EML.My_Unread_Notifications'], undefined, { timeout: 5000 });
    fireEvent.click(tile('EML.My_Unread_Notifications'));
    expect(router.state.location.pathname).toBe('/notifications');
  });
});
