import { fireEvent, renderRouter, screen } from 'expo-router/testing-library';
import { conversationToSend } from '@/lib/assistant';

/**
 * Trợ lý AI trên app (chốt 2026-12-10): mục chỉ hiện khi máy chủ báo bật; gửi câu hỏi → hiện câu trả lời và công cụ đã tra; lỗi máy chủ hiện trong khung chat,
 * câu hỏi lỗi không gửi lại ở lượt sau. Dữ liệu giả.
 */
const json = (data: unknown, code = 200) => new Response(JSON.stringify(data), { status: code, headers: { 'Content-Type': code === 200 ? 'application/json' : 'application/problem+json' } });
let enabled = true;
let fail = false;
const bodies: unknown[] = [];

const routes: Record<string, () => unknown> = {
  'POST /api/v1/Auth/Dev-Token': () => ({ accessToken: 'tok', tokenType: 'Bearer', expiresAt: new Date(Date.now() + 3_600_000).toISOString() }),
  'GET /api/v1/Me': () => ({ userId: 'u1', companyId: 'c1', loginName: 'nv01', type: 'Employee', employeeId: 'e1', permissions: [], language: 'vi', theme: 'light' }),
  'GET /api/v1/Me/Dashboard': () => ({ generatedAt: '2026-12-10T00:00:00Z', failedModules: [], widgets: [] }),
  'GET /api/v1/Notification': () => ({ items: [], pageNumber: 1, pageSize: 20, totalCount: 0 }),
  'GET /api/v1/Notification/Summary': () => ({ unread: 0, categories: [] }),
  'GET /api/v1/Mobile_Punch/Mine': () => [],
  'GET /api/v1/Document_Read_Requirement/Mine': () => [],
  'GET /api/v1/Document_Assignment/Mine': () => [],
  'GET /api/v1/My_Profile': () => ({
    employee: { id: 'e1', code: 'NV01', name: 'Nhân viên Một', birthDate: null, email: null, phone: null, identityNumber: null, status: 'Active', rowVersion: 'AA==' },
    assignments: [], contracts: [], decisions: [], credentials: [], probations: [], changeRequests: [],
  }),
  'GET /api/v1/Assistant/Status': () => ({ enabled, usedToday: 3, dailyLimit: 50, model: 'claude-opus-5-5' }),
};

beforeEach(() => {
  enabled = true;
  fail = false;
  bodies.length = 0;
  globalThis.fetch = jest.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const isRequest = typeof input === 'object' && 'method' in (input as object);
    const url = new URL(isRequest ? (input as Request).url : String(input));
    const method = isRequest ? (input as Request).method : (init?.method ?? 'GET');
    if (method === 'POST' && url.pathname === '/api/v1/Assistant/Chat') {
      bodies.push(isRequest ? await (input as Request).json() : JSON.parse(String(init?.body)));
      return fail
        ? json({ title: 'Trợ lý AI tạm thời không trả lời được', status: 503 }, 503)
        : json({ reply: 'Bạn có 2 hồ sơ chờ duyệt, xem ở /approvals.', toolsUsed: ['list_my_pending_approvals'], usedToday: 4, dailyLimit: 50, refused: false });
    }
    const handler = routes[`${method} ${url.pathname}`];
    return handler ? json(handler()) : json({ title: 'Not mocked' }, 404);
  }) as unknown as typeof fetch;
});

async function openMe() {
  await renderRouter('./src/app', { initialUrl: '/' });
  await fireEvent.changeText(await screen.findByLabelText('Địa chỉ máy chủ'), '192.168.1.10:5080');
  await fireEvent.changeText(screen.getByLabelText('Tên đăng nhập'), 'nv01');
  await fireEvent.press(screen.getByRole('button', { name: 'Đăng nhập nhanh (Dev-Token)' }));
  await screen.findByText('Xin chào, nv01', {}, { timeout: 5000 });
  await fireEvent.press(screen.getByText('Cá nhân'));
}

it('hỏi → trả lời có công cụ đã tra, cập nhật số câu', async () => {
  await openMe();
  await fireEvent.press(await screen.findByTestId('me-link-assistant'));
  expect(await screen.findByText('Đã hỏi 3/50 câu hôm nay')).toBeTruthy();
  await fireEvent.changeText(screen.getByTestId('assistant-input'), 'Tôi có gì chờ duyệt?');
  await fireEvent.press(screen.getByTestId('assistant-send'));
  expect(await screen.findByText('Bạn có 2 hồ sơ chờ duyệt, xem ở /approvals.')).toBeTruthy();
  expect(screen.getByText('Đã tra: việc chờ duyệt')).toBeTruthy();
  expect(await screen.findByText('Đã hỏi 4/50 câu hôm nay')).toBeTruthy();
  expect(bodies).toEqual([{ messages: [{ role: 'user', content: 'Tôi có gì chờ duyệt?' }] }]);
});

it('lỗi máy chủ hiện trong khung chat; câu hỏi lỗi không gửi lại', async () => {
  fail = true;
  await openMe();
  await fireEvent.press(await screen.findByTestId('me-link-assistant'));
  await fireEvent.press(await screen.findByTestId('assistant-suggestion-0'));
  expect(await screen.findByText(/tạm thời không trả lời được/)).toBeTruthy();
  fail = false;
  await fireEvent.changeText(screen.getByTestId('assistant-input'), 'Hỏi lại');
  await fireEvent.press(screen.getByTestId('assistant-send'));
  await screen.findByText('Bạn có 2 hồ sơ chờ duyệt, xem ở /approvals.');
  expect(bodies[1]).toEqual({ messages: [{ role: 'user', content: 'Hỏi lại' }] });
});

it('trợ lý tắt → không có mục trong tab Cá nhân', async () => {
  enabled = false;
  await openMe();
  await screen.findByTestId('me-link-profile');
  expect(screen.queryByTestId('me-link-assistant')).toBeNull();
});

it('chỉ gửi 20 tin gần nhất, bắt đầu bằng câu hỏi', () => {
  const history = Array.from({ length: 25 }, (_, i) => ({ role: (i % 2 === 0 ? 'user' : 'assistant') as 'user' | 'assistant', content: `m${i}` }));
  const sent = conversationToSend(history);
  expect(sent.length).toBeLessThanOrEqual(20);
  expect(sent[0].role).toBe('user');
  expect(sent.at(-1)).toEqual({ role: 'user', content: 'm24' });
});
