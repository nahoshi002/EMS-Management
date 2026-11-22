// Kiểm tra máy chủ EMS (UAT/production) từ một máy trạm trong mạng bệnh viện, như trình duyệt/app thấy – CHỈ ĐỌC, không đăng nhập.
//   node tools/uat/check-remote.mjs https://ems.nah.local
// Chứng chỉ do CA nội bộ cấp: đặt NODE_EXTRA_CA_CERTS=<tệp CA .pem> (giống việc cài CA lên máy trạm/điện thoại).
// Mã thoát = số LỖI.
const base = (process.argv[2] ?? '').replace(/\/+$/, '');
if (!/^https?:\/\//.test(base)) {
  console.error('Cách dùng: node tools/uat/check-remote.mjs https://<EMS_SERVER_NAME>');
  process.exit(2);
}
let fails = 0;
let warns = 0;
const ok = (m) => console.log(`  ĐẠT       ${m}`);
const warn = (m) => { warns++; console.log(`  CẢNH BÁO  ${m}`); };
const bad = (m) => { fails++; console.log(`  LỖI       ${m}`); };
const section = (m) => console.log(`\n== ${m}`);
const get = (url, init = {}) => fetch(url, { redirect: 'manual', signal: AbortSignal.timeout(15000), ...init });

async function step(name, fn) {
  try {
    await fn();
  } catch (e) {
    const cause = e.cause?.code ?? e.cause?.message ?? e.message;
    if (/CERT|SELF_SIGNED|UNABLE_TO_VERIFY/.test(String(cause))) bad(`${name}: chứng chỉ TLS không được tin (${cause}) – cài CA nội bộ hoặc đặt NODE_EXTRA_CA_CERTS`);
    else bad(`${name}: ${cause}`);
  }
}

const url = new URL(base);
section(`Kết nối (${base})`);
if (url.protocol === 'https:') {
  await step('HTTP → HTTPS', async () => {
    const r = await get(`http://${url.host}/`);
    const loc = r.headers.get('location') ?? '';
    [301, 308].includes(r.status) && loc.startsWith(`https://${url.hostname}`) ? ok(`HTTP chuyển sang HTTPS (${r.status})`) : bad(`HTTP trả ${r.status} ${loc} – nginx phải chuyển 301 sang HTTPS`);
  });
} else warn('Địa chỉ dùng HTTP – UAT/production phải dùng HTTPS');

let html = '';
await step('Trang web', async () => {
  const r = await get(`${base}/`);
  html = await r.text();
  r.status === 200 && /<div id="root">/.test(html) ? ok('Trang web (SPA) trả 200') : bad(`Trang web trả ${r.status}`);
  const h = (k) => r.headers.get(k) ?? '';
  const expect = { 'strict-transport-security': /max-age=\d+/, 'x-content-type-options': /nosniff/, 'x-frame-options': /DENY/,
    'referrer-policy': /strict-origin/, 'content-security-policy': /default-src 'self'/ };
  for (const [k, re] of Object.entries(expect)) re.test(h(k)) ? ok(`Header ${k}`) : bad(`Thiếu/sai header ${k}: "${h(k)}"`);
});

await step('Sẵn sàng', async () => {
  const r = await get(`${base}/health/ready`);
  r.status === 200 ? ok('/health/ready 200 (API + CSDL sẵn sàng)') : bad(`/health/ready trả ${r.status}`);
});

section('Đăng nhập OIDC');
let discovery = null;
await step('Discovery', async () => {
  const r = await get(`${base}/.well-known/openid-configuration`);
  discovery = r.status === 200 ? await r.json() : null;
  if (!discovery) return bad(`/.well-known/openid-configuration trả ${r.status}`);
  discovery.issuer === `${base}/` ? ok(`issuer = ${discovery.issuer}`) : bad(`issuer "${discovery.issuer}" khác "${base}/" – sửa Auth__Oidc__Issuer`);
  for (const k of ['authorization_endpoint', 'token_endpoint', 'end_session_endpoint']) {
    String(discovery[k] ?? '').startsWith(base) ? ok(`${k} cùng địa chỉ`) : bad(`${k} = ${discovery[k]} (phải bắt đầu bằng ${base})`);
  }
  (discovery.code_challenge_methods_supported ?? []).includes('S256') ? ok('PKCE S256') : bad('Không hỗ trợ PKCE S256');
});
await step('Trang đăng nhập', async () => {
  const q = new URLSearchParams({ client_id: 'ems-web', redirect_uri: `${base}/auth/callback`, response_type: 'code', scope: 'openid profile offline_access',
    state: 'check', code_challenge: 'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM', code_challenge_method: 'S256' });
  const r = await get(`${base}/connect/authorize?${q}`);
  const loc = r.headers.get('location') ?? '';
  if (r.status !== 302 || !loc.includes('/account/login')) return bad(`/connect/authorize trả ${r.status} ${loc} – kiểm tra client ems-web (RedirectUris = ${base}/auth/callback)`);
  ok('Client ems-web nhận địa chỉ quay về /auth/callback');
  const page = await get(new URL(loc, base));
  const body = await page.text();
  page.status === 200 && /name="__af"/.test(body) && /name="password"/.test(body) ? ok('Trang /account/login hiển thị (có chống giả mạo)') : bad(`/account/login trả ${page.status}`);
  /form-action[^;]*emsnah:/.test(page.headers.get('content-security-policy') ?? '') ? ok('CSP trang đăng nhập cho phép quay về app (emsnah:)')
    : bad('CSP của /account/ thiếu form-action emsnah: – app di động không quay về được sau đăng nhập');
});
await step('Client app di động', async () => {
  const q = new URLSearchParams({ client_id: 'ems-mobile', redirect_uri: 'emsnah://auth/callback', response_type: 'code', scope: 'openid offline_access',
    state: 'check', code_challenge: 'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM', code_challenge_method: 'S256' });
  const r = await get(`${base}/connect/authorize?${q}`);
  r.status === 302 && (r.headers.get('location') ?? '').includes('/account/login') ? ok('Client ems-mobile nhận emsnah://auth/callback') : bad(`ems-mobile: /connect/authorize trả ${r.status}`);
});

section('Chặn truy cập trái phép');
await step('API không token', async () => {
  const r = await get(`${base}/api/v1/Me`);
  r.status === 401 ? ok('/api/v1/Me không token → 401') : bad(`/api/v1/Me không token trả ${r.status}`);
});
await step('Công cụ dev', async () => {
  const dev = await get(`${base}/api/v1/Auth/Dev-Token`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: '{}' });
  dev.status === 404 ? ok('Dev-Token tắt (404)') : bad(`Dev-Token trả ${dev.status} – máy chủ không chạy Production`);
  for (const p of ['/scalar', '/openapi/v1.json']) {
    const r = await get(`${base}${p}`);
    const text = r.status === 200 ? await r.text() : '';
    // SPA trả index.html cho đường dẫn lạ – chỉ coi là lộ khi nội dung đúng là tài liệu API.
    /"openapi"\s*:|scalar/i.test(text) && !text.includes('<div id="root">') ? bad(`${p} đang mở – tắt tài liệu API ngoài Development`) : ok(`${p} không mở`);
  }
});

console.log(`\nKết quả: ${fails} lỗi, ${warns} cảnh báo.`);
process.exit(fails);
