import { expect, test, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode } from './helpers';

/**
 * Sổ văn bản (chốt 2026-11-14): thêm văn bản kèm tệp một bước, lọc theo cây Loại, thông tin đến/đi trong chi tiết, giao xử lý, báo kết quả ở "Việc văn bản của tôi".
 * Dùng tài khoản thử toàn quyền `toanquyen` (nhân viên TQ0001 – nằm ngoài 200 nhân viên đầu, kiểm tra ô chọn tìm phía máy chủ).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const assigneeEmployee = process.env.E2E_FULL_EMPLOYEE ?? 'TQ0001'; // ngoài 200 nhân viên đầu – kiểm tra ô chọn tìm phía máy chủ
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content').last();
const drawer = (page: Page) => page.locator('.ant-drawer-open .ant-drawer-content').last();

async function pick(page: Page, scope: ReturnType<typeof modal>, label: string, text: string) {
  const item = scope.locator('.ant-form-item').filter({ hasText: label, has: page.locator('.ant-select') }).first();
  await item.locator('.ant-select-selector').click();
  await item.locator('input').fill(text);
  await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: text }).first().click();
}

test('sổ văn bản: thêm kèm tệp, lọc theo loại, giao xử lý và báo kết quả', async ({ page, request }) => {
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const token = await devToken(request, fullUser);
  const type = await (await request.post(`${apiUrl}/api/v1/Document_Type`, { headers: bearer(token), data: { code: `T${run}`, name: `Loại E2E ${run}`, symbol: `E${run}`.slice(0, 20), retentionYears: 5 } })).json();

  await loginAs(page, fullUser);
  await page.goto('/doc/documents');
  await page.getByRole('button', { name: 'Thêm văn bản' }).click();
  const m = modal(page);
  await m.locator('input[type=file]').setInputFiles({ name: 'quyet-dinh.pdf', mimeType: 'application/pdf', buffer: Buffer.from(`%PDF-1.7\nE2E ${run}`) });
  await m.getByLabel('Tên / tiêu đề').fill(`Quyết định E2E ${run}`);
  await pick(page, m, 'Loại văn bản', `Loại E2E ${run}`);
  const dept = m.locator('.ant-form-item').filter({ hasText: 'Đơn vị quản lý' }).first();
  await dept.locator('.ant-select-selector').click();
  await dept.locator('input').press('ArrowDown');
  await dept.locator('input').press('Enter');
  await m.getByLabel('Số, ký hiệu').fill(`${run}/QĐ-E2E`);
  await m.getByLabel('Ngày văn bản').fill('02/11/2026');
  await m.getByLabel('Ngày văn bản').press('Enter');
  await m.getByLabel('Trích yếu').fill(`Trích yếu E2E ${run}`);
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(page.getByText('Đã thêm văn bản kèm tệp.')).toBeVisible();

  // Chi tiết mở ngay: thông tin đến/đi + tệp phiên bản 1.
  const d = drawer(page);
  await expect(d).toContainText(`${run}/QĐ-E2E`);
  await expect(d).toContainText(`Loại E2E ${run}`);
  await expect(d).toContainText('quyet-dinh.pdf');

  // Giao xử lý cho một nhân viên có tài khoản.
  await d.getByRole('tab', { name: 'Giao xử lý' }).click();
  await d.getByRole('button', { name: 'Giao xử lý' }).click();
  const a = modal(page);
  await pick(page, a, 'Nhân viên', assigneeEmployee);
  await a.getByLabel('Nội dung, ý kiến chỉ đạo').fill('Triển khai trong khoa');
  await a.getByRole('button', { name: 'Lưu' }).click();
  await expect(d.locator('.ant-tabs-tabpane-active')).toContainText('Đang xử lý');
  await d.locator('.ant-drawer-close').click();

  // Cây "Theo loại" có loại mới, lọc ra đúng văn bản.
  await page.getByRole('tab', { name: 'Theo loại' }).click();
  await page.locator('.ant-menu-item').filter({ hasText: `Loại E2E ${run}` }).click();
  const rows = page.locator('.ant-table-tbody tr.ant-table-row');
  await expect(rows).toHaveCount(1);
  await expect(rows.first()).toContainText(`Quyết định E2E ${run}`);
  await expect(rows.first()).toContainText('1 việc đang xử lý');

  // Người được giao: Việc văn bản của tôi → báo kết quả.
  await page.goto('/doc/my');
  const mine = page.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').filter({ hasText: `Quyết định E2E ${run}` });
  // Việc thử của các lần chạy trước tích lũy trên LocalDB → văn bản mới có thể nằm ở trang sau: lật trang tới khi thấy.
  const next = page.locator('.ant-tabs-tabpane-active .ant-pagination-next');
  const pageToMine = async () => {
    await expect(page.locator('.ant-tabs-tabpane-active .ant-table-tbody tr').first()).toBeVisible();
    while ((await mine.count()) === 0 && (await next.count()) > 0 && !(await next.getAttribute('class'))?.includes('disabled')) {
      await next.click();
      await page.waitForTimeout(300);
    }
  };
  await pageToMine();
  await mine.getByRole('button', { name: 'Báo kết quả' }).click();
  await modal(page).getByLabel('Kết quả').fill('Đã phổ biến');
  await modal(page).getByRole('button', { name: 'Lưu' }).click();
  await expect(page.locator('.ant-modal')).toBeHidden();
  // "Việc của tôi" sắp việc đang mở trước (theo trạng thái rồi hạn) → việc vừa hoàn thành chuyển xuống cuối danh sách; dữ liệu thử
  // tích lũy nhiều trang nên lật lại tới dòng của lần chạy này.
  if ((await mine.count()) === 0) {
    await page.reload();
    await pageToMine();
  }
  await expect(mine).toContainText('Hoàn thành');
  // Báo cáo văn bản (API-DOC-06).
  await page.goto('/doc/report');
  await expect(page.getByText('Tổng văn bản')).toBeVisible();
  expect(type.id).toBeTruthy();
  expect(errors).toEqual([]);
});

test('ô chọn văn bản: chọn văn bản có sẵn hoặc tải tệp mới ngay tại chỗ (chứng chỉ – chốt 2026-12-10)', async ({ page, request }) => {
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const token = await devToken(request, fullUser);
  await request.post(`${apiUrl}/api/v1/Document_Type`, { headers: bearer(token), data: { code: `U${run}`, name: `Loại tải E2E ${run}`, symbol: `U${run}`.slice(0, 20), retentionYears: 5 } });

  await loginAs(page, fullUser);
  await page.goto('/cer/credentials');
  await page.getByRole('button', { name: 'Thêm mới' }).click();
  const form = modal(page);
  const field = form.locator('.ant-form-item').filter({ hasText: 'Văn bản' }).last();
  await field.locator('[data-testid="document-upload"]').click();

  // Hộp tải tệp: tên văn bản tự gợi ý theo tên tệp, hướng mặc định "Nội bộ".
  const upload = modal(page);
  await expect(upload).toContainText('Tải tệp lên thành văn bản mới');
  await upload.locator('input[type=file]').setInputFiles({ name: `chung_chi-hanh-nghe-${run}.pdf`, mimeType: 'application/pdf', buffer: Buffer.from(`%PDF-1.7\nE2E ${run}`) });
  await expect(upload.getByLabel('Tên / tiêu đề')).toHaveAttribute('placeholder', `chung chi hanh nghe ${run}`); // để trống → lấy theo tên tệp
  await pick(page, upload, 'Loại văn bản', `Loại tải E2E ${run}`);
  const dept = upload.locator('.ant-form-item').filter({ hasText: 'Đơn vị quản lý' }).first();
  await dept.locator('.ant-select-selector').click();
  await dept.locator('input').press('ArrowDown');
  await dept.locator('input').press('Enter');
  await upload.getByRole('button', { name: 'Lưu' }).click();
  await expect(page.getByText('Đã thêm văn bản kèm tệp.')).toBeVisible();

  // Quay lại biểu mẫu chứng chỉ: ô Văn bản đã chọn sẵn văn bản vừa tạo (hiện mã · tên, không hiện ID).
  await expect(page.locator('.ant-modal-wrap:visible')).toHaveCount(1);
  await expect(field.locator('.ant-select-selection-item')).toContainText(`chung chi hanh nghe ${run}`);
  expect(errors).toEqual([]);
});

test('tải tệp đính kèm theo nơi đính kèm: loại đánh số tự động, không duyệt → phát hành ngay, có số (TN-12)', async ({ page, request }) => {
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const token = await devToken(request, fullUser);
  const h = bearer(token);
  const symbol = `A${run}`.slice(0, 20);
  const type = await (await request.post(`${apiUrl}/api/v1/Document_Type`, {
    headers: h,
    data: { code: `A${run}`, name: `Chứng chỉ tự số E2E ${run}`, symbol, retentionYears: null, numberMode: 'Auto', numberPattern: '{so}/{ky_hieu}', approvalMode: 'Never' },
  })).json();
  // Nơi đính kèm "Bằng cấp, chứng chỉ" dùng chung LocalDB giữa các lần chạy → có rồi thì trỏ sang loại của lần chạy này và bật lại.
  type Profile = { profile: { id: string; context: string; status: string; rowVersion: string } };
  const existing = ((await (await request.get(`${apiUrl}/api/v1/Document_Attachment_Profile`, { headers: h })).json()) as Profile[])
    .find((p) => p.profile.context === 'CER.Credential');
  let profile: Profile;
  const body = { context: 'CER.Credential', documentTypeId: type.id, direction: 'Internal', nameTemplate: 'Chứng chỉ – {ma_nv} {ten_nv}' };
  if (existing) {
    profile = await (await request.patch(`${apiUrl}/api/v1/Document_Attachment_Profile/${existing.profile.id}`, {
      headers: { ...h, 'If-Match': `"${existing.profile.rowVersion}"` }, data: body,
    })).json();
    if (profile.profile.status !== 'Active') {
      profile = await (await request.post(`${apiUrl}/api/v1/Document_Attachment_Profile/${profile.profile.id}/Activate`, {
        headers: { ...h, 'If-Match': `"${profile.profile.rowVersion}"` },
      })).json();
    }
  } else {
    profile = await (await request.post(`${apiUrl}/api/v1/Document_Attachment_Profile`, { headers: h, data: body })).json();
  }

  try {
    await loginAs(page, fullUser);
    await page.goto('/cer/credentials');
    await page.getByRole('button', { name: 'Thêm mới' }).click();
    const form = modal(page);
    const field = form.locator('.ant-form-item').filter({ hasText: 'Văn bản' }).last();
    await field.locator('[data-testid="document-upload"]').click();

    // Hộp tải gọn: chỉ tệp + tên; loại, hướng, cách đánh số lấy theo cấu hình nơi đính kèm.
    const upload = modal(page);
    await expect(upload).toContainText('Tải tệp đính kèm – Bằng cấp, chứng chỉ');
    await expect(upload).toContainText(`${symbol} – Chứng chỉ tự số E2E ${run}`);
    await expect(upload).toContainText('Tự động theo mẫu');
    await expect(upload.getByText('Loại văn bản', { exact: true })).toHaveCount(0); // không có ô chọn loại
    await upload.locator('input[type=file]').setInputFiles({ name: `cc-${run}.pdf`, mimeType: 'application/pdf', buffer: Buffer.from(`%PDF-1.7\nE2E ${run}`) });
    await upload.getByLabel('Tên / tiêu đề').fill(`Chứng chỉ E2E ${run}`);
    await upload.getByRole('button', { name: 'Lưu' }).click();
    await expect(page.getByText(/Đã lưu và phát hành văn bản \d+\//)).toBeVisible();

    await expect(page.locator('.ant-modal-wrap:visible')).toHaveCount(1);
    await expect(field.locator('.ant-select-selection-item')).toContainText(`Chứng chỉ E2E ${run}`);
    const registry = await (await request.get(`${apiUrl}/api/v1/Document_Registry?Search=${encodeURIComponent(`Chứng chỉ E2E ${run}`)}`, { headers: h })).json();
    const entry = registry.items[0];
    expect(entry.document.status).toBe('Published');
    // Sổ bệnh viện × năm dùng chung mọi loại và tích lũy trên LocalDB qua các lần chạy → kiểm định dạng, không kiểm số 1.
    expect(entry.detail.number).toMatch(new RegExp(`^\\d+/${symbol}$`));
    expect(errors).toEqual([]);
  } finally {
    // Trả nơi đính kèm về "chưa cấu hình" để bài ô chọn văn bản ở trên vẫn thấy hộp thêm văn bản đầy đủ.
    const now = ((await (await request.get(`${apiUrl}/api/v1/Document_Attachment_Profile`, { headers: h })).json()) as Profile[])
      .find((p) => p.profile.id === profile.profile.id);
    if (now && now.profile.status === 'Active') {
      await request.post(`${apiUrl}/api/v1/Document_Attachment_Profile/${now.profile.id}/Deactivate`, { headers: { ...h, 'If-Match': `"${now.profile.rowVersion}"` } });
    }
  }
});
