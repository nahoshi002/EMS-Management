import { fireEvent, renderRouter, screen, waitFor } from 'expo-router/testing-library';
import { calendarCells, dayKey, monthRange, hoursToMinutes, shiftMonth } from '@/app/attendance';
import { todayVn } from '@/lib/dates';
import { delegationRange } from '@/app/delegations';
import { parseVnDateTime } from '@/app/incidents';
import { changedFields } from '@/app/requests';
import { latestPerPeriod } from '@/app/roster';

/**
 * Bước 4 (2026-12-06): app đủ tự phục vụ + duyệt. Luồng trên router thật với API giả lập: xem chi tiết hồ sơ duyệt (trường bị che, lịch sử) rồi quyết;
 * gửi đề nghị sửa thông tin (chỉ trường đổi, trình duyệt ngay – trừ khi cần chứng từ); tab Cá nhân hiện mục theo quyền. Cùng các hàm thuần.
 */
type Handler = (req: Request, body: unknown) => unknown;
const calls: { method: string; path: string; body: unknown; ifMatch: string | null }[] = [];
const json = (data: unknown, status = 200) => new Response(JSON.stringify(data), { status, headers: { 'Content-Type': 'application/json' } });
const page = (items: unknown[] = []) => ({ items, pageNumber: 1, pageSize: 20, totalCount: items.length });

let permissions: string[] = [];
const task = { id: 't1', workflowInstanceId: 'i1', assignedUserId: 'u1', delegationId: null, stepCode: 'TRUONG_KHOA', decision: null, reason: null,
  decidedAt: null, status: 'Pending', createdAt: '2026-12-05T01:00:00Z', updatedAt: null, rowVersion: 'AA==' };
const routes: Record<string, Handler> = {
  'POST /api/v1/Auth/Dev-Token': () => ({ accessToken: 'tok', tokenType: 'Bearer', expiresAt: new Date(Date.now() + 3_600_000).toISOString() }),
  'GET /api/v1/Me': () => ({ userId: 'u1', companyId: 'c1', loginName: 'truongkhoa', type: 'Employee', employeeId: 'e1', permissions, language: 'vi', theme: 'light' }),
  'GET /api/v1/Me/Dashboard': () => ({ generatedAt: '2026-12-05T00:00:00Z', failedModules: [], widgets: [] }),
  'GET /api/v1/Notification': () => page(),
  'GET /api/v1/Notification/Summary': () => ({ unread: 0, categories: [] }),
  'GET /api/v1/Mobile_Punch/Mine': () => [],
  'GET /api/v1/Workflow_Task': () => [{ task, resourceType: 'Leave_Request', resourceId: 'l1', viaDelegationId: null }],
  'GET /api/v1/Document_Read_Requirement/Mine': () => [],
  'GET /api/v1/Document_Assignment/Mine': () => [],
  'GET /api/v1/Workflow_Task/t1': () => ({
    item: { task, resourceType: 'Leave_Request', resourceId: 'l1', viaDelegationId: null }, instanceStatus: 'In_Review',
    submittedBy: 'NV01 · Nguyễn Văn A', submittedAt: '2026-12-05T01:00:00Z',
    summary: [
      { column: 'Leave_Request_Type', label: 'Loại nghỉ', kind: 'Text', value: 'Annual', masked: false, reference: null },
      { column: 'Leave_Request_Start_At', label: 'Bắt đầu', kind: 'DateTime', value: '2026-12-08T01:00:00Z', masked: false, reference: null },
      { column: 'Employee_Identity_Number', label: 'Số CCCD', kind: 'Text', value: '••••••', masked: true, reference: null },
    ],
    history: [{ stepCode: 'TRUONG_KHOA', stepName: 'Trưởng khoa', order: 1, assignedTo: 'NV02 · Trưởng khoa', status: 'Pending', decision: null, reason: null, decidedAt: null }],
  }),
  'POST /api/v1/Workflow_Task/t1/Decide': () => task,
  'GET /api/v1/My_Profile': () => ({
    employee: { id: 'e1', code: 'NV01', name: 'Nguyễn Văn A', birthDate: '1990-05-01', email: 'a@nah.vn', phone: '0901', identityNumber: '001090000001',
      status: 'Active', rowVersion: 'AA==' },
    assignments: [], contracts: [], decisions: [], credentials: [], probations: [], changeRequests: [],
  }),
  'POST /api/v1/Employee_Change_Request': (_, body) => ({ request: { id: 'cr1', status: 'Draft', createdAt: '2026-12-06T00:00:00Z', reason: 'x', rowVersion: 'AA==' },
    employeeCode: 'NV01', employeeName: 'A', items: [], needsEvidence: Object.keys((body as { changes: object }).changes).includes('Name'), evidenceFileName: null, rowVersion: 'AA==' }),
  'POST /api/v1/Employee_Change_Request/cr1/Submit': () => ({ id: 'wf1' }),
};

beforeEach(() => {
  calls.length = 0;
  permissions = ['SYS.WorkflowTask.Decide'];
  globalThis.fetch = jest.fn(async (input: RequestInfo | URL) => {
    const req = input as Request;
    const url = new URL(req.url);
    const text = req.method === 'GET' ? '' : await req.text();
    const body = text ? JSON.parse(text) : undefined;
    calls.push({ method: req.method, path: url.pathname, body, ifMatch: req.headers.get('If-Match') });
    const handler = routes[`${req.method} ${url.pathname}`];
    return handler ? json(handler(req, body)) : json({ title: 'Not mocked' }, 404);
  }) as unknown as typeof fetch;
});

async function login() {
  await renderRouter('./src/app', { initialUrl: '/' });
  const user = await screen.findByLabelText('Tên đăng nhập');
  await fireEvent.changeText(screen.getByLabelText('Địa chỉ máy chủ'), '192.168.1.10:5080');
  await fireEvent.changeText(user, 'truongkhoa');
  await fireEvent.press(screen.getByRole('button', { name: 'Đăng nhập nhanh (Dev-Token)' }));
  await screen.findByText('Xin chào, truongkhoa', {}, { timeout: 5000 });
}

it('duyệt: xem chi tiết hồ sơ (trường nhạy cảm bị che, lịch sử), từ chối thiếu lý do bị chặn, duyệt gửi quyết định', async () => {
  await login();
  await fireEvent.press(screen.getByText('Việc của tôi'));
  await fireEvent.press(await screen.findByTestId('task-open-t1'));
  expect(await screen.findByText('Loại nghỉ')).toBeTruthy();
  expect(screen.getByText('Annual')).toBeTruthy();
  expect(screen.getByText('•••••• (Cần quyền riêng)')).toBeTruthy();
  expect(screen.getByText('Trưởng khoa · NV02 · Trưởng khoa')).toBeTruthy();
  expect(screen.getByText('Trình bởi NV01 · Nguyễn Văn A lúc 05/12/2026 08:00')).toBeTruthy();

  await fireEvent.press(screen.getByText('Từ chối'));
  expect(await screen.findByText('Nêu lý do khi từ chối hoặc trả bổ sung.')).toBeTruthy();
  expect(calls.some((c) => c.path.endsWith('/Decide'))).toBe(false);

  await fireEvent.press(screen.getByTestId('approval-approve'));
  await waitFor(() => expect(calls.find((c) => c.path === '/api/v1/Workflow_Task/t1/Decide')?.body).toEqual({ decision: 'Approved', reason: null }));
});

it('đề nghị sửa thông tin: chỉ gửi trường đổi rồi trình duyệt; đổi họ tên (cần chứng từ) thì giữ nháp, không trình', async () => {
  permissions = [];
  await login();
  await fireEvent.press(screen.getByText('Cá nhân'));
  await fireEvent.press(await screen.findByTestId('me-link-requests'));
  await fireEvent.changeText(await screen.findByTestId('request-Phone'), '0912345678');
  await fireEvent.changeText(screen.getByTestId('request-reason'), 'Đổi số');
  await fireEvent.press(screen.getByTestId('request-send'));
  await screen.findByText('Đã gửi đề nghị để Nhân sự duyệt.');
  expect(calls.find((c) => c.method === 'POST' && c.path === '/api/v1/Employee_Change_Request')?.body).toEqual({ changes: { Phone: '0912345678' }, reason: 'Đổi số' });
  expect(calls.filter((c) => c.path === '/api/v1/Employee_Change_Request/cr1/Submit')).toHaveLength(1);

  await fireEvent.changeText(screen.getByTestId('request-Name'), 'Nguyễn Văn B');
  await fireEvent.changeText(screen.getByTestId('request-reason'), 'Đổi tên');
  await fireEvent.press(screen.getByTestId('request-send'));
  await screen.findByText(/cần chứng từ/);
  expect(calls.filter((c) => c.path === '/api/v1/Employee_Change_Request/cr1/Submit')).toHaveLength(1); // không trình thêm
});

it('công của tôi: lịch tháng có ký hiệu, chạm ngày chỉ hiện ngày đó kèm giờ vào/ra và muộn/sớm (2026-12-11)', async () => {
  permissions = ['TIME.Attendance.Read'];
  const month = todayVn().slice(0, 7);
  const day = (id: string, d: string, status: string, extra: object = {}) => ({
    id, employeeId: 'e1', shiftAssignmentId: null, periodId: 'p1', workDate: `${month}-${d}`, workedMinutes: 480, approvedOvertimeMinutes: 0,
    ruleVersion: 'TIME-2', status, createdAt: '2026-12-01T00:00:00Z', updatedAt: null, rowVersion: 'AA==', pendingApproval: false, origin: 'Calculated',
    shiftCode: 'HC', clockIn: { at: `${month}-${d}T00:55:00Z`, kind: 'Time_Clock' }, clockOut: { at: `${month}-${d}T10:02:00Z`, kind: 'Mobile' },
    lateMinutes: 0, earlyMinutes: 0, ...extra,
  });
  routes['GET /api/v1/Attendance'] = () => page([day('a1', '02', 'Present'), day('a2', '03', 'Late_Or_Early', { lateMinutes: 25 })]);
  await login();
  await fireEvent.press(screen.getByText('Cá nhân'));
  await fireEvent.press(await screen.findByText('Công của tôi'));
  const late = await screen.findByTestId(`cal-${month}-03`);
  expect(screen.getByText('M Muộn / về sớm: 1')).toBeTruthy();
  expect(screen.getByText('✓ Đủ công: 1')).toBeTruthy();
  await fireEvent.press(late);
  expect(await screen.findByText('muộn 25 phút')).toBeTruthy();
  expect(screen.getByText('Ca HC · Vào 07:55 · Ra 17:02')).toBeTruthy();
  expect(screen.queryAllByText(/Ca HC · Vào/)).toHaveLength(1); // chỉ còn ngày được chọn
  await fireEvent.press(screen.getByText('Xem cả tháng'));
  await waitFor(() => expect(screen.queryAllByText(/Ca HC · Vào/)).toHaveLength(2));
});

it('tab Cá nhân: mục công việc chỉ hiện khi có quyền', async () => {
  permissions = ['TIME.Roster.Read', 'RSK.Incident.Report'];
  await login();
  await fireEvent.press(screen.getByText('Cá nhân'));
  expect(await screen.findByTestId('me-link-roster')).toBeTruthy();
  expect(screen.getByTestId('me-link-incidents')).toBeTruthy();
  expect(screen.getByTestId('me-link-requests')).toBeTruthy(); // tài khoản gắn nhân viên
  expect(screen.queryByTestId('me-link-timesheets')).toBeNull();
  expect(screen.queryByTestId('me-link-delegations')).toBeNull();
  expect(screen.queryByTestId('me-link-maintenance')).toBeNull();
});

describe('hàm thuần', () => {
  it('đề nghị sửa: chỉ trường đổi, ngày sinh dd/mm/yyyy → yyyy-mm-dd, ngày sai → null', () => {
    const current = { Name: 'A', BirthDate: '01/05/1990', Email: 'a@x', Phone: '1', IdentityNumber: '9' };
    expect(changedFields(current, { ...current, Phone: ' 2 ' })).toEqual({ Phone: '2' });
    expect(changedFields(current, { ...current, BirthDate: '02/05/1990' })).toEqual({ BirthDate: '1990-05-02' });
    expect(changedFields(current, { ...current, BirthDate: '31/02/1990' })).toBeNull();
    expect(changedFields(current, current)).toEqual({});
  });

  it('công tháng: khoảng ngày, chuyển tháng, giờ → phút', () => {
    expect(monthRange('2026-02')).toEqual({ from: '2026-02-01', to: '2026-02-28' });
    expect(monthRange('2026-12')).toEqual({ from: '2026-12-01', to: '2026-12-31' });
    expect(shiftMonth('2026-01', -1)).toBe('2025-12');
    expect(shiftMonth('2026-12', 1)).toBe('2027-01');
    expect(hoursToMinutes('7,5')).toBe(450);
    expect(hoursToMinutes('8')).toBe(480);
    expect(hoursToMinutes('25')).toBeNull();
    expect(hoursToMinutes('')).toBeNull();
  });

  it('lịch công tháng: tuần bắt đầu thứ Hai, đủ ô; ký hiệu NT cho công nhập tay (2026-12-11)', () => {
    const nov = calendarCells('2026-11'); // 01/11/2026 là chủ nhật → 6 ô trống đầu
    expect(nov.slice(0, 7)).toEqual([null, null, null, null, null, null, '2026-11-01']);
    expect(nov.length % 7).toBe(0);
    expect(nov.filter(Boolean)).toHaveLength(30);
    expect(dayKey({ origin: 'Calculated', status: 'Present' })).toBe('Present');
    expect(dayKey({ origin: 'Manual', status: 'Present' })).toBe('Manual');
    expect(dayKey({ origin: 'Calculated', status: 'Draft' })).toBe('Manual');
  });

  it('lịch trực: mỗi kỳ một bảng – ưu tiên bản đã công bố, rồi bản mới hơn; bỏ bản đã hủy/đã thay', () => {
    const r = (id: string, start: string, version: number, status: string) =>
      ({ id, departmentId: 'd', startDate: start, endDate: start, versionNumber: version, note: null, status, createdAt: '', updatedAt: null, rowVersion: '' });
    const picked = latestPerPeriod([r('a', '2026-12-01', 1, 'Published'), r('b', '2026-12-01', 2, 'Draft'), r('c', '2026-11-01', 1, 'Cancelled'),
      r('d', '2026-12-08', 1, 'Draft'), r('e', '2026-12-08', 2, 'Draft')]);
    expect(picked.map((x) => x.id)).toEqual(['a', 'e']);
  });

  it('ủy quyền và sự cố: khoảng ngày [đầu, cuối) giờ Việt Nam; thời điểm dd/mm/yyyy hh:mm', () => {
    expect(delegationRange('06/12/2026', '07/12/2026')).toEqual({ from: '2026-12-06T00:00:00+07:00', to: '2026-12-08T00:00:00+07:00' });
    expect(delegationRange('07/12/2026', '06/12/2026')).toBeNull();
    expect(parseVnDateTime('06/12/2026 14:30')).toBe('2026-12-06T14:30:00+07:00');
    expect(parseVnDateTime('06/12/2026')).toBeNull();
    expect(parseVnDateTime('32/12/2026 10:00')).toBeNull();
  });
});
