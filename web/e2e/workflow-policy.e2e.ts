import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs, uniqueCode } from './helpers';

/**
 * Bật/tắt trình duyệt, trình ký (chốt 2026-11-28, ADR-0010):
 * - Màn Quy trình duyệt có mục "Chế độ duyệt theo loại hồ sơ"; đổi Văn bản sang "Tắt duyệt".
 * - Tắt cả duyệt lẫn ký → văn bản nháp có một nút "Phát hành" → Đã phát hành; không còn nút Trình / Ghi nhận đã ký.
 * Khôi phục cấu hình ở finally (DB dev dùng chung).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('tắt duyệt + tắt ký: văn bản phát hành một bước từ Nháp', async ({ page, request }) => {
  test.setTimeout(120_000);
  const errors = collectErrors(page);
  const run = uniqueCode('');
  const h = bearer(await devToken(request, fullUser));
  const policy = async () => (await (await request.get(`${apiUrl}/api/v1/Workflow_Policy`, { headers: h })).json()).policies
    .find((p: { resourceType: string }) => p.resourceType === 'Document') as { mode: string; maxLevels: number | null; rowVersion: string } | undefined;
  const setPolicy = async (mode: string, maxLevels: number | null) => {
    const current = await policy();
    const res = await request.put(`${apiUrl}/api/v1/Workflow_Policy`, {
      headers: { ...h, ...(current ? { 'If-Match': `"${current.rowVersion}"` } : {}) }, data: { resourceType: 'Document', mode, maxLevels },
    });
    expect(res.ok(), await res.text()).toBeTruthy();
  };
  const signing = (value: string | null) => request.put(`${apiUrl}/api/v1/System_Setting`, {
    headers: h, data: { changes: [{ key: 'Document:SigningMode', value, reset: value === null }] },
  });
  const before = await policy();

  try {
    // Màn Quy trình duyệt → Chế độ duyệt: Văn bản → Tắt duyệt.
    await loginAs(page, fullUser);
    await page.goto('/sys/workflows');
    const row = page.locator('#approval-modes tr').filter({ hasText: '(Document)' });
    await row.locator('.ant-select-selector').click();
    await page.locator('.ant-select-dropdown:visible .ant-select-item-option').filter({ hasText: 'Tắt duyệt' }).click();
    await expect(page.getByText('Đã lưu chế độ duyệt')).toBeVisible();
    expect((await policy())?.mode).toBe('Off');
    expect((await signing('Off')).status()).toBe(200);

    // Văn bản nháp có tệp → một nút Phát hành.
    const doc = await (await request.post(`${apiUrl}/api/v1/Document`, { headers: h, data: { code: `VB-PH-${run}`, name: `Phát hành một bước ${run}`, type: 'Quy_Trinh', classification: 'Noi_Bo' } })).json();
    expect((await request.post(`${apiUrl}/api/v1/Document/${doc.id}/Versions`, {
      headers: h, multipart: { file: { name: 'vb.pdf', mimeType: 'application/pdf', buffer: Buffer.from(`%PDF-1.7\nE2E ${run}`) } },
    })).ok()).toBeTruthy();
    await page.goto(`/doc/documents?open=${doc.id}`);
    const drawer = page.locator('.ant-drawer-open .ant-drawer-content').last();
    await expect(drawer.getByRole('button', { name: 'Trình duyệt', exact: true })).toHaveCount(0);
    await drawer.getByRole('button', { name: 'Phát hành', exact: true }).click();
    await page.locator('.ant-popover:visible').getByRole('button', { name: /Xác nhận|OK|Đồng ý/ }).click();
    await expect.poll(async () => (await (await request.get(`${apiUrl}/api/v1/Document/${doc.id}`, { headers: h })).json()).status).toBe('Published');
    await expect(drawer.getByRole('button', { name: 'Ghi nhận đã ký' })).toHaveCount(0);
    expect(errors).toEqual([]);
  } finally {
    await setPolicy(before?.mode ?? 'Workflow', before?.maxLevels ?? null);
    expect((await signing(null)).status()).toBe(200);
  }
});
