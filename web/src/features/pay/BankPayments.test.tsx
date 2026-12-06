import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { renderWithProviders } from '@/test/render';
import { tx } from '@/i18n';

// Chi lương qua ngân hàng (bước 7 – 2026-12-06): dữ liệu giả. Quyền: mọi quyền trừ khi test đặt lại.
const perms = vi.hoisted(() => ({ allowed: (_code: string): boolean => true }));
vi.mock('@/auth/AuthContext', () => ({ useAuth: () => ({ can: (code: string) => perms.allowed(code) }) }));

// openapi-fetch giữ tham chiếu fetch lúc tạo client → bộ điều phối đặt trước khi import.
const dispatch = vi.hoisted(() => {
  const state: { handler: (input: RequestInfo | URL, init?: RequestInit) => Promise<Response> } = { handler: async () => new Response(null, { status: 500 }) };
  globalThis.fetch = ((input: RequestInfo | URL, init?: RequestInit) => state.handler(input, init)) as typeof fetch;
  return state;
});

import { BatchBankActions } from './BankPayments';
import { DeclareBankAccountModal } from '@/features/self/BankAccount';

type Call = { url: string; method: string; body: string | null };
const json = (body: unknown, status = 200) => new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

function route(handler: (url: string, method: string, body: string | null) => Response) {
  const calls: Call[] = [];
  dispatch.handler = async (input, init) => {
    const request = input instanceof Request ? input : null;
    const url = request ? request.url : String(input);
    const method = request ? request.method : init?.method ?? 'GET';
    const body = request && method !== 'GET' ? await request.clone().text() : typeof init?.body === 'string' ? init.body : null;
    calls.push({ url, method, body });
    return handler(url, method, body);
  };
  return calls;
}

const BANKS = [
  { code: 'VCB', name: 'Ngân hàng TMCP Ngoại thương Việt Nam', shortName: 'Vietcombank', bin: '970436', connectionMode: 'Simulator', canInquireName: true, canSubmit: true, problem: null },
  { code: 'BIDV', name: 'Ngân hàng TMCP Đầu tư và Phát triển Việt Nam', shortName: 'BIDV', bin: '970418', connectionMode: 'Off', canInquireName: false, canSubmit: false,
    problem: 'Chưa bật kết nối API cho ngân hàng này (Cấu hình hệ thống → Ngân hàng).' },
];
const BATCH = { id: 'b1', payrollPeriodId: 'p1', number: 'LC-01', status: 'Requested', reconciledAt: null, createdAt: '2026-12-06T01:00:00Z', updatedAt: null, rowVersion: 'AAA=' };

async function pick(label: string, option: string) {
  const select = screen.getByLabelText(label);
  await act(async () => { fireEvent.mouseDown(select); });
  const item = await screen.findByTitle(option);
  await act(async () => { fireEvent.click(item); });
}

describe('khai tài khoản nhận lương (B1, B2)', () => {
  it('gửi đúng thân yêu cầu và cảnh báo khi tên chủ tài khoản khác họ tên', async () => {
    const calls = route((url, method) => url.endsWith('/api/v1/Bank') ? json(BANKS)
      : method === 'POST' ? json({
        id: 'a1', changeRequestId: 'r1', employeeId: 'e1', bankCode: 'VCB', bankName: 'Vietcombank', number: '0123456789', masked: false, holderName: 'TRAN THI B',
        nameMatches: false, nameCheck: 'Not_Checked', bankHolderName: null, status: 'Pending', createdAt: '2026-12-06T01:00:00Z', activatedAt: null, deactivatedAt: null,
      }, 201) : json({}, 404));
    renderWithProviders(<DeclareBankAccountModal open onClose={() => {}} />);
    await waitFor(() => expect(calls.some((c) => c.url.endsWith('/api/v1/Bank'))).toBe(true));
    await pick(tx.self.bank.bank, 'Vietcombank (970436)');
    fireEvent.change(screen.getByLabelText(tx.self.bank.number), { target: { value: '0123456789' } });
    fireEvent.change(screen.getByLabelText(tx.self.bank.holder), { target: { value: 'Trần Thị B' } });
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: /OK|Lưu/ })); });
    expect(await screen.findByText(tx.self.bank.nameWarning)).toBeTruthy();
    const post = calls.find((c) => c.method === 'POST')!;
    expect(post.url).toContain('/api/v1/Employee_Change_Request/Bank_Account');
    expect(JSON.parse(post.body!)).toEqual({ bankCode: 'VCB', accountNumber: '0123456789', holderName: 'Trần Thị B', reason: null });
  }, 20_000);

  it('B2: số tài khoản có chữ bị chặn ngay trên form, không gọi API', async () => {
    const calls = route((url) => url.endsWith('/api/v1/Bank') ? json(BANKS) : json({}, 404));
    renderWithProviders(<DeclareBankAccountModal open onClose={() => {}} />);
    await pick(tx.self.bank.bank, 'Vietcombank (970436)');
    fireEvent.change(screen.getByLabelText(tx.self.bank.number), { target: { value: '01234A' } });
    fireEvent.change(screen.getByLabelText(tx.self.bank.holder), { target: { value: 'A' } });
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: /OK|Lưu/ })); });
    expect(await screen.findByText(tx.self.bank.numberRule)).toBeTruthy();
    expect(calls.some((c) => c.method === 'POST')).toBe(false);
  }, 20_000);
});

describe('lô chi – ngân hàng (G3, G10, B6)', () => {
  it('ngân hàng chưa kết nối không chọn được; gửi lệnh hiện người không đưa vào lệnh', async () => {
    const calls = route((url, method) => url.endsWith('/api/v1/Bank') ? json(BANKS)
      : url.endsWith('/Bank_Transfer') && method === 'POST' ? json({
        id: 'o1', paymentBatchId: 'b1', bankCode: 'VCB', bankName: 'Vietcombank', connector: 'Simulator', provider: null, clientReference: 'EMS1', status: 'Prepared',
        lineCount: 2, totalAmount: 34800000, bankReference: null, message: null, createdAt: '2026-12-06T01:00:00Z', sentAt: null, checkedAt: null, completedAt: null,
        lines: [], excluded: [{ employeeId: 'e3', employeeCode: 'NV03', employeeName: 'Lê Chi', amount: 17400000, reason: 'Chưa có tài khoản nhận lương được duyệt.' }],
      }) : json([]));
    renderWithProviders(<BatchBankActions batch={BATCH} invalidate={[]} />);
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: tx.pay.bank.send })); });
    const select = screen.getByLabelText(tx.pay.bank.bankName);
    await act(async () => { fireEvent.mouseDown(select); });
    const disabled = await screen.findByTitle(`BIDV – ${BANKS[1]!.problem}`);
    expect(disabled.closest('.ant-select-item')?.className).toContain('disabled');
    await act(async () => { fireEvent.click(await screen.findByTitle('Vietcombank (Giả lập)')); });
    await act(async () => { fireEvent.click(screen.getByRole('button', { name: /OK|Lưu/ })); });
    const dialog = await screen.findByRole('dialog', { name: tx.pay.bank.sent });
    expect(within(dialog).getByText('NV03 · Lê Chi')).toBeTruthy();
    expect(JSON.parse(calls.find((c) => c.url.endsWith('/Bank_Transfer'))!.body!)).toEqual({ bankCode: 'VCB' });
  }, 20_000);

  it('không có quyền: lô đã có kết quả hoặc thiếu quyền thì không hiện nút gửi/xuất', () => {
    route(() => json([]));
    perms.allowed = (code) => code === 'PAY.PaymentBatch.Manage';
    renderWithProviders(<BatchBankActions batch={BATCH} invalidate={[]} />);
    expect(screen.queryByRole('button', { name: tx.pay.bank.send })).toBeNull();
    expect(screen.queryByRole('button', { name: tx.pay.bank.exportFile })).toBeNull();
    expect(screen.getByRole('button', { name: tx.pay.bank.orders })).toBeTruthy();
    perms.allowed = () => true;
  });
});
