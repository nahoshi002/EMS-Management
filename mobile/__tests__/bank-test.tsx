import { fireEvent, renderRouter, screen } from 'expo-router/testing-library';
import { maskNumber, validAccountNumber } from '@/lib/bank';

/**
 * Tài khoản nhận lương trên app (bước 7 – chủ dự án chốt 2026-12-06; Android và iOS): xem tài khoản (che số), khai tài khoản → chụp chứng từ (camera sau, một ảnh)
 * → tải chứng từ + trình duyệt; số tài khoản sai bị chặn ngay (B2); tên khác họ tên chỉ cảnh báo (B1). Dữ liệu giả.
 */
type Call = { method: string; path: string; body: unknown; form: Record<string, unknown> | null };
const calls: Call[] = [];
const json = (data: unknown, code = 200) => new Response(JSON.stringify(data), { status: code, headers: { 'Content-Type': 'application/json' } });
const account = (status: string, nameMatches = true) => ({
  id: 'a1', changeRequestId: 'cr7', employeeId: 'e1', bankCode: 'VCB', bankName: 'Vietcombank', number: '0123456789', masked: false, holderName: 'TRAN THI B',
  nameMatches, nameCheck: 'Not_Checked', bankHolderName: null, status, createdAt: '2026-12-06T00:00:00Z', activatedAt: null, deactivatedAt: null,
});

const routes: Record<string, (body: unknown) => unknown> = {
  'POST /api/v1/Auth/Dev-Token': () => ({ accessToken: 'tok', tokenType: 'Bearer', expiresAt: new Date(Date.now() + 3_600_000).toISOString() }),
  'GET /api/v1/Me': () => ({ userId: 'u1', companyId: 'c1', loginName: 'nhanvien', type: 'Employee', employeeId: 'e1', permissions: [], language: 'vi', theme: 'light' }),
  'GET /api/v1/Me/Dashboard': () => ({ generatedAt: '2026-12-06T00:00:00Z', failedModules: [], widgets: [] }),
  'GET /api/v1/Notification': () => ({ items: [], pageNumber: 1, pageSize: 20, totalCount: 0 }),
  'GET /api/v1/Notification/Summary': () => ({ unread: 0, categories: [] }),
  'GET /api/v1/Mobile_Punch/Mine': () => [],
  'GET /api/v1/Document_Read_Requirement/Mine': () => [],
  'GET /api/v1/Document_Assignment/Mine': () => [],
  'GET /api/v1/My_Profile': () => ({
    employee: { id: 'e1', code: 'NV01', name: 'Nguyễn Văn A', birthDate: null, email: null, phone: null, identityNumber: null, status: 'Active', rowVersion: 'AA==' },
    assignments: [], contracts: [], decisions: [], credentials: [], probations: [], changeRequests: [],
  }),
  'GET /api/v1/My_Profile/Bank_Account': () => [{ ...account('Active'), id: 'a0', number: '9876543210', bankCode: 'BIDV', bankName: 'BIDV' }],
  'GET /api/v1/Bank': () => [
    { code: 'VBA', name: 'Agribank', shortName: 'Agribank', bin: '970405', connectionMode: 'Off', canInquireName: false, canSubmit: false, problem: null },
    { code: 'VCB', name: 'Vietcombank', shortName: 'Vietcombank', bin: '970436', connectionMode: 'Simulator', canInquireName: true, canSubmit: true, problem: null },
  ],
  'POST /api/v1/Employee_Change_Request/Bank_Account': () => account('Pending', false),
  'POST /api/v1/Employee_Change_Request/cr7/Evidence': () => ({}),
  'POST /api/v1/Employee_Change_Request/cr7/Submit': () => ({ id: 'wf7' }),
};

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
    let body: unknown;
    if (isRequest && method !== 'GET') {
      const text = await (input as Request).text();
      body = text ? JSON.parse(text) : undefined;
    }
    calls.push({ method, path: url.pathname, body, form: isRequest ? null : formOf(init?.body) });
    const handler = routes[`${method} ${url.pathname}`];
    return handler ? json(handler(body), method === 'POST' && url.pathname.endsWith('/Bank_Account') ? 201 : 200) : json({ title: 'Not mocked' }, 404);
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

it('xem tài khoản đã che số; khai tài khoản mới → cảnh báo tên → chụp chứng từ → tải chứng từ + trình duyệt', async () => {
  await openRequests();
  expect(await screen.findByText('BIDV ••••3210')).toBeTruthy();
  await fireEvent.press(screen.getByTestId('bank-add'));
  await fireEvent.press(await screen.findByTestId('bank-VCB'));
  await fireEvent.changeText(screen.getByTestId('bank-number'), '01234A');
  await fireEvent.changeText(screen.getByTestId('bank-holder'), 'Trần Thị B');
  await fireEvent.press(screen.getByTestId('bank-declare'));
  expect(await screen.findByText('Số tài khoản chỉ gồm chữ số, dài 6–19 số.')).toBeTruthy(); // B2: chặn trên máy, không gọi API
  expect(calls.some((c) => c.path.endsWith('/Bank_Account') && c.method === 'POST')).toBe(false);

  await fireEvent.changeText(screen.getByTestId('bank-number'), '0123456789');
  await fireEvent.press(screen.getByTestId('bank-declare'));
  expect(await screen.findByText(/Tên chủ tài khoản khác họ tên của bạn/)).toBeTruthy(); // B1: chỉ cảnh báo
  expect(calls.find((c) => c.path === '/api/v1/Employee_Change_Request/Bank_Account')!.body)
    .toEqual({ bankCode: 'VCB', accountNumber: '0123456789', holderName: 'Trần Thị B', reason: null });

  await fireEvent.press(screen.getByTestId('bank-shoot'));
  expect(await screen.findByText(/Thẻ ngân hàng hoặc trang sao kê/)).toBeTruthy(); // camera chế độ một chứng từ
  await fireEvent.press(screen.getByTestId('id-shutter'));
  expect(await screen.findByText('Đã gửi tài khoản nhận lương để Nhân sự duyệt.')).toBeTruthy();
  const evidence = calls.find((c) => c.path === '/api/v1/Employee_Change_Request/cr7/Evidence')!;
  expect(evidence.form).toMatchObject({ file: { type: 'image/jpeg', name: 'file.jpg' } });
  expect(calls.filter((c) => c.path === '/api/v1/Employee_Change_Request/cr7/Submit')).toHaveLength(1);
});

describe('hàm thuần', () => {
  it('che số tài khoản và kiểm số tài khoản như máy chủ', () => {
    expect(maskNumber('0123456789')).toBe('••••6789');
    expect(maskNumber('123')).toBe('••••');
    expect([validAccountNumber('123456'), validAccountNumber('12345'), validAccountNumber('1'.repeat(20)), validAccountNumber('12345a')])
      .toEqual([true, false, false, false]);
  });
});
