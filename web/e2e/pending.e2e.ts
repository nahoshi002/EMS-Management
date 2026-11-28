import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs } from './helpers';

/**
 * ui-gaps (2026-11-22): đơn nghỉ đã trình vẫn ở trạng thái Nháp trên máy chủ (sổ 06) – danh sách hiện "Chờ duyệt", ẩn nút Trình, bộ lọc
 * "Chờ duyệt" và "Nháp" tách đúng. Cần quy trình Leave_Request đang hoạt động trên LocalDB; đơn thử để lại ở trạng thái chờ duyệt (dữ liệu thử).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('đơn nghỉ đã trình hiện "Chờ duyệt", không còn nút Trình; lọc Chờ duyệt / Nháp', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, fullUser));
  const me = await (await request.get(`${apiUrl}/api/v1/Me`, { headers })).json();
  expect(me.employeeId, 'tài khoản thử cần gắn nhân viên').toBeTruthy();
  // Ngày xa trong tương lai, tăng dần theo thời điểm chạy: không trùng đơn của lần chạy trước và luôn đứng đầu danh sách (sắp -startAt),
  // dù LocalDB tích lũy đơn thử chờ duyệt.
  const minutes = Math.floor((Date.now() - Date.UTC(2026, 0, 1)) / 60_000);
  const day = new Date(Date.UTC(2030, 0, 1) + minutes * 86_400_000).toISOString().slice(0, 10);
  // Đơn nghỉ phải giao với ca đã phân (TIME_LEAVE_NO_SHIFT) → ca thử 07:00–13:00 phân cho đúng ngày đó.
  const run = Date.now().toString(36).toUpperCase();
  const shift = await (await request.post(`${apiUrl}/api/v1/Work_Shift`, { headers, data: { code: `CD${run}`, name: "Ca E2E chờ duyệt", startTime: "07:00:00", endTime: "13:00:00", crossesMidnight: false, breakMinutes: 0 } })).json();
  const assign = await request.post(`${apiUrl}/api/v1/Shift_Assignment`, { headers, data: { employeeIds: [me.employeeId], workShiftId: shift.id, fromDate: day, toDate: day } });
  expect(assign.status(), await assign.text()).toBeLessThan(300);
  const create = async (hourFrom: number) => {
    const res = await request.post(`${apiUrl}/api/v1/Leave_Request`, {
      headers,
      data: { employeeId: me.employeeId, type: 'Unpaid', startAt: `${day}T${String(hourFrom).padStart(2, "0")}:00:00+07:00`, endAt: `${day}T${String(hourFrom + 1).padStart(2, "0")}:00:00+07:00`, reason: 'E2E chờ duyệt' },
    });
    expect(res.status(), await res.text()).toBe(201);
    return res.json();
  };
  const submitted = await create(8);
  const draft = await create(10);
  const submit = await request.post(`${apiUrl}/api/v1/Leave_Request/${submitted.id}/Submit`, { headers });
  expect(submit.status(), await submit.text()).toBeLessThan(300);

  const list = async (query: string) =>
    ((await (await request.get(`${apiUrl}/api/v1/Leave_Request?Employee_ID=${me.employeeId}&Page_Size=200&${query}`, { headers })).json()).items as { id: string }[])
      .map((l) => l.id);
  expect(await list('Pending_Approval=true')).toContain(submitted.id);
  expect(await list('Pending_Approval=true')).not.toContain(draft.id);
  expect(await list('Status=Draft&Pending_Approval=false')).toContain(draft.id);
  expect(await list('Status=Draft&Pending_Approval=false')).not.toContain(submitted.id);

  await loginAs(page, fullUser);
  await page.goto(`/time/leaves?open=${submitted.id}`);
  const row = page.locator('.ant-table-tbody tr').filter({ hasText: 'E2E chờ duyệt' });
  await expect(row).toHaveCount(1);
  await expect(row).toContainText('Chờ duyệt');
  await expect(row.getByRole('button', { name: 'Trình', exact: true })).toHaveCount(0); // SYS không cho trình lại khi quy trình đang chạy
  await expect(row.getByRole('button', { name: 'Sửa' })).toBeVisible(); // máy chủ vẫn cho sửa nháp (duyệt gắn phiên bản, BR-WF-01)

  await page.goto(`/time/leaves?open=${draft.id}`);
  const draftRow = page.locator('.ant-table-tbody tr').filter({ hasText: 'E2E chờ duyệt' });
  await expect(draftRow).toContainText('Nháp');
  await expect(draftRow.getByRole('button', { name: 'Sửa' })).toBeVisible();

  // Dọn đơn nháp chưa trình.
  await request.post(`${apiUrl}/api/v1/Leave_Request/${draft.id}/Cancel`, { headers: { ...headers, 'If-Match': `"${draft.rowVersion}"` } });
  expect(errors, errors.join('\n')).toEqual([]);
});
