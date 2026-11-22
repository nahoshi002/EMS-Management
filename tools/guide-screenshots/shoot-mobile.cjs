// Chụp màn đăng nhập app di động cho tài liệu hướng dẫn (images/mobile-01-dang-nhap.jpg) từ bản export web của app.
// Bản export (không phải __DEV__) chỉ có đăng nhập OIDC – đúng màn người dùng thấy; các màn sau đăng nhập cần tài khoản thật
// trên UAT nên không chụp tự động ở đây.
// Yêu cầu: (trong mobile/)  node node_modules/expo/bin/cli export --platform web --output-dir <thư-mục>
//   node tools/guide-screenshots/shoot-mobile.cjs <thư-mục-export>
const fs = require('node:fs');
const http = require('node:http');
const path = require('node:path');

const repo = path.resolve(__dirname, '..', '..');
const { chromium } = require(path.join(repo, 'web', 'node_modules', '@playwright', 'test'));
const root = path.resolve(process.argv[2] ?? '');
const out = path.join(repo, 'EMS-Management', 'EMS_repo_starter', 'docs', 'guides', 'images');
if (!fs.existsSync(path.join(root, 'index.html'))) throw new Error('Thiếu bản export web của app (tham số 1).');

const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json', '.png': 'image/png',
  '.ico': 'image/x-icon', '.ttf': 'font/ttf', '.svg': 'image/svg+xml' };
const resolve = (p) => [p, `${p}.html`, path.join(p, 'index.html')].find((c) => c.startsWith(root) && fs.existsSync(c) && fs.statSync(c).isFile());
const server = http.createServer((req, res) => {
  const target = resolve(path.join(root, decodeURIComponent(new URL(req.url, 'http://x').pathname))) ?? path.join(root, 'index.html');
  res.writeHead(200, { 'Content-Type': types[path.extname(target)] ?? 'application/octet-stream' });
  fs.createReadStream(target).pipe(res);
}).listen(8090);

(async () => {
  const browser = await chromium.launch({ channel: 'chrome' });
  const page = await (await browser.newContext({ viewport: { width: 390, height: 844 }, locale: 'vi-VN' })).newPage();
  await page.goto('http://localhost:8090/');
  await page.getByLabel('Địa chỉ máy chủ').waitFor();
  await page.getByLabel('Địa chỉ máy chủ').fill('https://ems.nah.local');
  await page.waitForTimeout(800);
  await page.screenshot({ path: path.join(out, 'mobile-01-dang-nhap.jpg'), type: 'jpeg', quality: 75, fullPage: true });
  console.log('Đã chụp mobile-01-dang-nhap.jpg');
  await browser.close();
  server.close();
})().catch((e) => { console.error('LỖI', e.message); server.close(); process.exit(1); });
