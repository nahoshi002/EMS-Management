import { readFileSync } from 'node:fs';
import { expect, test, type Page } from '@playwright/test';
import { apiUrl, bearer, devToken, loginAs } from './helpers';

/**
 * CSP của nginx (web/nginx/security-headers.conf) với bản build production + Google Maps (quyết định 2026-11-23). Chỉ chạy khi E2E_CSP=1 và E2E_WEB_URL
 * trỏ tới bản build (vite preview): bản dev của Vite có script nội tuyến (react-refresh) nên luôn vi phạm "script-src 'self'".
 *   npx vite build --outDir dist-csp && npx vite preview --outDir dist-csp --port 4173
 *   E2E_CSP=1 E2E_WEB_URL=http://localhost:4173 npx playwright test e2e/csp.e2e.ts
 * Header CSP đọc đúng từ tệp cấu hình nginx rồi gắn vào trang (thay biến $ems_form_action bằng 'self') – sửa CSP ở đó thì kiểm thử này đi theo.
 */
test.skip(process.env.E2E_CSP !== '1', 'Đặt E2E_CSP=1 và chạy trên bản build (vite preview).');

const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const conf = readFileSync(new URL('../nginx/security-headers.conf', import.meta.url), 'utf8');
const csp = /add_header Content-Security-Policy "([^"]+)"/.exec(conf)![1].replace('$ems_form_action', "'self'");

async function withCsp(page: Page): Promise<string[]> {
  const violations: string[] = [];
  await page.exposeFunction('__cspViolation', (v: string) => violations.push(v));
  await page.addInitScript(() => {
    document.addEventListener('securitypolicyviolation', (e) =>
      (window as unknown as { __cspViolation: (v: string) => void }).__cspViolation(`${e.violatedDirective} ${e.blockedURI}`));
  });
  // Gắn CSP như nginx cho mọi trang HTML của SPA.
  await page.route('**/*', async (route) => {
    if (route.request().resourceType() !== 'document') return route.continue();
    const response = await route.fetch();
    await route.fulfill({ response, headers: { ...response.headers(), 'content-security-policy': csp } });
  });
  return violations;
}

test('CSP production: các trang chính và Google Maps không bị chặn', async ({ page, request }) => {
  test.setTimeout(120_000);
  const token = await devToken(request, fullUser);
  const put = (changes: unknown[]) => request.put(`${apiUrl}/api/v1/System_Setting`, { headers: bearer(token), data: { changes } });
  // Key giả: Google vẫn trả thư viện (rồi báo key sai qua gm_authFailure) – đủ để thấy mọi tài nguyên bản đồ có bị CSP chặn không.
  expect((await put([{ key: 'Maps:Google:ApiKey', value: 'AIzaSyEMS-CSP-TEST-KEY', reset: false }])).status()).toBe(200);
  try {
    const violations = await withCsp(page);
    await loginAs(page, fullUser);
    for (const path of ['/', '/crm/customers', '/sys/settings', '/eml/channel-messages']) {
      await page.goto(path);
      await page.waitForLoadState('networkidle');
    }
    await page.goto('/time/geofences');
    await page.waitForFunction(() => !!(window as unknown as { google?: { maps?: unknown } }).google?.maps, null, { timeout: 30_000 });
    await page.waitForTimeout(3000);
    expect(violations).toEqual([]);
  } finally {
    await put([{ key: 'Maps:Google:ApiKey', value: null, reset: true }]);
  }
});
