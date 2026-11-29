import { expect, test, type Page } from '@playwright/test';
import { apiUrl, bearer, collectErrors, devToken, employeeWithAccount, loginAs, uniqueCode, users } from './helpers';

/**
 * ui-gaps 2026-11-22: các ô JSON thô / UUID được thay bằng form chuẩn – kiểm form sinh đúng dữ liệu máy chủ nhận (tài khoản toàn quyền `toanquyen`).
 */
const fullUser = process.env.E2E_FULL_USER ?? 'toanquyen';
const modal = (page: Page) => page.locator('.ant-modal-wrap:visible .ant-modal-content');
const option = (page: Page) => page.locator('.ant-select-dropdown:visible .ant-select-item-option');

test('chính sách SLA: lịch làm việc theo bảng ngày/khung giờ và trạng thái dừng bằng ô chọn', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, fullUser));
  const code = uniqueCode('SLA');
  await loginAs(page, fullUser);
  await page.goto('/case/sla');
  await page.getByRole('button', { name: 'Thêm mới' }).click();
  const m = modal(page);
  await m.getByLabel('Mã').fill(code);
  await m.getByLabel('Phản hồi trong (phút)').fill('60');
  await m.getByLabel('Giải quyết trong (phút)').fill('480');
  // Thứ Bảy mặc định nghỉ → thêm một khung giờ (mặc định 07:30–11:30).
  await m.locator('.ant-table-row').filter({ hasText: 'Thứ Bảy' }).getByRole('button', { name: 'Thêm khung giờ' }).click();
  await expect(m.locator('.ant-table-row').filter({ hasText: 'Thứ Bảy' }).locator('.ant-picker-range')).toHaveCount(1);
  await expect(m.locator('.ant-select-selection-item').filter({ hasText: 'Chờ bổ sung' })).toBeVisible(); // trạng thái dừng mặc định hiện nhãn, không phải JSON
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(m).toBeHidden();

  const policies = (await (await request.get(`${apiUrl}/api/v1/SLA_Policy`, { headers })).json()) as { policy: { code: string; calendarDefinition: string; pauseStates: string } }[];
  const saved = policies.find((p) => p.policy.code === code)!.policy;
  const calendar = JSON.parse(saved.calendarDefinition);
  expect(calendar.days.Monday).toEqual([['07:30', '11:30'], ['13:00', '17:00']]);
  expect(calendar.days.Saturday).toEqual([['07:30', '11:30']]);
  expect(JSON.parse(saved.pauseStates)).toEqual(['Waiting_Info']);
  expect(errors, errors.join('\n')).toEqual([]);
});

test('chính sách lương: công thức nhập bằng form (bậc lương, phụ cấp, khấu trừ %)', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, fullUser));
  const code = uniqueCode('CSL');
  await loginAs(page, fullUser);
  await page.goto('/pay/policies');
  await page.getByRole('button', { name: 'Thêm mới' }).click();
  const m = modal(page);
  await m.getByLabel('Mã', { exact: true }).fill(code);
  await m.locator('.ant-select').filter({ hasText: 'Mã vị trí' }).first().click();
  const position = (await option(page).first().getAttribute('title')) ?? '';
  await option(page).first().click();
  await m.getByPlaceholder('Số tiền').first().fill('9000000');
  await m.getByRole('button', { name: 'Thêm khấu trừ' }).click();
  await expect(m.locator('.ant-select-selection-placeholder').filter({ hasText: 'Lương cơ bản' })).toBeVisible(); // trống = lương cơ bản
  await m.getByPlaceholder('Mã').last().fill('BHXH');
  await m.getByLabel('Tỷ lệ').last().fill('8');
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(m).toBeHidden();

  const policies = (await (await request.get(`${apiUrl}/api/v1/Salary_Policy`, { headers })).json()) as { code: string; formulaDefinition: string }[];
  const formula = JSON.parse(policies.find((p) => p.code === code)!.formulaDefinition);
  const positionCode = position.split(' · ')[0];
  expect(formula.baseSalaryByPosition[positionCode]).toBe(9000000);
  expect(formula.deductions).toEqual([{ code: 'BHXH', rate: 0.08, base: 'BaseSalary' }]);
  expect(formula.standardDays).toBe(26);
  expect(errors, errors.join('\n')).toEqual([]);
});

test('liên kết rủi ro: chọn loại rồi tìm hồ sơ theo mã/tên (không nhập UUID)', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, fullUser));
  const me = await (await request.get(`${apiUrl}/api/v1/Me`, { headers })).json();
  const projects = await (await request.get(`${apiUrl}/api/v1/Project?Page_Size=1`, { headers })).json();
  test.skip(!projects.items?.length, 'LocalDB chưa có dự án');
  const project = projects.items[0];
  const risk = await (await request.post(`${apiUrl}/api/v1/Risk`, {
    headers, data: { code: uniqueCode('RR'), name: 'Rủi ro E2E liên kết', ownerUserId: me.userId, context: 'E2E', cause: 'E2E', consequence: 'E2E' },
  })).json();

  await loginAs(page, fullUser);
  await page.goto(`/rsk/risks?open=${risk.risk.id}`);
  const drawer = page.locator('.ant-drawer-open .ant-drawer-content');
  await drawer.getByRole('button', { name: 'Thêm liên kết' }).click();
  const m = modal(page);
  await m.locator('.ant-select').first().click();
  await option(page).filter({ hasText: 'Dự án' }).click();
  await m.locator('.ant-select').nth(1).click();
  await page.keyboard.type(project.code);
  await option(page).filter({ hasText: project.code }).first().click();
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(m).toBeHidden();

  const detail = await (await request.get(`${apiUrl}/api/v1/Risk/${risk.risk.id}`, { headers })).json();
  expect(detail.links.map((l: { sourceType: string; sourceId: string }) => [l.sourceType, l.sourceId])).toContainEqual(['Project', project.id]);
  expect(errors, errors.join('\n')).toEqual([]);
});

test('chọn người phụ trách khi không có IAM.User.Read: tìm theo mã NV, không nhập ID (ui-gaps 2026-11-22)', async ({ page, request }) => {
  const errors = collectErrors(page);
  const headers = bearer(await devToken(request, users.prjRsk));
  const [person] = await (await request.get(`${apiUrl}/api/v1/Person_Name/Search?Search=${employeeWithAccount}`, { headers })).json();
  const code = uniqueCode('RR');
  await loginAs(page, users.prjRsk);
  await page.goto('/rsk/risks');
  await page.getByRole('button', { name: 'Thêm mới' }).click();
  const m = modal(page);
  await m.getByLabel('Mã').fill(code);
  await m.getByLabel('Tên', { exact: true }).fill('Rủi ro E2E chọn người');
  await m.locator('.ant-form-item').filter({ hasText: 'Chủ sở hữu' }).locator('.ant-select').click();
  await page.keyboard.type(employeeWithAccount);
  await option(page).filter({ hasText: person.name }).click();
  await expect(m.locator('.ant-select-selection-item').filter({ hasText: person.name })).toBeVisible();
  for (const label of ['Bối cảnh', 'Nguyên nhân', 'Hậu quả']) await m.getByLabel(label).fill('E2E');
  await m.getByRole('button', { name: 'Lưu' }).click();
  await expect(m).toBeHidden();

  const latest = await (await request.get(`${apiUrl}/api/v1/Risk?Sort_By=-createdAt&Page_Size=20`, { headers })).json();
  const saved = latest.items.find((r: { code: string }) => r.code === code);
  expect(saved.ownerUserId).toBe(person.userId);
  await page.goto(`/rsk/risks?open=${saved.id}`); // chi tiết hiện tên người phụ trách, không phải mã
  await expect(page.locator('.ant-drawer-open .ant-descriptions')).toContainText(person.name);
  expect(errors, errors.join('\n')).toEqual([]);
});
