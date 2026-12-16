// Chụp các màn sau đăng nhập của app di động cho tài liệu hướng dẫn (images/mobile-02…12) từ BẢN XEM THỬ trên trình duyệt (Expo web dev).
// Khi chưa có UAT/điện thoại: chạy API Development (http://localhost:5080, có Dev-Token, CORS cho 8081) và Expo web:
//   (trong mobile/)  npx expo start --web --port 8081
//   node tools/guide-screenshots/shoot-mobile-dev.cjs [tên-đăng-nhập]     (mặc định "toanquyen", dữ liệu thử trên LocalDB)
// Màn đăng nhập (mobile-01) vẫn chụp từ bản export bằng shoot-mobile.cjs (bản phát hành không có Dev-Token).
const path = require('node:path');

const repo = path.resolve(__dirname, '..', '..');
const { chromium } = require(path.join(repo, 'web', 'node_modules', '@playwright', 'test'));
const out = path.join(repo, 'docs', 'guides', 'images');
const login = process.argv[2] ?? 'toanquyen';
const APP = process.env.SHOOT_APP_URL ?? 'http://localhost:8081';
const API = process.env.SHOOT_API_URL ?? 'http://localhost:5080';

const SCREENS = [
  { path: '/', name: 'mobile-02-trang-chu' },
  { path: '/time', name: 'mobile-03-cham-cong' },
  { path: '/work', name: 'mobile-05-viec-cua-toi' },
  { path: '/notifications', name: 'mobile-06-thong-bao' },
  { path: '/me', name: 'mobile-07-ca-nhan' },
  { path: '/equipment', name: 'mobile-08-thiet-bi', after: async (page) => {
    await page.getByLabel('Tìm thiết bị theo mã hoặc tên').fill('TB');
    await page.waitForTimeout(1500);
  } },
  { path: '/leave', name: 'mobile-09-don-nghi' },
  { path: '/payslips', name: 'mobile-10-phieu-luong' },
  { path: '/swaps', name: 'mobile-11-doi-ca' },
  { path: '/profile', name: 'mobile-12-ho-so' },
  { path: '/attachments', name: 'mobile-13-tai-tep-dinh-kem', after: async (page) => {
    await page.getByTestId('attach-context-CER.Credential').click();
    await page.waitForTimeout(1500);
  } },
];

(async () => {
  const browser = await chromium.launch({ channel: 'chrome' });
  const page = await (await browser.newContext({ viewport: { width: 390, height: 844 }, locale: 'vi-VN', deviceScaleFactor: 2 })).newPage();
  // Lỗi React/JS trong lúc chụp (vd "<button> cannot contain a nested <button>") – in ra để sửa trước khi dùng ảnh.
  const errors = [];
  page.on('pageerror', (e) => errors.push(e.message));
  page.on('console', (m) => { if (m.type() === 'error') errors.push(m.text().slice(0, 200)); });
  await page.goto(`${APP}/`);
  await page.getByLabel('Địa chỉ máy chủ').waitFor({ timeout: 120_000 }); // lần đầu Metro đóng gói có thể lâu
  await page.getByLabel('Địa chỉ máy chủ').fill(API);
  await page.getByLabel('Tên đăng nhập').fill(login);
  await page.getByRole('button', { name: 'Đăng nhập nhanh (Dev-Token)' }).click();
  await page.getByText(`Xin chào, ${login}`).waitFor({ timeout: 30_000 });
  for (const s of SCREENS) {
    await page.goto(`${APP}${s.path}`);
    await page.waitForLoadState('networkidle').catch(() => {});
    await page.waitForTimeout(1500);
    if (s.after) await s.after(page);
    await page.screenshot({ path: path.join(out, `${s.name}.jpg`), type: 'jpeg', quality: 75 });
  }
  console.log(`Đã chụp ${SCREENS.length} màn app vào ${out}`);
  if (errors.length > 0) console.log(`CẢNH BÁO – lỗi trên trang:\n${[...new Set(errors)].join('\n')}`);
  await browser.close();
})().catch((e) => { console.error('LỖI', e.message); process.exit(1); });
