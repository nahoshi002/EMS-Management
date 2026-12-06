import { act, fireEvent, screen, waitFor } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { renderWithProviders } from '@/test/render';
import { tx } from '@/i18n';
import { IdentityCheckModal, IdentityCheckViewModal } from './IdentityCheck';

// openapi-fetch giữ tham chiếu fetch lúc tạo client (khi import) → đặt bộ điều phối trước, mỗi test đổi hàm xử lý.
const dispatch = vi.hoisted(() => {
  const state: { handler: (input: RequestInfo | URL, init?: RequestInit) => Promise<Response> } = {
    handler: async () => new Response(null, { status: 500 }),
  };
  globalThis.fetch = ((input: RequestInfo | URL, init?: RequestInit) => state.handler(input, init)) as typeof fetch;
  return state;
});

// Xác thực CCCD (bước 6, 2026-12-06): dữ liệu giả, không dùng ảnh/số thẻ thật.
const REQUEST = {
  request: { id: 'r1', employeeId: 'e1', status: 'Draft', reason: 'Xác thực căn cước công dân.', rowVersion: 'AAAA', createdAt: '2026-12-06T03:00:00Z' },
  employeeCode: 'NV01', employeeName: 'Nguyễn Văn A', items: [], needsEvidence: true, evidenceFileName: 'cccd.jpg', identityCheck: true,
};

function view(overrides: Record<string, unknown>) {
  return {
    id: 'c1', changeRequestId: 'r1', employeeId: 'e1', source: 'Image', qrRead: true, number: '001090000001', oldNumber: null, name: 'Nguyễn Văn Thử',
    birthDate: '1990-05-01', sex: 'Nam', address: 'Số 1 Đường Thử', issueDate: '2021-08-15', status: 'Pending', createdAt: '2026-12-06T03:00:00Z',
    verifiedAt: null, differences: [], canViewImages: true, request: REQUEST, ...overrides,
  };
}

type Call = { url: string; method: string; body: unknown };

function mockFetch(handler: (url: string, method: string) => Response) {
  const calls: Call[] = [];
  dispatch.handler = async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
    const method = init?.method ?? (input instanceof Request ? input.method : 'GET');
    calls.push({ url, method, body: init?.body });
    return handler(url, method);
  };
  return calls;
}

const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

afterEach(() => vi.restoreAllMocks());

describe('xác thực CCCD – xem (Nhân sự/người duyệt)', () => {
  it('C6: không có quyền CCCD → số che, liệt kê chỗ khác, không tải ảnh thẻ', async () => {
    const calls = mockFetch(() => json(view({
      number: '••••••', address: '••••••', canViewImages: false,
      differences: [{ field: 'IdentityNumber', profileValue: '••••••', cardValue: '••••••' }, { field: 'Name', profileValue: 'Nguyễn Văn A', cardValue: 'Nguyễn Văn Thử' }],
    })));
    renderWithProviders(<IdentityCheckViewModal requestId="r1" onClose={() => {}} />);
    expect(await screen.findByText(tx.self.identity.noPhotoPermission)).toBeTruthy();
    expect(screen.getByText(tx.self.identity.differences)).toBeTruthy();
    expect(screen.getAllByText('••••••').length).toBeGreaterThanOrEqual(3);
    expect(screen.getByText('Nguyễn Văn A')).toBeTruthy();
    expect(calls.some((c) => c.url.includes('/Identity/Front') || c.url.includes('/Identity/Back'))).toBe(false);
  });

  it('C2: không đọc được QR → nhắc đối chiếu trên ảnh; có quyền → tải hai ảnh thẻ', async () => {
    URL.createObjectURL = vi.fn(() => 'blob:anh');
    URL.revokeObjectURL = vi.fn();
    const calls = mockFetch((url) => url.endsWith('/Identity')
      ? json(view({ source: 'None', qrRead: false, number: null, name: null, birthDate: null }))
      : new Response(new Blob([new Uint8Array([0xff, 0xd8, 0xff])]), { status: 200, headers: { 'Content-Type': 'image/jpeg' } }));
    renderWithProviders(<IdentityCheckViewModal requestId="r1" onClose={() => {}} />);
    expect(await screen.findByText(tx.self.identity.checkPhotos)).toBeTruthy();
    expect(screen.getByText(tx.self.identity.sources.None)).toBeTruthy();
    await waitFor(() => expect(screen.getAllByRole('img', { name: /Mặt (trước|sau)/ }).length).toBe(2));
    expect(calls.filter((c) => /Identity\/(Front|Back)$/.test(c.url)).length).toBe(2);
  });
});

describe('xác thực CCCD – nhân viên gửi ảnh', () => {
  it('C4: chưa đủ hai ảnh thì không gửi được; đủ ảnh → gửi multipart và hiện kết quả', async () => {
    URL.createObjectURL = vi.fn(() => 'blob:xem-truoc');
    URL.revokeObjectURL = vi.fn();
    const calls = mockFetch(() => json(view({ differences: [{ field: 'Name', profileValue: 'Nguyễn Văn A', cardValue: 'Nguyễn Văn Thử' }] }), 201));
    const { container } = renderWithProviders(<IdentityCheckModal open onClose={() => {}} />);
    const send = () => screen.getByRole('button', { name: tx.self.identity.send });
    expect(send().hasAttribute('disabled')).toBe(true);

    const inputs = container.ownerDocument.querySelectorAll<HTMLInputElement>('input[type=file]');
    expect(inputs.length).toBe(2);
    await act(async () => { fireEvent.change(inputs[0]!, { target: { files: [new File([new Uint8Array([0xff, 0xd8, 0xff])], 'truoc.jpg', { type: 'image/jpeg' })] } }); });
    expect(send().hasAttribute('disabled')).toBe(true); // mới có mặt trước
    await act(async () => { fireEvent.change(inputs[1]!, { target: { files: [new File([new Uint8Array([0xff, 0xd8, 0xff])], 'sau.jpg', { type: 'image/jpeg' })] } }); });
    await waitFor(() => expect(send().hasAttribute('disabled')).toBe(false));
    await act(async () => { fireEvent.click(send()); });

    expect(await screen.findByText(tx.self.identity.qrRead)).toBeTruthy();
    expect(screen.getByText('Nguyễn Văn Thử', { selector: '.ant-typography *, .ant-typography' })).toBeTruthy();
    const post = calls.find((c) => c.method === 'POST')!;
    expect(post.url).toContain('/api/v1/Employee_Change_Request/Identity');
    const form = post.body as FormData;
    expect([form.has('front'), form.has('back'), form.get('updateProfile')]).toEqual([true, true, 'true']);
  }, 20_000); // modal antd + hai lần chọn tệp: chậm khi cả bộ test chạy song song
});
