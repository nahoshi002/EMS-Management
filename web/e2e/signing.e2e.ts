import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs } from './helpers';

/**
 * Ký số VNPT SmartCA (2026-11-28) ở chế độ giả lập: báo cáo PDF → "Ký số PDF" → số định danh của chính người dùng (điền sẵn, khóa – chốt bảo mật
 * 2026-12-06) → mã giao dịch → đã ký → tải tệp đã ký; "Ký số của tôi".
 * Worker đọc lại cấu hình mỗi 30 giây nên chờ tới 90 giây cho lượt ký đầu.
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('ký số báo cáo PDF (giả lập SmartCA): nhập CCCD, xác nhận, tải tệp đã ký, xem ở Ký số của tôi', async ({ page, request }) => {
  test.setTimeout(150_000);
  const errors = collectErrors(page);
  const token = await devToken(request, fullUser);
  const put = (value: string | null) => request.put(`${apiUrl}/api/v1/System_Setting`, {
    headers: bearer(token), data: { changes: [{ key: 'Signing:SmartCa:Mode', value, reset: value === null }] },
  });
  expect((await put('Fake')).status()).toBe(200);
  expect((await request.post(`${apiUrl}/api/v1/Signing_Request`)).status()).toBe(401);
  // Người ký phải là nhân viên có số CCCD trên hồ sơ: đặt số thử cho nhân viên của tài khoản toàn quyền (dữ liệu LocalDB).
  const me = (await (await request.get(`${apiUrl}/api/v1/My_Profile`, { headers: bearer(token) })).json()) as {
    employee: { id: string; code: string; name: string; birthDate: string | null; email: string | null; phone: string | null; hireDate: string | null; rowVersion: string };
  };
  const e = me.employee;
  const updated = await request.patch(`${apiUrl}/api/v1/Employee/${e.id}`, {
    headers: { ...bearer(token), 'If-Match': `"${e.rowVersion}"` },
    data: { code: e.code, name: e.name, birthDate: e.birthDate, email: e.email, phone: e.phone, identityNumber: '079200001234', hireDate: e.hireDate },
  });
  expect(updated.status()).toBe(200);
  try {
    await loginAs(page, fullUser);
    await page.goto('/hr/report');
    await page.getByRole('button', { name: 'Ký số PDF' }).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog.getByText('Giả lập – không có giá trị pháp lý')).toBeVisible();
    // Số định danh lấy từ hồ sơ của chính người dùng, không sửa được.
    const idInput = dialog.getByLabel('Số định danh SmartCA của người ký');
    await expect(idInput).toHaveValue('079200001234');
    await expect(idInput).toBeDisabled();
    await dialog.getByRole('button', { name: 'Gửi yêu cầu ký' }).click();
    await expect(dialog.getByText(/Đã ký số – Ký bởi: Người ký thử 079200001234/)).toBeVisible({ timeout: 90_000 });
    const [file] = await Promise.all([page.waitForEvent('download'), dialog.getByRole('button', { name: 'Tải tệp đã ký' }).click()]);
    expect(file.suggestedFilename()).toBe('bao-cao-nhan-su-da-ky.pdf');
    await dialog.getByRole('button', { name: 'Đóng' }).click();

    await page.goto('/me/signing');
    await expect(page.getByText('bao-cao-nhan-su.pdf').first()).toBeVisible();
    await expect(page.getByRole('button', { name: 'Tải tệp đã ký' }).first()).toBeVisible();
    expect(errors).toEqual([]);
  } finally {
    expect((await put(null)).status()).toBe(200);
  }
});
