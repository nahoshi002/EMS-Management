import { expect, test, type APIRequestContext } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode } from './helpers';

/**
 * Trưởng / Phó theo chức danh (chốt 2026-11-28, ADR-0008 bổ sung) trên dữ liệu mẫu dev:
 * - Màn Chức danh: đặt "Trưởng" cho TK-NOI bằng ô Vai trò lãnh đạo.
 * - Trưởng khoa Nội (tknoi) tự trình Công văn → duyệt luôn (Đã duyệt), không cần ai duyệt.
 * - Bác sĩ Nội (bsnoi) trình → vào quy trình, chưa duyệt.
 * Vai trò chức danh được KHÔI PHỤC ở finally (DB dev dùng chung).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

async function submitDocument(request: APIRequestContext, login: string, code: string) {
  const h = bearer(await devToken(request, login));
  const doc = await (await request.post(`${apiUrl}/api/v1/Document`, { headers: h, data: { code, name: `Công văn ${code}`, type: 'CV', classification: 'Noi_Bo' } })).json();
  expect(doc.id, JSON.stringify(doc)).toBeTruthy();
  expect((await request.post(`${apiUrl}/api/v1/Document/${doc.id}/Versions`, {
    headers: h, multipart: { file: { name: 'cv.pdf', mimeType: 'application/pdf', buffer: Buffer.from(`%PDF-1.7\n${code}`) } },
  })).ok()).toBeTruthy();
  const submitted = await request.post(`${apiUrl}/api/v1/Document/${doc.id}/Submit`, { headers: h });
  expect(submitted.ok(), await submitted.text()).toBeTruthy();
  return { id: doc.id as string, instance: await submitted.json() as { status: string } };
}

test('chức danh Trưởng: trưởng khoa tự trình được duyệt luôn, nhân viên trình vào quy trình', async ({ page, request }) => {
  test.setTimeout(120_000);
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const h = bearer(await devToken(request, fullUser));
  const positions = await (await request.get(`${apiUrl}/api/v1/Position?Search=TK-NOI`, { headers: h })).json();
  const tk = positions.items.find((p: { code: string }) => p.code === 'TK-NOI');
  expect(tk, 'dữ liệu mẫu cần chức danh TK-NOI (tools/dev-seed)').toBeTruthy();
  const before = ((await (await request.get(`${apiUrl}/api/v1/Position/Leadership`, { headers: h })).json()) as { positionId: string; role: string | null }[])
    .find((l) => l.positionId === tk.id)?.role ?? null;

  try {
    // Dữ liệu mẫu đã đặt TK-NOI là Trưởng: chọn lại cùng giá trị không lưu gì. Xóa vai trò trước để thao tác trên màn hình thật sự đổi và lưu.
    expect((await request.put(`${apiUrl}/api/v1/Position/${tk.id}/Leadership`, { headers: h, data: { role: null } })).ok()).toBeTruthy();
    // Màn Chức danh: ô Vai trò lãnh đạo của TK-NOI → Trưởng.
    await loginAs(page, fullUser);
    await page.goto('/org/positions');
    await page.getByPlaceholder('Nhập mã hoặc tên…').fill('TK-NOI');
    await page.getByPlaceholder('Nhập mã hoặc tên…').press('Enter');
    await page.getByRole('row').filter({ hasText: 'TK-NOI' }).locator('.ant-select-selector').click();
    await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: /^Trưởng$/ }).click();
    await expect(page.getByText('Đã lưu vai trò lãnh đạo')).toBeVisible();
    const after = (await (await request.get(`${apiUrl}/api/v1/Position/Leadership`, { headers: h })).json()) as { positionId: string; role: string }[];
    expect(after.find((l) => l.positionId === tk.id)?.role).toBe('Head');

    // Trưởng khoa tự trình → duyệt luôn; văn bản Đã duyệt ngay.
    const leader = await submitDocument(request, 'tknoi', `CV-TK-${run}`);
    expect(leader.instance.status).toBe('Approved');
    const doc = await (await request.get(`${apiUrl}/api/v1/Document/${leader.id}`, { headers: h })).json();
    expect(doc.status).toBe('Reviewed');

    // Nhân viên trình → vào quy trình (chưa duyệt).
    const staff = await submitDocument(request, 'bsnoi', `CV-BS-${run}`);
    expect(staff.instance.status).not.toBe('Approved');
    expect(errors).toEqual([]);
  } finally {
    expect((await request.put(`${apiUrl}/api/v1/Position/${tk.id}/Leadership`, { headers: h, data: { role: before } })).ok()).toBeTruthy();
  }
});
