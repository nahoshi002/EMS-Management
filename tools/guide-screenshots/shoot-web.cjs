// Chụp lại ảnh màn hình web cho tài liệu hướng dẫn (EMS-Management/EMS_repo_starter/docs/guides/images).
// Yêu cầu:
//  - build web ở chế độ dev-token để chụp nhanh mọi màn hình bằng tài khoản thử:
//      (trong web/)  VITE_AUTH_MODE=dev-token node node_modules/vite/bin/vite.js build
//  - API dev chạy ở http://localhost:5080 trên CSDL THỬ (Development: có Dev-Token và máy chủ OIDC với client ems-web
//    quay về http://localhost:5173/auth/callback – vì vậy trang chụp phục vụ ở cổng 5173; tắt Vite dev trước khi chạy);
//  - tài khoản thử toàn quyền (mặc định "toanquyen").
//   node tools/guide-screenshots/shoot-web.cjs [tên-đăng-nhập]
// Danh sách màn hình đọc từ menu web/src/layout/nav.tsx; thêm vài cảnh biểu mẫu (SCENES) và màn đăng nhập thật của máy chủ OIDC.
const fs = require('node:fs');
const http = require('node:http');
const path = require('node:path');

const repo = path.resolve(__dirname, '..', '..');
const { chromium } = require(path.join(repo, 'web', 'node_modules', '@playwright', 'test'));
const dist = path.join(repo, 'web', 'dist');
const out = path.join(repo, 'EMS-Management', 'EMS_repo_starter', 'docs', 'guides', 'images');
const login = process.argv[2] ?? 'toanquyen';
const PORT = Number(process.env.SHOOT_PORT ?? 5173);
const API = { host: 'localhost', port: 5080 };
if (!fs.existsSync(path.join(dist, 'index.html'))) throw new Error('Chưa build web (web/dist).');
fs.mkdirSync(out, { recursive: true });

const nav = fs.readFileSync(path.join(repo, 'web', 'src', 'layout', 'nav.tsx'), 'utf8');
const pages = [{ path: '/', name: 'home' }, ...[...nav.matchAll(/path: '(\/[a-z0-9/-]+)'/g)].map((m) => m[1]), '/me/profile']
  .map((p) => (typeof p === 'string' ? { path: p, name: p.slice(1).replace(/\//g, '-') } : p));

// Đường dẫn chuyển sang API (giống nginx production): API, đăng nhập OIDC, trang tài khoản.
const PROXIED = ['/api/', '/connect/', '/account/', '/.well-known/', '/health'];
const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml' };
const server = http.createServer((req, res) => {
  if (PROXIED.some((p) => req.url.startsWith(p))) {
    const p = http.request({ ...API, path: req.url, method: req.method, headers: req.headers }, (r) => { res.writeHead(r.statusCode, r.headers); r.pipe(res); });
    p.on('error', () => { res.writeHead(502); res.end('API không chạy'); });
    req.pipe(p);
    return;
  }
  const file = path.resolve(dist, '.' + decodeURIComponent(new URL(req.url, 'http://x').pathname));
  const target = file.startsWith(dist) && fs.existsSync(file) && fs.statSync(file).isFile() ? file : path.join(dist, 'index.html');
  res.writeHead(200, { 'Content-Type': types[path.extname(target)] ?? 'application/octet-stream' });
  fs.createReadStream(target).pipe(res);
}).listen(PORT);

async function api(method, url, token, body, headers = {}) {
  const res = await fetch(`http://${API.host}:${API.port}${url}`, {
    method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}), ...headers },
    body: body ? JSON.stringify(body) : undefined,
  });
  if (!res.ok) throw new Error(`${method} ${url} → ${res.status} ${await res.text()}`);
  return res.status === 204 ? null : res.json();
}

(async () => {
  const browser = await chromium.launch({ channel: 'chrome' });
  const page = await (await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'vi-VN' })).newPage();
  const shot = async (name) => { await page.waitForTimeout(800); await page.screenshot({ path: path.join(out, `${name}.jpg`), type: 'jpeg', quality: 70 }); };
  const modal = () => page.locator('.ant-modal-wrap:visible .ant-modal-content');
  const base = `http://localhost:${PORT}`;

  // Màn đăng nhập thật (máy chủ OIDC trong API) – người dùng UAT/production thấy trang này.
  await page.goto(`${base}/login`);
  await page.getByRole('button', { name: 'Đăng nhập bằng tài khoản EMS' }).click();
  await page.waitForURL((u) => u.pathname.startsWith('/account/login'));
  await shot('login');

  // Các màn hình còn lại: đăng nhập nhanh bằng Dev-Token (chỉ Development).
  await page.goto(`${base}/login`);
  await page.getByLabel('Mã công ty').fill('NAH');
  await page.getByLabel('Tên đăng nhập').fill(login);
  await page.locator('form').getByRole('button', { name: 'Đăng nhập' }).click();
  await page.waitForURL((u) => !u.pathname.startsWith('/login'));
  for (const { path: p, name } of pages) {
    await page.goto(`${base}${p}`);
    await page.waitForLoadState('networkidle').catch(() => {});
    await shot(name);
  }

  // Cảnh biểu mẫu (ui-gaps 2026-11-22): form thay JSON/UUID và hộp so sánh khi xung đột phiên bản.
  const SCENES = [
    { name: 'case-sla-form', path: '/case/sla', open: () => page.getByRole('button', { name: 'Thêm mới' }).click() },
    { name: 'pay-policy-form', path: '/pay/policies', open: () => page.getByRole('button', { name: 'Thêm mới' }).click() },
    { name: 'rsk-action-form', path: '/rsk/actions', open: () => page.getByRole('button', { name: 'Thêm mới' }).click() },
  ];
  for (const s of SCENES) {
    await page.goto(`${base}${s.path}`);
    await page.waitForLoadState('networkidle').catch(() => {});
    await s.open();
    await modal().waitFor();
    await shot(s.name);
  }

  // Khung thông báo thu gọn ở chuông (2026-11-22).
  await page.goto(`${base}/`);
  await page.waitForLoadState('networkidle').catch(() => {});
  await page.getByRole('button', { name: /^Thông báo/ }).click();
  await page.getByTestId('notification-panel').locator('[data-notification]').first().waitFor().catch(() => {});
  await shot('notifications-popup');

  // Hộp so sánh: mở form sửa loại văn bản, "người khác" sửa qua API, rồi Lưu.
  const token = (await api('POST', '/api/v1/Auth/Dev-Token', null, { companyCode: 'NAH', loginName: login })).accessToken;
  const code = `HD${Date.now().toString(36).toUpperCase()}`.slice(0, 20);
  const type = await api('POST', '/api/v1/Document_Type', token, { code, name: 'Hướng dẫn nội bộ', symbol: 'HDNB', retentionYears: 5 });
  await page.goto(`${base}/doc/types`);
  await page.locator('.ant-table-row').filter({ hasText: code }).getByRole('button', { name: 'Sửa' }).click();
  await modal().getByLabel('Tên loại').fill('Hướng dẫn nội bộ khoa');
  await api('PATCH', `/api/v1/Document_Type/${type.id}`, token, { code, name: 'Hướng dẫn chuyên môn', symbol: 'HDNB', retentionYears: 10 },
    { 'If-Match': `"${type.rowVersion}"` });
  await modal().getByRole('button', { name: 'Lưu' }).click();
  await modal().getByText('Hồ sơ đã được người khác thay đổi').waitFor();
  await shot('conflict-dialog');

  console.log(`Đã chụp ${pages.length + SCENES.length + 3} màn hình vào ${out}`);
  await browser.close();
  server.close();
})().catch((e) => { console.error('LỖI', e.message); server.close(); process.exit(1); });
