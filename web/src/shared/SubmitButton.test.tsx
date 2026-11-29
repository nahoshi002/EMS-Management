import { render, screen } from '@testing-library/react';
import { describe, expect, it, vi as vitest } from 'vitest';
import { vi } from '@/i18n/vi';

// Chế độ duyệt theo loại hồ sơ (ADR-0010): Budget tắt duyệt, Leave_Request bật.
vitest.hoisted(() => {
  const json = (body: unknown) => new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    if (url.pathname === '/api/v1/Workflow_Policy/Effective') {
      const off = url.searchParams.get('Resource_Type') === 'Budget';
      return json({ resourceType: url.searchParams.get('Resource_Type'), approvalEnabled: !off, maxLevels: null, globalOff: false, documentSigningMode: 'Optional' });
    }
    return json({});
  }) as unknown as typeof fetch;
});

const { createQueryClient, Providers } = await import('@/App');
const { tokenStore } = await import('@/auth/tokenStore');
const { SubmitButton } = await import('./SubmitButton');

function renderButton(resourceType: string) {
  tokenStore.set({ accessToken: 't', expiresAt: new Date(Date.now() + 3_600_000).toISOString() });
  render(
    <Providers client={createQueryClient()}>
      <SubmitButton resourceType={resourceType} onConfirm={() => undefined} />
    </Providers>,
  );
}

describe('SubmitButton – nhãn theo chế độ trình duyệt (ADR-0010)', () => {
  it('bật duyệt → "Trình duyệt"', async () => {
    renderButton('Leave_Request');
    expect(await screen.findByRole('button', { name: vi.common.submit })).toBeInTheDocument();
  });

  it('tắt duyệt → "Xác nhận"', async () => {
    renderButton('Budget');
    expect(await screen.findByRole('button', { name: vi.approvalMode.confirm })).toBeInTheDocument();
  });
});
