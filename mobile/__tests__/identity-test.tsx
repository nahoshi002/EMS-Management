import { fireEvent, renderRouter, screen, waitFor } from 'expo-router/testing-library';
import { looksLikeCccd, qrName } from '@/lib/identity';

/**
 * Xác thực CCCD trên app (bước 6 – chủ dự án chốt 2026-12-06; Android và iOS dùng chung luồng): camera sau quét QR trong lúc chụp hai mặt thẻ,
 * chỉ nhận chuỗi trông như CCCD; gửi multipart (front, back, qr, updateProfile) rồi trình duyệt ngay. Dữ liệu giả, không dùng thẻ thật.
 */
// eslint-disable-next-line @typescript-eslint/no-require-imports
const scan = (data: string) => (require('expo-camera') as { __scan: (d: string) => void }).__scan(data);

const QR = '001090000001||Nguyễn Văn Thử|01051990|Nam|Số 1 Đường Thử|15082021';
type Call = { method: string; path: string; form: Record<string, unknown> | null };
const calls: Call[] = [];
const json = (data: unknown, code = 200) => new Response(JSON.stringify(data), { status: code, headers: { 'Content-Type': 'application/json' } });
const request = { request: { id: 'cr9', status: 'Draft', createdAt: '2026-12-06T00:00:00Z', reason: 'Xác thực căn cước công dân.', rowVersion: 'AA==' },
  employeeCode: 'NV01', employeeName: 'Nguyễn Văn A', items: [], needsEvidence: true, evidenceFileName: 'cccd.jpg', identityCheck: true, rowVersion: 'AA==' };

const routes: Record<string, () => unknown> = {
  'POST /api/v1/Auth/Dev-Token': () => ({ accessToken: 'tok', tokenType: 'Bearer', expiresAt: new Date(Date.now() + 3_600_000).toISOString() }),
  'GET /api/v1/Me': () => ({ userId: 'u1', companyId: 'c1', loginName: 'nhanvien', type: 'Employee', employeeId: 'e1', permissions: [], language: 'vi', theme: 'light' }),
  'GET /api/v1/Me/Dashboard': () => ({ generatedAt: '2026-12-06T00:00:00Z', failedModules: [], widgets: [] }),
  'GET /api/v1/Notification': () => ({ items: [], pageNumber: 1, pageSize: 20, totalCount: 0 }),
  'GET /api/v1/Notification/Summary': () => ({ unread: 0, categories: [] }),
  'GET /api/v1/Mobile_Punch/Mine': () => [],
  'GET /api/v1/Document_Read_Requirement/Mine': () => [],
  'GET /api/v1/Document_Assignment/Mine': () => [],
  'GET /api/v1/My_Profile': () => ({
    employee: { id: 'e1', code: 'NV01', name: 'Nguyễn Văn A', birthDate: '1990-01-02', email: null, phone: null, identityNumber: '001090000001',
      status: 'Active', rowVersion: 'AA==' },
    assignments: [], contracts: [], decisions: [], credentials: [], probations: [], changeRequests: [],
  }),
  'POST /api/v1/Employee_Change_Request/Identity': () => ({
    id: 'ic1', changeRequestId: 'cr9', employeeId: 'e1', source: 'App_Scan', qrRead: true, number: '001090000001', oldNumber: null, name: 'Nguyễn Văn Thử',
    birthDate: '1990-05-01', sex: 'Nam', address: 'Số 1 Đường Thử', issueDate: '2021-08-15', status: 'Pending', createdAt: '2026-12-06T00:00:00Z', verifiedAt: null,
    differences: [{ field: 'Name', profileValue: 'Nguyễn Văn A', cardValue: 'Nguyễn Văn Thử' }], canViewImages: true, request,
  }),
  'POST /api/v1/Employee_Change_Request/cr9/Submit': () => ({ id: 'wf9' }),
};

/** FormData của React Native giữ các phần ở `_parts`. */
function formOf(body: unknown): Record<string, unknown> | null {
  const parts = (body as { _parts?: [string, unknown][] } | undefined)?._parts;
  return parts ? Object.fromEntries(parts) : null;
}

const nodeFormData = globalThis.FormData;
beforeAll(() => {
  globalThis.FormData = jest.requireActual('react-native/Libraries/Network/FormData').default;
});
afterAll(() => {
  globalThis.FormData = nodeFormData;
});

beforeEach(() => {
  calls.length = 0;
  globalThis.fetch = jest.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const isRequest = typeof input === 'object' && 'method' in (input as object);
    const url = new URL(isRequest ? (input as Request).url : String(input));
    const method = isRequest ? (input as Request).method : (init?.method ?? 'GET');
    calls.push({ method, path: url.pathname, form: isRequest ? null : formOf(init?.body) });
    const handler = routes[`${method} ${url.pathname}`];
    return handler ? json(handler(), method === 'POST' && url.pathname.endsWith('/Identity') ? 201 : 200) : json({ title: 'Not mocked' }, 404);
  }) as unknown as typeof fetch;
});

async function openRequests() {
  await renderRouter('./src/app', { initialUrl: '/' });
  await fireEvent.changeText(await screen.findByLabelText('Địa chỉ máy chủ'), '192.168.1.10:5080');
  await fireEvent.changeText(screen.getByLabelText('Tên đăng nhập'), 'nhanvien');
  await fireEvent.press(screen.getByRole('button', { name: 'Đăng nhập nhanh (Dev-Token)' }));
  await screen.findByText('Xin chào, nhanvien', {}, { timeout: 5000 });
  await fireEvent.press(screen.getByText('Cá nhân'));
  await fireEvent.press(await screen.findByTestId('me-link-requests'));
}

it('quét QR khi chụp (bỏ qua mã không phải CCCD), chụp hai mặt, gửi multipart rồi trình duyệt; hiện chỗ khác với hồ sơ', async () => {
  await openRequests();
  await fireEvent.press(await screen.findByTestId('id-start'));
  expect(await screen.findByText('Chụp MẶT TRƯỚC thẻ')).toBeTruthy();
  expect(screen.getByText('Đang tìm mã QR trên thẻ…')).toBeTruthy();
  await waitFor(() => scan('https://vi-du.vn/khong-phai-cccd'));
  expect(screen.getByText('Đang tìm mã QR trên thẻ…')).toBeTruthy(); // mã khác bị bỏ qua
  await waitFor(() => scan(QR));
  expect(await screen.findByText('Đã đọc QR: Nguyễn Văn Thử')).toBeTruthy();

  await fireEvent.press(screen.getByTestId('id-shutter'));
  expect(await screen.findByText('Chụp MẶT SAU thẻ')).toBeTruthy();
  await fireEvent.press(screen.getByTestId('id-shutter'));
  expect(await screen.findByText('Đã đọc mã QR trên thẻ.')).toBeTruthy();
  expect(screen.getByLabelText('Mặt trước')).toBeTruthy();

  await fireEvent.press(screen.getByTestId('id-send'));
  expect(await screen.findByText('Đã gửi xác thực CCCD để Nhân sự duyệt.')).toBeTruthy();
  expect(screen.getByText('Họ tên: Nguyễn Văn A → Nguyễn Văn Thử')).toBeTruthy();
  const post = calls.find((c) => c.path === '/api/v1/Employee_Change_Request/Identity')!;
  expect(post.form).toMatchObject({ qr: QR, updateProfile: 'true', front: { type: 'image/jpeg', name: 'front.jpg' }, back: { type: 'image/jpeg', name: 'back.jpg' } });
  expect(calls.filter((c) => c.path === '/api/v1/Employee_Change_Request/cr9/Submit')).toHaveLength(1);
});

it('không quét được QR: vẫn gửi (máy chủ đọc từ ảnh), bỏ chọn sửa hồ sơ → updateProfile=false, không gửi trường qr', async () => {
  await openRequests();
  await fireEvent.press(await screen.findByTestId('id-start'));
  await fireEvent.press(await screen.findByTestId('id-shutter'));
  await screen.findByText('Chụp MẶT SAU thẻ');
  await fireEvent.press(screen.getByTestId('id-shutter'));
  expect(await screen.findByText(/Chưa quét được mã QR/)).toBeTruthy();
  await fireEvent.press(screen.getByTestId('id-update-profile'));
  await fireEvent.press(screen.getByTestId('id-send'));
  await screen.findByText('Đã gửi xác thực CCCD để Nhân sự duyệt.');
  const form = calls.find((c) => c.path === '/api/v1/Employee_Change_Request/Identity')!.form!;
  expect(form.updateProfile).toBe('false');
  expect('qr' in form).toBe(false);
});

describe('lọc chuỗi QR trên máy', () => {
  it('chỉ nhận chuỗi giống CCCD: 12 chữ số, ≥ 7 trường, có họ tên', () => {
    expect(looksLikeCccd(QR)).toBe(true);
    expect(looksLikeCccd(`${QR}|thêm`)).toBe(true); // thẻ 2024 có thể thêm trường
    expect(looksLikeCccd('00109000000||A|01011990|Nam||')).toBe(false); // 11 chữ số
    expect(looksLikeCccd('001090000001||A|01011990|Nam|')).toBe(false); // 6 trường
    expect(looksLikeCccd('001090000001|| |01011990|Nam||')).toBe(false); // thiếu họ tên
    expect(looksLikeCccd(null)).toBe(false);
    expect(qrName(QR)).toBe('Nguyễn Văn Thử');
  });
});
