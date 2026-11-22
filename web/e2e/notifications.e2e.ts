import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs } from './helpers';

/** Popup thông báo ở chuông (yêu cầu giao diện 2026-11-22): danh sách thu gọn, lọc theo nhóm, chưa đọc/đã đọc, đánh dấu đã đọc. */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('chuông mở popup thu gọn: số chưa đọc khớp API, lọc nhóm, đánh dấu một thông báo đã đọc', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, fullUser));
  const summary = async () => (await (await request.get(`${apiUrl}/api/v1/Notification/Summary`, { headers })).json()) as {
    unread: number; unreadByCategory: Record<string, number>;
  };
  const before = await summary();
  expect(Object.keys(before.unreadByCategory).sort()).toEqual(['Case', 'Document', 'Equipment', 'Other', 'Personnel', 'Schedule']);
  expect(Object.values(before.unreadByCategory).reduce((a, b) => a + b, 0)).toBe(before.unread);

  await loginAs(page, fullUser);
  await page.goto('/');
  await page.getByRole('button', { name: /^Thông báo/ }).click();
  const panel = page.getByTestId('notification-panel');
  await expect(panel).toBeVisible();
  await expect(panel.getByText('Xem tất cả thông báo')).toBeVisible();

  // Lọc nhóm Văn bản: mọi dòng hiện ra đều thuộc nhóm đó.
  await panel.getByRole('group').getByText('Văn bản').click();
  const rows = panel.locator('[data-notification]');
  await expect(panel.locator('.ant-spin-spinning')).toHaveCount(0);
  for (const meta of await rows.allInnerTexts()) expect(meta).toContain('Văn bản ·');

  // Tab Chưa đọc: chỉ dòng chưa đọc; đánh dấu một dòng → số chưa đọc giảm 1, dòng biến khỏi tab.
  await panel.getByText(/^Chưa đọc/).click();
  await expect(panel.locator('[data-notification][data-unread="false"]')).toHaveCount(0);
  if (before.unreadByCategory.Document > 0) {
    const first = rows.first();
    const id = await first.getAttribute('data-notification');
    await first.getByRole('button', { name: 'Đánh dấu đã đọc' }).click();
    await expect(panel.locator(`[data-notification="${id}"]`)).toHaveCount(0);
    await expect.poll(async () => (await summary()).unread).toBe(before.unread - 1);
  }

  await panel.getByText('Xem tất cả thông báo').click();
  await expect(page).toHaveURL(/\/notifications$/);
  await expect(page.locator('.ant-card-head-title', { hasText: 'Thông báo' })).toBeVisible();
  expect(errors, errors.join('\n')).toEqual([]);
});

test('API thông báo: nhóm không hợp lệ → 400; danh sách theo nhóm chỉ trả đúng nhóm', async ({ request }) => {
  const headers = bearer(await devToken(request, fullUser));
  expect((await request.get(`${apiUrl}/api/v1/Notification?Category=Sai`, { headers })).status()).toBe(400);
  const res = await (await request.get(`${apiUrl}/api/v1/Notification?Category=Document&Page_Size=50`, { headers })).json();
  for (const n of res.items as { category: string; sourceType: string }[]) {
    expect(n.category).toBe('Document');
    expect(n.sourceType).toBe('Document');
  }
});
