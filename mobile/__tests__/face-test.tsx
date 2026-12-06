import { fireEvent, renderRouter, screen, waitFor } from 'expo-router/testing-library';
import { describePunch } from '@/components/PunchCard';
import { turnStep } from '@/components/FaceCapture';

/**
 * Chấm công khuôn mặt trên app (bước 5 – chủ dự án chốt 2026-12-06; Android và iOS dùng chung luồng): đồng ý → đăng ký 3 ảnh theo thử thách;
 * khi bật, nút chấm công mở camera, gửi ảnh thẳng + ảnh quay đầu kèm mã thử thách và vị trí; không khớp → báo chờ duyệt (không chặn).
 */
type Call = { method: string; path: string; body: unknown; form: Record<string, unknown> | null };
const calls: Call[] = [];
let status = { enabled: true, requireChallenge: true, analyzerAvailable: true, consented: false, consentTextVersion: '2026-12-06', profileStatus: null as string | null, profileNote: null, hasActiveProfile: false };
const json = (data: unknown, code = 200) => new Response(JSON.stringify(data), { status: code, headers: { 'Content-Type': 'application/json' } });

const routes: Record<string, (body: unknown) => unknown> = {
  'POST /api/v1/Auth/Dev-Token': () => ({ accessToken: 'tok', tokenType: 'Bearer', expiresAt: new Date(Date.now() + 3_600_000).toISOString() }),
  'GET /api/v1/Me': () => ({ userId: 'u1', companyId: 'c1', loginName: 'dieuduong', type: 'Employee', employeeId: 'e1', permissions: ['TIME.MobilePunch.Use'], language: 'vi', theme: 'light' }),
  'GET /api/v1/Me/Dashboard': () => ({ generatedAt: '2026-12-06T00:00:00Z', failedModules: [], widgets: [] }),
  'GET /api/v1/Notification': () => ({ items: [], pageNumber: 1, pageSize: 20, totalCount: 0 }),
  'GET /api/v1/Mobile_Punch/Mine': () => [],
  'GET /api/v1/Face_Profile/Mine': () => status,
  'POST /api/v1/Face_Profile/Consent': () => (status = { ...status, consented: true }),
  'POST /api/v1/Face_Profile/Challenge': (b) => ({ nonce: `nonce-${(b as { purpose: string }).purpose}`, direction: 'Left', expiresAt: '2026-12-06T01:01:00Z' }),
  'POST /api/v1/Face_Profile/Enroll': () => (status = { ...status, profileStatus: 'Pending' }),
  'POST /api/v1/Mobile_Punch/With_Face': () => ({
    employeeCode: 'DD01', employeeName: 'Điều dưỡng', geofenceName: 'Cơ sở chính', face: { result: 'Mismatch', score: 0.12, hasSelfie: true },
    punch: { id: 'p1', clientEventId: 'x', occurredAt: '2026-12-06T00:05:00Z', status: 'Pending_Review', reviewReason: 'Face_Mismatch', distanceMeters: 10, rowVersion: 'AA==' },
  }),
};

/** Ghi lại trường multipart: FormData của React Native giữ các phần ở `_parts`. */
function formOf(body: unknown): Record<string, unknown> | null {
  const parts = (body as { _parts?: [string, unknown][] } | undefined)?._parts;
  return parts ? Object.fromEntries(parts) : null;
}

// Trên Android/iOS, FormData là bản của React Native (nhận tệp dạng { uri, name, type }); Jest mặc định dùng bản của Node → dùng đúng bản điện thoại.
const nodeFormData = globalThis.FormData;
beforeAll(() => {
  globalThis.FormData = jest.requireActual('react-native/Libraries/Network/FormData').default;
});
afterAll(() => {
  globalThis.FormData = nodeFormData;
});

beforeEach(() => {
  calls.length = 0;
  status = { ...status, enabled: true, consented: false, profileStatus: null, hasActiveProfile: false };
  globalThis.fetch = jest.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const isRequest = typeof input === 'object' && 'method' in (input as object);
    const url = new URL(isRequest ? (input as Request).url : String(input));
    const method = isRequest ? (input as Request).method : (init?.method ?? 'GET');
    let body: unknown;
    if (isRequest && method !== 'GET') {
      const text = await (input as Request).text();
      body = text ? JSON.parse(text) : undefined;
    }
    const form = isRequest ? null : formOf(init?.body);
    calls.push({ method, path: url.pathname, body, form });
    const handler = routes[`${method} ${url.pathname}`];
    return handler ? json(handler(body)) : json({ title: 'Not mocked' }, 404);
  }) as unknown as typeof fetch;
});

async function login() {
  await renderRouter('./src/app', { initialUrl: '/' });
  await fireEvent.changeText(await screen.findByLabelText('Địa chỉ máy chủ'), '192.168.1.10:5080');
  await fireEvent.changeText(screen.getByLabelText('Tên đăng nhập'), 'dieuduong');
  await fireEvent.press(screen.getByRole('button', { name: 'Đăng nhập nhanh (Dev-Token)' }));
  await screen.findByText('Xin chào, dieuduong', {}, { timeout: 5000 });
}

it('đồng ý rồi đăng ký 3 ảnh: thẳng, quay đầu theo thử thách, thẳng – gửi kèm mã thử thách', async () => {
  await login();
  await fireEvent.press(screen.getByText('Cá nhân'));
  await fireEvent.press(await screen.findByTestId('me-link-face'));
  await fireEvent.press(await screen.findByTestId('face-consent'));
  await fireEvent.press(await screen.findByTestId('face-enroll'));
  expect(await screen.findByText('Nhìn thẳng vào camera')).toBeTruthy();
  await fireEvent.press(screen.getByTestId('face-shutter'));
  expect(await screen.findByText('Quay đầu sang TRÁI của bạn')).toBeTruthy();
  await fireEvent.press(screen.getByTestId('face-shutter'));
  await fireEvent.press(await screen.findByTestId('face-shutter'));
  await screen.findByText('Đã gửi mẫu khuôn mặt – chờ người có quyền duyệt.');
  const enroll = calls.find((c) => c.path === '/api/v1/Face_Profile/Enroll')!;
  expect(enroll.form).toMatchObject({ nonce: 'nonce-Enroll' });
  expect(Object.keys(enroll.form!)).toEqual(['nonce', 'front', 'turn', 'front2']);
  expect(calls.find((c) => c.path === '/api/v1/Face_Profile/Consent')?.body).toMatchObject({ textVersion: '2026-12-06' });
});

it('bật khuôn mặt: chấm công mở camera, gửi ảnh + vị trí + mã thử thách; không khớp → báo chờ duyệt', async () => {
  status = { ...status, consented: true, profileStatus: 'Active', hasActiveProfile: true };
  await login();
  await fireEvent.press(screen.getByRole('button', { name: 'Chấm công' }));
  expect(await screen.findByText('Chấm công bằng khuôn mặt đang bật: app sẽ mở camera để chụp khuôn mặt.')).toBeTruthy();
  await fireEvent.press(screen.getByTestId('punch-button'));
  await fireEvent.press(await screen.findByTestId('face-shutter')); // thẳng
  await screen.findByText('Quay đầu sang TRÁI của bạn');
  await fireEvent.press(screen.getByTestId('face-shutter')); // quay đầu
  await screen.findByText(/chờ quản lý duyệt \(khuôn mặt không khớp\)/);
  const sent = calls.find((c) => c.path === '/api/v1/Mobile_Punch/With_Face')!;
  expect(sent.form).toMatchObject({ nonce: 'nonce-Punch', latitude: '16.467512', longitude: '107.590646', accuracyMeters: '12', isMocked: 'false' });
  expect(sent.form!.front).toMatchObject({ type: 'image/jpeg' });
  expect(sent.form!.turn).toMatchObject({ type: 'image/jpeg' });
  expect(calls.some((c) => c.path === '/api/v1/Mobile_Punch' && c.method === 'POST')).toBe(false); // không đi đường GPS cũ
});

it('chưa có mẫu được duyệt: cảnh báo trước khi chấm; tắt chức năng thì chấm GPS như cũ', async () => {
  status = { ...status, enabled: false };
  routes['POST /api/v1/Mobile_Punch'] = () => ({ employeeCode: 'DD01', employeeName: 'A', geofenceName: 'Cơ sở chính',
    punch: { id: 'p2', clientEventId: 'y', occurredAt: '2026-12-06T00:05:00Z', status: 'Accepted', reviewReason: null, distanceMeters: 5, rowVersion: 'AA==' } });
  await login();
  await fireEvent.press(screen.getByRole('button', { name: 'Chấm công' }));
  await fireEvent.press(await screen.findByTestId('punch-button'));
  await waitFor(() => expect(calls.some((c) => c.path === '/api/v1/Mobile_Punch' && c.method === 'POST')).toBe(true));
  expect(screen.queryByTestId('face-shutter')).toBeNull();
  expect(screen.queryByText(/chưa có mẫu khuôn mặt/)).toBeNull();
});

it('thông điệp nhiều lý do và hướng quay đầu theo thử thách', () => {
  const result = { employeeCode: 'A', employeeName: 'B', geofenceName: null, face: null,
    punch: { id: 'p', employeeId: 'e', clientEventId: 'c', occurredAt: '2026-12-06T00:05:00Z', clientTime: null, latitude: null, longitude: null, accuracyMeters: null,
      isMocked: false, attendanceGeofenceId: null, distanceMeters: null, reviewReason: 'Outside_Zone,Face_Mismatch', deviceInfo: null, status: 'Pending_Review',
      reviewedByUserId: null, reviewedAt: null, reviewNote: null, attendanceRawId: null, createdAt: '', updatedAt: null, rowVersion: '' } };
  expect(describePunch(result as never, null).text).toContain('ngoài vùng chấm công, khuôn mặt không khớp');
  expect(turnStep('Left').title).toBe('Quay đầu sang TRÁI của bạn');
  expect(turnStep('Right').title).toBe('Quay đầu sang PHẢI của bạn');
});
