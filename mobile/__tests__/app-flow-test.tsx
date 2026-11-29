import { fireEvent, renderRouter, screen, waitFor } from 'expo-router/testing-library';

/**
 * Luồng chính của app trên router thật (src/app) với API giả lập: đăng nhập Dev-Token → trang chủ theo quyền → chấm công GPS trong vùng (Accepted)
 * và ngoài vùng (chờ duyệt) → đăng xuất ngừng đẩy thông báo.
 */
type Handler = (req: Request, body: unknown) => unknown;
const calls: { method: string; path: string; body: unknown }[] = [];
let punchStatus: 'Accepted' | 'Pending_Review' = 'Accepted';

const json = (data: unknown, status = 200) => new Response(JSON.stringify(data), { status, headers: { 'Content-Type': 'application/json' } });
const page = (items: unknown[] = []) => ({ items, pageNumber: 1, pageSize: 20, totalCount: items.length });

const routes: Record<string, Handler> = {
  'POST /api/v1/Auth/Dev-Token': () => ({ accessToken: 'tok', tokenType: 'Bearer', expiresAt: new Date(Date.now() + 3_600_000).toISOString() }),
  'GET /api/v1/Me': () => ({ userId: 'u1', companyId: 'c1', loginName: 'dieuduong', type: 'Employee', employeeId: 'e1',
    permissions: ['TIME.MobilePunch.Use', 'TIME.LeaveRequest.Create', 'DOC.Document.Read'] }),
  'GET /api/v1/Me/Dashboard': () => ({ generatedAt: '2026-11-14T00:00:00Z', failedModules: [], widgets: [
    { key: 'EML.My_Unread_Notifications', group: 'Me', value: 3, severity: 'Info', link: null },
    { key: 'HR.Headcount', group: 'HR', value: 500, severity: 'Info', link: null },
  ] }),
  'GET /api/v1/Notification': () => page(),
  'GET /api/v1/Mobile_Punch/Mine': () => [],
  'POST /api/v1/Mobile_Punch': (_, body) => ({
    employeeCode: 'DD01', employeeName: 'Điều dưỡng', geofenceName: punchStatus === 'Accepted' ? 'Cơ sở chính' : null,
    punch: { id: 'p1', clientEventId: (body as { clientEventId: string }).clientEventId, occurredAt: '2026-11-14T00:05:00Z', status: punchStatus,
      reviewReason: punchStatus === 'Accepted' ? null : 'Outside_Zone', distanceMeters: 12, rowVersion: 'AA==' },
  }),
  'POST /api/v1/Mobile_Device/Unregister': () => ({ registered: false, pushEnabled: true }),
};

beforeEach(() => {
  calls.length = 0;
  punchStatus = 'Accepted';
  globalThis.fetch = jest.fn(async (input: RequestInfo | URL) => {
    const req = input as Request;
    const url = new URL(req.url);
    const text = req.method === 'GET' ? '' : await req.text();
    const body = text ? JSON.parse(text) : undefined;
    calls.push({ method: req.method, path: url.pathname, body });
    const handler = routes[`${req.method} ${url.pathname}`];
    return handler ? json(handler(req, body)) : json({ title: 'Not mocked' }, 404);
  }) as unknown as typeof fetch;
});

async function login() {
  await renderRouter('./src/app', { initialUrl: '/' });
  const user = await screen.findByLabelText('Tên đăng nhập');
  await fireEvent.changeText(screen.getByLabelText('Địa chỉ máy chủ'), '192.168.1.10:5080');
  await fireEvent.changeText(user, 'dieuduong');
  await fireEvent.press(screen.getByRole('button', { name: 'Đăng nhập nhanh (Dev-Token)' })); // nút "Đăng nhập" chính là OIDC (KT-01)
  await waitFor(() => expect(calls.map((c) => c.path)).toContain('/api/v1/Me'), { timeout: 5000 });
  await screen.findByText('Xin chào, dieuduong', {}, { timeout: 5000 });
}

it('đăng nhập Dev-Token, trang chủ chỉ hiện thao tác và ô "của tôi" theo quyền', async () => {
  await login();
  const token = calls.find((c) => c.path === '/api/v1/Auth/Dev-Token');
  expect(token?.body).toEqual({ companyCode: 'NAH', loginName: 'dieuduong' });
  expect(screen.getByRole('button', { name: 'Chấm công' })).toBeTruthy(); // nút nhanh (có quyền)
  expect(screen.queryByText('Phiếu lương')).toBeNull(); // không có PAY.Payslip.Read
  expect(await screen.findByTestId('widget-EML.My_Unread_Notifications')).toBeTruthy();
  expect(screen.queryByTestId('widget-HR.Headcount')).toBeNull(); // không thuộc nhóm "Việc của tôi"
});

it('chấm công trong vùng → đã nhận; ngoài vùng → chờ duyệt kèm lý do; gửi kèm toạ độ GPS', async () => {
  await login();
  await fireEvent.press(screen.getByRole('button', { name: 'Chấm công' }));
  await fireEvent.press(await screen.findByTestId('punch-button'));
  await screen.findByText('Đã chấm công lúc 07:05 tại Cơ sở chính.');
  const sent = calls.find((c) => c.method === 'POST' && c.path === '/api/v1/Mobile_Punch')?.body as Record<string, unknown>;
  expect(sent).toMatchObject({ latitude: 16.467512, longitude: 107.590646, accuracyMeters: 12, isMocked: false });
  expect(typeof sent.clientEventId).toBe('string');

  punchStatus = 'Pending_Review';
  await fireEvent.press(screen.getByTestId('punch-button'));
  await screen.findByText(/chờ quản lý duyệt \(ngoài vùng chấm công\)/);
  const ids = calls.filter((c) => c.method === 'POST' && c.path === '/api/v1/Mobile_Punch').map((c) => (c.body as { clientEventId: string }).clientEventId);
  expect(new Set(ids).size).toBe(2); // mỗi lượt một mã riêng
});

it('mất mạng: lượt được giữ lại và gửi lại đúng mã cũ', async () => {
  await login();
  await fireEvent.press(screen.getByRole('button', { name: 'Chấm công' }));
  const original = globalThis.fetch;
  globalThis.fetch = jest.fn(async (input: RequestInfo | URL) => {
    const req = input as Request;
    if (req.method === 'POST' && new URL(req.url).pathname === '/api/v1/Mobile_Punch') throw new TypeError('Network request failed');
    return original(input);
  }) as unknown as typeof fetch;
  await fireEvent.press(await screen.findByTestId('punch-button'));
  await screen.findByText(/Mất kết nối: lượt chấm đã được giữ lại/);
  await screen.findByText('Gửi lại');

  globalThis.fetch = original;
  await fireEvent.press(screen.getByText('Gửi lại'));
  await screen.findByText('Đã chấm công lúc 07:05 tại Cơ sở chính.');
  await waitFor(() => expect(screen.queryByText('Gửi lại')).toBeNull());
});

it('việc của tôi: mở tệp văn bản cần đọc (tải kèm token, mở trình xem) rồi xác nhận đã đọc', async () => {
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const { File } = require('expo-file-system') as { File: { downloadFileAsync: jest.Mock; preview: jest.Mock } };
  routes['GET /api/v1/Document_Read_Requirement/Mine'] = () => [{ requirementId: 'r1', documentId: 'd1', documentCode: 'QT-01', documentName: 'Quy trình rửa tay',
    documentVersionId: 'abcdef12-0000-0000-0000-000000000001', versionNumber: 2, dueDate: null, fileName: 'quy-trinh.pdf', mimeType: 'application/pdf', sizeBytes: 2048 }];
  routes['GET /api/v1/Document_Assignment/Mine'] = () => [];
  routes['POST /api/v1/Document_Version/abcdef12-0000-0000-0000-000000000001/Read'] = () => ({ id: 'x' });
  await login();
  await fireEvent.press(screen.getByText('Việc của tôi'));
  await fireEvent.press(await screen.findByText('Mở tệp: quy-trinh.pdf (2 KB)'));
  await waitFor(() => expect(File.preview).toHaveBeenCalled());
  const [url, target, options] = File.downloadFileAsync.mock.calls[0];
  expect(url).toBe('http://192.168.1.10:5080/api/v1/Document_Version/abcdef12-0000-0000-0000-000000000001/Download');
  expect(options).toEqual({ headers: { Authorization: 'Bearer tok' }, idempotent: true });
  expect(target.uri).toBe('file:///cache/ems-documents/abcdef12-quy-trinh.pdf');
  expect(File.preview.mock.calls[0][1]).toEqual({ title: 'quy-trinh.pdf', mimeType: 'application/pdf' });

  await fireEvent.press(screen.getByText('Xác nhận đã đọc'));
  await screen.findByText('Đã xác nhận đọc văn bản.');
});

it('KT-01: "Đăng nhập" mở trang đăng nhập EMS (OIDC), vào trang chủ với token OIDC; đăng xuất khỏi cả máy chủ', async () => {
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const AuthSession = require('expo-auth-session') as { AuthRequest: jest.Mock; exchangeCodeAsync: jest.Mock };
  // eslint-disable-next-line @typescript-eslint/no-require-imports
  const WebBrowser = require('expo-web-browser') as { openAuthSessionAsync: jest.Mock };
  AuthSession.AuthRequest.mockImplementation((config: object) => ({
    ...config, codeVerifier: 'v', promptAsync: jest.fn(async () => ({ type: 'success', params: { code: 'c' } })),
  }));
  AuthSession.exchangeCodeAsync.mockResolvedValue({
    accessToken: 'oidc-at', refreshToken: 'oidc-rt', idToken: 'oidc-it', expiresIn: 3600, issuedAt: Math.floor(Date.now() / 1000),
  });
  const original = globalThis.fetch;
  const auth: string[] = [];
  globalThis.fetch = jest.fn(async (input: RequestInfo | URL) => {
    auth.push((input as Request).headers.get('Authorization') ?? '');
    return original(input);
  }) as unknown as typeof fetch;

  await renderRouter('./src/app', { initialUrl: '/' });
  await fireEvent.changeText(await screen.findByLabelText('Địa chỉ máy chủ'), '192.168.1.10:5080');
  await fireEvent.press(screen.getByRole('button', { name: 'Đăng nhập' }));
  await screen.findByText('Xin chào, dieuduong', {}, { timeout: 5000 });
  expect(calls.map((c) => c.path)).not.toContain('/api/v1/Auth/Dev-Token');
  expect(auth).toContain('Bearer oidc-at');

  await fireEvent.press(screen.getByText('Cá nhân'));
  await fireEvent.press(await screen.findByRole('button', { name: 'Đăng xuất' }));
  // Rà soát app 2026-11-22: đăng xuất hỏi lại trước (tránh bấm nhầm trên máy dùng chung) → bấm nút xác nhận.
  await fireEvent.press(await screen.findByTestId('logout-confirm'));
  await waitFor(() => expect(WebBrowser.openAuthSessionAsync).toHaveBeenCalled());
  const [url, redirect] = WebBrowser.openAuthSessionAsync.mock.calls[0] as [string, string];
  expect(url).toMatch(/^http:\/\/192\.168\.1\.10:5080\/connect\/endsession\?client_id=ems-mobile&/);
  expect(new URL(url).searchParams.get('id_token_hint')).toBe('oidc-it');
  expect(redirect).toBe('emsnah://auth/logout');
  await screen.findByRole('button', { name: 'Đăng nhập' });
  globalThis.fetch = original;
});

it('đơn nghỉ của tôi: đơn đã trình (máy chủ vẫn để Nháp) hiện "Chờ duyệt", đơn đã duyệt đang xin hủy hiện "Chờ duyệt hủy"', async () => {
  const me = routes['GET /api/v1/Me'];
  routes['GET /api/v1/Me'] = () => ({ ...(me(new Request('http://x'), undefined) as object), permissions: ['TIME.LeaveRequest.Create', 'TIME.LeaveRequest.Read'] });
  routes['GET /api/v1/Leave_Request/Balance'] = () => [];
  const leave = (id: string, status: string, pendingApproval: boolean, pendingCancellation: boolean) => ({ id, employeeId: 'e1', type: 'Annual',
    startAt: '2026-11-20T01:00:00Z', endAt: '2026-11-20T10:00:00Z', reason: null, status, createdAt: '2026-11-14T00:00:00Z', updatedAt: null,
    rowVersion: 'AA==', pendingApproval, pendingCancellation });
  routes['GET /api/v1/Leave_Request'] = () => page([leave('l1', 'Draft', true, false), leave('l2', 'Draft', false, false), leave('l3', 'Approved', false, true)]);
  try {
    await login();
    await fireEvent.press(screen.getByRole('button', { name: 'Xin nghỉ' }));
    expect(await screen.findByText('Chờ duyệt')).toBeTruthy();
    expect(screen.getByText('Nháp')).toBeTruthy();
    expect(screen.getByText('Chờ duyệt hủy')).toBeTruthy();
  } finally {
    routes['GET /api/v1/Me'] = me;
  }
});

it('thông báo: nhóm + chưa đọc nổi bật; ✓ đánh dấu đã đọc; lọc nhóm gửi Category; đọc cả nhóm; chạm mở màn liên quan', async () => {
  const n = (id: string, category: string, readAt: string | null) => ({
    id, sourceType: category, sourceId: 's', title: `Thông báo ${id}`, createdAt: new Date(Date.now() - 5 * 60_000).toISOString(), readAt, rowVersion: 'AA==', category,
  });
  routes['GET /api/v1/Notification/Summary'] = () => ({ unread: 2, unreadByCategory: { Case: 0, Document: 1, Personnel: 0, Schedule: 1, Equipment: 0, Other: 0 } });
  routes['GET /api/v1/Notification'] = () => page([n('n1', 'Document', null), n('n2', 'Schedule', null), n('n3', 'Document', '2026-11-22T00:00:00Z')]);
  routes['POST /api/v1/Notification/n1/Read'] = () => n('n1', 'Document', '2026-11-22T01:00:00Z');
  routes['POST /api/v1/Notification/Read_All'] = () => 1;
  await login();
  await fireEvent.press(screen.getAllByText('Thông báo')[0]);
  await screen.findByText('Thông báo · 2 chưa đọc');
  // Danh sách tải sau số đếm (tab cũng gọi Summary) → chờ danh sách.
  expect(await screen.findByText('Văn bản · 5 phút trước')).toBeTruthy();
  expect(screen.getByText('Văn bản · 5 phút trước · Đã đọc')).toBeTruthy(); // đã đọc ghi rõ, không chỉ dựa vào màu

  const listLoads = () => calls.filter((c) => c.method === 'GET' && c.path === '/api/v1/Notification').length;
  const loadsBefore = listLoads();
  await fireEvent.press(screen.getByTestId('notification-read-n1')); // nút ✓: chỉ đánh dấu đã đọc, không rời màn
  await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/Notification/n1/Read')).toBe(true));
  // Tối ưu 2026-11-29: mục cập nhật ngay trong bộ nhớ (hết nút ✓), không tải lại danh sách.
  await waitFor(() => expect(screen.queryByTestId('notification-read-n1')).toBeNull());
  expect(listLoads()).toBe(loadsBefore);

  await fireEvent.press(screen.getByTestId('notification-category-Document'));
  await waitFor(() => expect(screen.getByText('Đọc cả nhóm')).toBeTruthy());
  await fireEvent.press(screen.getByTestId('notification-mark-all'));
  await waitFor(() => expect(calls.some((c) => c.method === 'POST' && c.path === '/api/v1/Notification/Read_All')).toBe(true));
  const urls = (globalThis.fetch as jest.Mock).mock.calls.map(([r]) => (r as Request).url);
  expect(urls.some((u) => u.includes('/api/v1/Notification?') && u.includes('Category=Document'))).toBe(true);
  expect(urls.some((u) => u.includes('/Notification/Read_All?Category=Document'))).toBe(true);

  // Chạm thông báo văn bản (đã đọc) → mở tab Việc của tôi (văn bản cần đọc / được giao).
  routes['GET /api/v1/Document_Read_Requirement/Mine'] = () => [];
  routes['GET /api/v1/Document_Assignment/Mine'] = () => [];
  await fireEvent.press(await screen.findByTestId('notification-n3'));
  expect(await screen.findByText('Không có văn bản cần đọc.')).toBeTruthy();
});

it('đổi ca: tài khoản chưa gắn nhân viên → thông báo, không văng (L1 – hook trước return sớm)', async () => {
  const me = routes['GET /api/v1/Me'];
  routes['GET /api/v1/Me'] = () => ({ ...(me(new Request('http://x'), undefined) as object), employeeId: null, permissions: ['TIME.ShiftSwap.Create'] });
  routes['GET /api/v1/Shift_Swap_Request/Mine'] = () => [];
  try {
    await login();
    await fireEvent.press(screen.getByRole('button', { name: 'Đổi ca' }));
    expect(await screen.findByText('Tài khoản chưa gắn với hồ sơ nhân viên.')).toBeTruthy();
    expect(calls.some((c) => c.path === '/api/v1/Shift_Assignment')).toBe(false);
  } finally {
    routes['GET /api/v1/Me'] = me;
  }
});

it('đổi ca: đề nghị chờ tôi trả lời hiện ở màn Đổi ca, "Đồng ý" gửi accept kèm If-Match', async () => {
  const me = routes['GET /api/v1/Me'];
  routes['GET /api/v1/Me'] = () => ({ ...(me(new Request('http://x'), undefined) as object), permissions: ['TIME.ShiftSwap.Create'] });
  const swap = {
    request: { id: 'sw1', type: 'Cover', requesterEmployeeId: 'e2', shiftAssignmentId: 'a1', counterpartEmployeeId: 'e1', counterpartAssignmentId: null,
      reason: 'Việc gia đình', respondedAt: null, status: 'Pending_Counterpart', createdAt: '2026-11-20T00:00:00Z', updatedAt: null, rowVersion: 'Rk9P' },
    requesterName: 'Điều dưỡng B', counterpartName: 'Điều dưỡng', requesterShift: { assignmentId: 'a1', workDate: '2026-11-25', shiftCode: 'S', shiftName: 'Ca sáng' },
    counterpartShift: null, iAmRequester: false, iAmCounterpart: true,
  };
  routes['GET /api/v1/Shift_Swap_Request/Mine'] = () => [swap];
  routes['GET /api/v1/Shift_Assignment'] = () => [];
  routes['POST /api/v1/Shift_Swap_Request/sw1/Respond'] = () => ({ ...swap, request: { ...swap.request, status: 'Pending_Approval' } });
  const original = globalThis.fetch;
  const ifMatch: string[] = [];
  globalThis.fetch = jest.fn(async (input: RequestInfo | URL) => {
    ifMatch.push((input as Request).headers.get('If-Match') ?? '');
    return original(input);
  }) as unknown as typeof fetch;
  try {
    await login();
    await fireEvent.press(screen.getByRole('button', { name: 'Đổi ca' }));
    expect(await screen.findByText('Điều dưỡng B đề nghị: Nhờ làm thay')).toBeTruthy();
    await fireEvent.press(screen.getByRole('button', { name: 'Đồng ý' }));
    await screen.findByText('Đã đồng ý – đề nghị chuyển trưởng khoa duyệt.');
    const sent = calls.find((c) => c.method === 'POST' && c.path === '/api/v1/Shift_Swap_Request/sw1/Respond');
    expect(sent?.body).toEqual({ accept: true });
    expect(ifMatch).toContain('"Rk9P"');
  } finally {
    routes['GET /api/v1/Me'] = me;
    globalThis.fetch = original;
  }
});
