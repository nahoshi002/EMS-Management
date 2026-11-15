// Chụp lại ảnh màn hình web cho tài liệu hướng dẫn (EMS-Management/EMS_repo_starter/docs/guides/images).
// Yêu cầu: đã build web (node web/node_modules/vite/bin/vite.js build trong web/), API dev chạy ở http://localhost:5080 trên CSDL THỬ,
// tài khoản thử toàn quyền (mặc định "toanquyen"). Danh sách màn hình đọc từ menu web/src/layout/nav.tsx.
//   node tools/guide-screenshots/shoot-web.cjs [tên-đăng-nhập]
const fs = require('node:fs');
const http = require('node:http');
const path = require('node:path');

const repo = path.resolve(__dirname, '..', '..');
const { chromium } = require(path.join(repo, 'web', 'node_modules', '@playwright', 'test'));
const dist = path.join(repo, 'web', 'dist');
const out = path.join(repo, 'EMS-Management', 'EMS_repo_starter', 'docs', 'guides', 'images');
const login = process.argv[2] ?? 'toanquyen';
if (!fs.existsSync(path.join(dist, 'index.html'))) throw new Error('Chưa build web (web/dist).');
fs.mkdirSync(out, { recursive: true });

const nav = fs.readFileSync(path.join(repo, 'web', 'src', 'layout', 'nav.tsx'), 'utf8');
const pages = [{ path: '/', name: 'home' }, ...[...nav.matchAll(/path: '(\/[a-z0-9/-]+)'/g)].map((m) => m[1]), '/me/profile']
  .map((p) => (typeof p === 'string' ? { path: p, name: p.slice(1).replace(/\//g, '-') } : p));

const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.svg': 'image/svg+xml' };
const server = http.createServer((req, res) => {
  if (req.url.startsWith('/api/')) {
    const p = http.request({ host: 'localhost', port: 5080, path: req.url, method: req.method, headers: req.headers }, (r) => { res.writeHead(r.statusCode, r.headers); r.pipe(res); });
    req.pipe(p);
    return;
  }
  const file = path.resolve(dist, '.' + decodeURIComponent(new URL(req.url, 'http://x').pathname));
  const target = file.startsWith(dist) && fs.existsSync(file) && fs.statSync(file).isFile() ? file : path.join(dist, 'index.html');
  res.writeHead(200, { 'Content-Type': types[path.extname(target)] ?? 'application/octet-stream' });
  fs.createReadStream(target).pipe(res);
}).listen(8092);

(async () => {
  const browser = await chromium.launch({ channel: 'chrome' });
  const page = await (await browser.newContext({ viewport: { width: 1440, height: 900 }, locale: 'vi-VN' })).newPage();
  const shot = (name) => page.screenshot({ path: path.join(out, `${name}.jpg`), type: 'jpeg', quality: 70 });
  await page.goto('http://localhost:8092/login');
  await page.waitForTimeout(800);
  await shot('login');
  await page.getByLabel('Mã công ty').fill('NAH');
  await page.getByLabel('Tên đăng nhập').fill(login);
  await page.getByRole('button', { name: 'Đăng nhập' }).click();
  await page.waitForURL((u) => !u.pathname.startsWith('/login'));
  for (const { path: p, name } of pages) {
    await page.goto(`http://localhost:8092${p}`);
    await page.waitForLoadState('networkidle').catch(() => {});
    await page.waitForTimeout(800);
    await shot(name);
  }
  console.log(`Đã chụp ${pages.length + 1} màn hình vào ${out}`);
  await browser.close();
  server.close();
})().catch((e) => { console.error('LỖI', e.message); server.close(); process.exit(1); });
