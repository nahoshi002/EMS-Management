import { fireEvent, screen, waitFor } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi as vitest } from 'vitest';
import { tx } from '@/i18n';

const STATE = vitest.hoisted(() => ({ enabled: true, bodies: [] as unknown[], fail: false }));

// openapi-fetch giữ tham chiếu fetch lúc tạo client → thay trước khi import module.
vitest.hoisted(() => {
  globalThis.fetch = (async (input: Request) => {
    const url = new URL(input.url);
    const json = (body: unknown, status = 200) =>
      new Response(JSON.stringify(body), { status, headers: { 'Content-Type': status === 200 ? 'application/json' : 'application/problem+json' } });
    if (url.pathname === '/api/v1/Assistant/Status') return json({ enabled: STATE.enabled, usedToday: 3, dailyLimit: 50, model: 'claude-opus-5-5' });
    if (url.pathname === '/api/v1/Assistant/Chat') {
      STATE.bodies.push(await input.json());
      if (STATE.fail) return json({ title: 'Trợ lý AI tạm thời không trả lời được', status: 503 }, 503);
      return json({ reply: 'Bạn mở /approvals để duyệt.', toolsUsed: ['list_my_pending_approvals'], usedToday: 4, dailyLimit: 50, refused: false });
    }
    return json({});
  }) as unknown as typeof fetch;
});

const { AssistantChat, conversationToSend, linkify } = await import('./AssistantChat');
const { renderWithProviders } = await import('@/test/render');

const renderChat = () => renderWithProviders(<MemoryRouter><AssistantChat /></MemoryRouter>);

describe('Trợ lý AI (2026-12-10)', () => {
  beforeEach(() => {
    STATE.enabled = true;
    STATE.fail = false;
    STATE.bodies = [];
    sessionStorage.clear();
  });

  it('ẩn nút khi máy chủ báo trợ lý tắt hoặc tài khoản không dùng được', async () => {
    STATE.enabled = false;
    renderChat();
    await new Promise((r) => setTimeout(r, 50));
    expect(screen.queryByTestId('assistant-open')).toBeNull();
  });

  it('gửi câu hỏi, hiện câu trả lời có liên kết và công cụ đã tra, cập nhật số câu', async () => {
    renderChat();
    fireEvent.click(await screen.findByTestId('assistant-open'));
    expect(await screen.findByText(tx.assistant.welcome)).toBeTruthy();
    expect(screen.getByText(tx.assistant.remaining(3, 50))).toBeTruthy();

    fireEvent.change(screen.getByTestId('assistant-input'), { target: { value: 'Tôi có gì chờ duyệt?' } });
    fireEvent.keyDown(screen.getByTestId('assistant-input'), { key: 'Enter' });

    const link = await screen.findByRole('link', { name: '/approvals' });
    expect(link.getAttribute('href')).toBe('/approvals');
    expect(screen.getByText(tx.assistant.looked(tx.assistant.tools.list_my_pending_approvals))).toBeTruthy();
    expect(STATE.bodies).toEqual([{ messages: [{ role: 'user', content: 'Tôi có gì chờ duyệt?' }] }]);
    await waitFor(() => expect(screen.getByText(tx.assistant.remaining(4, 50))).toBeTruthy());
  });

  it('lỗi máy chủ hiện trong khung chat và câu hỏi lỗi không được gửi lại ở lượt sau', async () => {
    STATE.fail = true;
    renderChat();
    fireEvent.click(await screen.findByTestId('assistant-open'));
    fireEvent.click(await screen.findByText(tx.assistant.suggestions.q1));
    expect(await screen.findByText(/tạm thời không trả lời được/)).toBeTruthy();

    STATE.fail = false;
    fireEvent.change(screen.getByTestId('assistant-input'), { target: { value: 'Hỏi lại' } });
    fireEvent.click(screen.getByTestId('assistant-send'));
    await screen.findByRole('link', { name: '/approvals' });
    expect(STATE.bodies[1]).toEqual({ messages: [{ role: 'user', content: 'Hỏi lại' }] });
  });

  it('chỉ gửi 20 tin gần nhất, bắt đầu bằng câu hỏi', () => {
    const history = Array.from({ length: 25 }, (_, i) => ({ role: (i % 2 === 0 ? 'user' : 'assistant') as 'user' | 'assistant', content: `m${i}` }));
    const sent = conversationToSend(history);
    expect(sent.length).toBeLessThanOrEqual(20);
    expect(sent[0].role).toBe('user');
    expect(sent.at(-1)).toEqual({ role: 'user', content: 'm24' });
  });

  it('chỉ biến đường dẫn bắt đầu bằng "/" thành liên kết, bỏ dấu câu cuối', () => {
    const parts = linkify('Mở /time/leaves?Status=Draft. Hoặc xem 1/2 ngày.');
    const links = parts.filter((p) => typeof p === 'object');
    expect(links).toHaveLength(1);
  });
});
