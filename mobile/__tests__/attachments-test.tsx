import { fireEvent, renderRouter, screen } from 'expo-router/testing-library';
import { fileStem, needsEmployee, renderNameTemplate } from '@/lib/attachments';

/**
 * Tải tệp đính kèm trên app (TN-12): nơi đính kèm đã cấu hình → chọn nhân viên → tên theo mẫu → chụp trang giấy tờ (camera sau) → lưu; máy chủ trả kết quả
 * tự trình / phát hành và số đã cấp. Nơi chưa cấu hình (204) → báo dùng web; thiếu ảnh → chặn trên máy; không có quyền tạo văn bản → không thấy mục. Dữ liệu giả.
 */
type Call = { method: string; path: string; search: string; form: Record<string, unknown> | null };
const calls: Call[] = [];
const json = (data: unknown, code = 200) => new Response(JSON.stringify(data), { status: code, headers: { 'Content-Type': 'application/json' } });
let permissions = ['DOC.Document.Create', 'HR.Employee.Read'];

const profile = {
  profile: { id: 'p1', companyId: 'c1', context: 'CER.Credential', documentTypeId: 't1', direction: 'Internal', nameTemplate: 'Chứng chỉ – {ma_nv} {ten_nv}', status: 'Active', rowVersion: 'AA==' },
  typeName: 'Chứng chỉ', typeSymbol: 'CC', numberMode: 'Auto', approvalMode: 'Never', rowVersion: 'AA==',
};

const routes: Record<string, () => unknown> = {
  'POST /api/v1/Auth/Dev-Token': () => ({ accessToken: 'tok', tokenType: 'Bearer', expiresAt: new Date(Date.now() + 3_600_000).toISOString() }),
  'GET /api/v1/Me': () => ({ userId: 'u1', companyId: 'c1', loginName: 'vanthu', type: 'Employee', employeeId: 'e9', permissions, language: 'vi', theme: 'light' }),
  'GET /api/v1/Me/Dashboard': () => ({ generatedAt: '2026-12-10T00:00:00Z', failedModules: [], widgets: [] }),
  'GET /api/v1/Notification': () => ({ items: [], pageNumber: 1, pageSize: 20, totalCount: 0 }),
  'GET /api/v1/Notification/Summary': () => ({ unread: 0, categories: [] }),
  'GET /api/v1/Mobile_Punch/Mine': () => [],
  'GET /api/v1/Document_Read_Requirement/Mine': () => [],
  'GET /api/v1/Document_Assignment/Mine': () => [],
  'GET /api/v1/My_Profile': () => ({
    employee: { id: 'e9', code: 'VT01', name: 'Văn thư', birthDate: null, email: null, phone: null, identityNumber: null, status: 'Active', rowVersion: 'AA==' },
    assignments: [], contracts: [], decisions: [], credentials: [], probations: [], changeRequests: [],
  }),
  'GET /api/v1/Document_Attachment_Profile/By_Context/CER.Credential': () => profile,
  'GET /api/v1/Employee': () => ({ items: [{ id: 'e1', code: 'DD01', name: 'Điều dưỡng Một' }], pageNumber: 1, pageSize: 20, totalCount: 1 }),
  'POST /api/v1/Document_Registry/Attachment': () => ({
    entry: { document: { id: 'd1', code: 'VB-0001', name: 'Chứng chỉ – DD01 Điều dưỡng Một' }, detail: { number: '7/CC-BVHN' } },
    outcome: 'Published', message: null, rowVersion: 'AA==',
  }),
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
  permissions = ['DOC.Document.Create', 'HR.Employee.Read'];
  globalThis.fetch = jest.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const isRequest = typeof input === 'object' && 'method' in (input as object);
    const url = new URL(isRequest ? (input as Request).url : String(input));
    const method = isRequest ? (input as Request).method : (init?.method ?? 'GET');
    calls.push({ method, path: decodeURIComponent(url.pathname), search: url.search, form: isRequest ? null : formOf(init?.body) });
    if (url.pathname.startsWith('/api/v1/Document_Attachment_Profile/By_Context/') && !url.pathname.endsWith('CER.Credential'))
      return new Response(null, { status: 204 }); // nơi đính kèm chưa cấu hình
    const handler = routes[`${method} ${decodeURIComponent(url.pathname)}`];
    return handler ? json(handler(), method === 'POST' && url.pathname.endsWith('/Attachment') ? 201 : 200) : json({ title: 'Not mocked' }, 404);
  }) as unknown as typeof fetch;
});

async function openMe() {
  await renderRouter('./src/app', { initialUrl: '/' });
  await fireEvent.changeText(await screen.findByLabelText('Địa chỉ máy chủ'), '192.168.1.10:5080');
  await fireEvent.changeText(screen.getByLabelText('Tên đăng nhập'), 'vanthu');
  await fireEvent.press(screen.getByRole('button', { name: 'Đăng nhập nhanh (Dev-Token)' }));
  await screen.findByText('Xin chào, vanthu', {}, { timeout: 5000 });
  await fireEvent.press(screen.getByText('Cá nhân'));
}

it('chứng chỉ: chọn nhân viên → tên theo mẫu → chụp trang → lưu, phát hành ngay và có số', async () => {
  await openMe();
  await fireEvent.press(await screen.findByTestId('me-link-attachments'));
  await fireEvent.press(await screen.findByTestId('attach-context-CER.Credential'));
  expect(await screen.findByText('Lưu thành: CC – Chứng chỉ · Số tự động khi phát hành')).toBeTruthy();

  // Thiếu ảnh → chặn trên máy, không gọi API tải.
  await fireEvent.press(screen.getByTestId('attach-save'));
  expect(await screen.findByText('Chọn nơi đính kèm, nhập tên và chụp giấy tờ.')).toBeTruthy();
  expect(calls.some((c) => c.path.endsWith('/Attachment'))).toBe(false);

  await fireEvent.changeText(screen.getByTestId('attach-employee-search'), 'DD');
  await fireEvent.press(await screen.findByTestId('attach-employee-DD01'));
  expect(calls.find((c) => c.path === '/api/v1/Employee')!.search).toContain('Search=DD');
  expect(screen.getByTestId('attach-name').props.value).toBe('Chứng chỉ – DD01 Điều dưỡng Một'); // mẫu tên của nơi đính kèm

  await fireEvent.press(screen.getByTestId('attach-shoot'));
  expect(await screen.findByText('Đặt cả trang vào khung, đủ sáng, không lóa; giữ yên máy khi chụp.')).toBeTruthy(); // khung trang giấy
  await fireEvent.press(screen.getByTestId('id-shutter'));
  expect(await screen.findByText('Đã có ảnh giấy tờ.')).toBeTruthy();
  await fireEvent.press(screen.getByTestId('attach-save'));

  expect(await screen.findByText('Đã lưu và phát hành văn bản 7/CC-BVHN.')).toBeTruthy();
  const upload = calls.find((c) => c.path === '/api/v1/Document_Registry/Attachment')!;
  expect(upload.form).toMatchObject({
    context: 'CER.Credential', name: 'Chứng chỉ – DD01 Điều dưỡng Một', subjectEmployeeId: 'e1',
    file: { type: 'image/jpeg', name: 'Chứng chỉ – DD01 Điều dưỡng Một.jpg' },
  });
  expect(screen.getByText('Mã văn bản: VB-0001')).toBeTruthy();
});

it('nơi đính kèm chưa cấu hình → báo dùng web, không có nút lưu', async () => {
  await openMe();
  await fireEvent.press(await screen.findByTestId('me-link-attachments'));
  await fireEvent.press(await screen.findByTestId('attach-context-PUR.Quotation'));
  expect(await screen.findByText(/Nơi này chưa được cấu hình tải tệp/)).toBeTruthy();
  expect(screen.queryByTestId('attach-save')).toBeNull();
});

it('không có quyền tạo văn bản → không thấy mục tải tệp đính kèm', async () => {
  permissions = ['HR.Employee.Read'];
  await openMe();
  await screen.findByTestId('me-link-signing'); // màn Cá nhân đã vẽ xong
  expect(screen.queryByTestId('me-link-attachments')).toBeNull();
});

describe('hàm thuần', () => {
  it('điền mẫu tên như web, gọn dấu gạch thừa khi thiếu nhân viên', () => {
    const today = new Date('2026-12-10T03:00:00Z');
    expect(renderNameTemplate('Chứng chỉ – {ma_nv} {ten_nv}', { id: 'e1', code: 'DD01', name: 'Điều dưỡng Một' }, today)).toBe('Chứng chỉ – DD01 Điều dưỡng Một');
    expect(renderNameTemplate('Chứng chỉ – {ma_nv} {ten_nv}', null, today)).toBe('Chứng chỉ');
    expect(renderNameTemplate('Kiểm kê {ngay}', null, today)).toBe('Kiểm kê 10/12/2026');
    expect(renderNameTemplate('  ', null, today)).toBe('');
  });

  it('nơi gắn nhân viên và tên tệp an toàn', () => {
    expect([needsEmployee('CER.Credential'), needsEmployee('HR.Decision'), needsEmployee('TRN.CourseResult'), needsEmployee('PUR.Quotation')])
      .toEqual([true, true, true, false]);
    expect(fileStem('QĐ 12/2026: "a"')).toBe('QĐ 12_2026_ _a_');
    expect(fileStem('  ')).toBe('tai-lieu');
  });
});
