import { expect, test } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, loginAs } from './helpers';

/**
 * ui-gaps 2026-11-22: 20 API danh sách nhận Search nhưng bỏ qua → ô "Nhập mã hoặc tên…" không lọc. Quét MỌI API danh sách trong OpenAPI:
 * từ khóa không thể khớp phải trả 0 bản ghi (tài khoản toàn quyền `toanquyen`).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';

test('mọi API danh sách nhận Search: từ khóa không khớp → 0 bản ghi', async ({ request }) => {
  test.setTimeout(120_000);
  const headers = bearer(await devToken(request, fullUser));
  const spec = await (await request.get(`${apiUrl}/openapi/v1.json`)).json();
  const ignored: string[] = [];
  let checked = 0;
  for (const [path, ops] of Object.entries<{ get?: { parameters?: { name: string; required?: boolean }[] } }>(spec.paths)) {
    const params = ops.get?.parameters ?? [];
    if (path.includes('{') || !params.some((p) => p.name === 'Search') || params.some((p) => p.required)) continue;
    const all = await request.get(`${apiUrl}${path}?Page_Size=1`, { headers });
    if (!all.ok()) continue;
    const total = (await all.json()).totalCount;
    if (!total) continue; // chưa có dữ liệu thì không kết luận được
    checked++;
    const found = (await (await request.get(`${apiUrl}${path}?Page_Size=1&Search=zzqqxx-khong-khop`, { headers })).json()).totalCount;
    if (found !== 0) ignored.push(`${path}: ${found}/${total}`);
  }
  expect(checked).toBeGreaterThan(20);
  expect(ignored, 'API bỏ qua Search').toEqual([]);
});

test('Sổ rủi ro: gõ mã vào ô tìm kiếm → chỉ còn rủi ro đó', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, fullUser));
  const [risk] = (await (await request.get(`${apiUrl}/api/v1/Risk?Page_Size=1&Sort_By=-createdAt`, { headers })).json()).items;
  test.skip(!risk, 'LocalDB chưa có rủi ro');
  await loginAs(page, fullUser);
  await page.goto('/rsk/risks');
  await page.getByPlaceholder('Nhập mã hoặc tên…').fill(risk.code);
  await page.getByPlaceholder('Nhập mã hoặc tên…').press('Enter');
  const rows = page.locator('.ant-table-tbody tr.ant-table-row');
  await expect(rows).toHaveCount(1);
  await expect(rows.first()).toContainText(risk.code);
  expect(errors, errors.join('\n')).toEqual([]);
});

test('mọi API danh sách có cột lọc: điều kiện không khớp → 0 bản ghi, cột lạ → 400 (ADR-0011)', async ({ request }) => {
  test.setTimeout(120_000);
  const headers = bearer(await devToken(request, fullUser));
  const spec = await (await request.get(`${apiUrl}/openapi/v1.json`)).json();
  const problems: string[] = [];
  let checked = 0;
  for (const [path, ops] of Object.entries<{ get?: { parameters?: { name: string; required?: boolean }[] } }>(spec.paths)) {
    const params = ops.get?.parameters ?? [];
    if (path.includes('{') || !params.some((p) => p.name === 'Filter') || params.some((p) => p.required)) continue;
    const all = await request.get(`${apiUrl}${path}?Page_Size=1`, { headers });
    if (!all.ok()) continue;
    const body = await all.json();
    const text = (body.fields as { name: string; kind: string }[] | undefined)?.find((f) => f.kind === 'Text');
    if (!body.totalCount || !text) continue;
    checked++;
    const none = await request.get(`${apiUrl}${path}?Page_Size=1&Filter=${encodeURIComponent(`${text.name}~zzqqxx-khong-khop`)}`, { headers });
    if (!none.ok() || (await none.json()).totalCount !== 0) problems.push(`${path}: lọc ${text.name} không về 0 (${none.status()})`);
    const bad = await request.get(`${apiUrl}${path}?Filter=${encodeURIComponent('khongCoCot~x')}`, { headers });
    if (bad.status() !== 400) problems.push(`${path}: cột lạ → ${bad.status()}`);
  }
  expect(checked).toBeGreaterThan(10);
  expect(problems).toEqual([]);
});
