import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs } from './helpers';

/** Hàng chờ email (2026-11-28): mọi thư và trạng thái gửi, đếm theo trạng thái, lọc, xem lần thử. Không tạo thư mới (máy dev có thể đang gửi thật). */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('hàng chờ email: đếm theo trạng thái khớp API, lọc theo trạng thái, mở lần thử', async ({ page, request }) => {
  const errors = collectErrors(page);
  const token = await devToken(request, fullUser);
  const summary = (await (await request.get(`${apiUrl}/api/v1/Email_Message/Summary`, { headers: bearer(token) })).json()) as { status: string; count: number }[];
  expect((await request.get(`${apiUrl}/api/v1/Email_Message`)).status()).toBe(401);

  await loginAs(page, fullUser);
  await page.goto('/eml/queue');
  await expect(page.getByText('Hàng chờ email').first()).toBeVisible();
  const total = summary.reduce((n, c) => n + c.count, 0);
  await expect(page.getByText(`Tất cả (${total})`)).toBeVisible();

  const first = summary[0];
  if (first) {
    await page.locator('.ant-tag-checkable').filter({ hasText: `(${first.count})` }).first().click();
    await expect(page.locator('.ant-table-row').first()).toBeVisible();
    await page.locator('.ant-table-row-expand-icon').first().click();
    await expect(page.locator('.ant-table-expanded-row .ant-table').first()).toBeVisible();
  }
  expect(errors).toEqual([]);
});
