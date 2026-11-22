// Tạo tài khoản người thử UAT hàng loạt: tạo tài khoản (gắn nhân viên), gán VAI TRÒ CÓ SẴN theo phạm vi, cấp mật khẩu tạm (FR-IAM-001/003, KT-01).
// Vai trò do quản trị soạn trước trên màn Vai trò (nút "Áp dụng mẫu vai trò") – công cụ không tự tạo hay đổi quyền.
//
//   node tools/uat/accounts.mjs --server https://ems.nah.local --csv nguoi-thu.csv --out mat-khau-tam.csv [--company NAH] [--login admin]
//
// Tệp CSV (UTF-8, dòng đầu là tiêu đề, phân tách bằng dấu phẩy):
//   loginName,employeeCode,roleCode,scope,departmentCode
//   dd.lan,NV0012,DIEU_DUONG,Self,
//   tk.noi,NV0003,TRUONG_KHOA,Department,KNOI
//   kt.luong,NV0101,KE_TOAN_LUONG,Company,
// scope: Company | Department | Self; departmentCode bắt buộc khi Department. Một người nhiều vai trò: lặp lại dòng cùng loginName.
// employeeCode để trống = tài khoản dịch vụ (không gắn nhân viên).
//
// Đăng nhập: công cụ hỏi mật khẩu quản trị khi chạy (không lưu) và đăng nhập qua máy chủ OIDC như trình duyệt (client ems-web).
// Tài khoản quản trị phải đã đổi mật khẩu lần đầu. Chạy lại an toàn: tài khoản đã có thì không tạo lại, vai trò đã gán thì bỏ qua;
// chỉ cấp mật khẩu tạm cho tài khoản mới tạo (thêm --reset-password để cấp lại cho tài khoản đã có).
// Tệp --out chứa mật khẩu tạm: trao riêng từng người rồi XÓA tệp; người thử buộc đổi mật khẩu ở lần đăng nhập đầu.
// Chỉ dùng cho Development: --token <Bearer> bỏ qua đăng nhập OIDC.
import crypto from 'node:crypto';
import fs from 'node:fs';
import readline from 'node:readline';

const args = Object.fromEntries(process.argv.slice(2).reduce((acc, a, i, all) => {
  if (a.startsWith('--')) acc.push([a.slice(2), all[i + 1] && !all[i + 1].startsWith('--') ? all[i + 1] : true]);
  return acc;
}, []));
const server = String(args.server ?? '').replace(/\/+$/, '');
if (!server || !args.csv || !args.out) {
  console.error('Cách dùng: node tools/uat/accounts.mjs --server https://<máy chủ> --csv nguoi-thu.csv --out mat-khau-tam.csv [--company NAH] [--login admin]');
  process.exit(2);
}
const company = String(args.company ?? 'NAH');
const redirectUri = String(args.redirect ?? `${server}/auth/callback`);

// ---------- Đọc CSV ----------
function parseCsv(text) {
  const rows = [];
  for (const line of text.replace(/^﻿/, '').split(/\r?\n/)) {
    if (!line.trim() || line.trim().startsWith('#')) continue;
    rows.push(line.split(',').map((c) => c.trim()));
  }
  const [head, ...data] = rows;
  return data.map((r) => Object.fromEntries(head.map((h, i) => [h, r[i] ?? ''])));
}
const rows = parseCsv(fs.readFileSync(args.csv, 'utf8'));
const problems = [];
rows.forEach((r, i) => {
  if (!/^[A-Za-z0-9._-]{3,100}$/.test(r.loginName ?? '')) problems.push(`dòng ${i + 2}: loginName không hợp lệ`);
  if (!r.roleCode) problems.push(`dòng ${i + 2}: thiếu roleCode`);
  if (!['Company', 'Department', 'Self'].includes(r.scope)) problems.push(`dòng ${i + 2}: scope phải là Company, Department hoặc Self`);
  if (r.scope === 'Department' && !r.departmentCode) problems.push(`dòng ${i + 2}: scope Department cần departmentCode`);
});
if (problems.length) { console.error(problems.join('\n')); process.exit(2); }

// ---------- Đăng nhập OIDC (mã ủy quyền + PKCE, như web) ----------
function ask(question, hidden = false) {
  return new Promise((resolve) => {
    const rl = readline.createInterface({ input: process.stdin, output: process.stdout, terminal: hidden && process.stdin.isTTY });
    if (hidden && process.stdin.isTTY) rl._writeToOutput = (s) => { if (s.includes(question)) rl.output.write(s); };
    rl.question(question, (a) => { rl.close(); if (hidden && process.stdin.isTTY) process.stdout.write('\n'); resolve(a); });
  });
}
const b64url = (b) => b.toString('base64').replace(/=+$/, '').replace(/\+/g, '-').replace(/\//g, '_');
async function oidcLogin() {
  const login = String(args.login ?? (await ask('Tài khoản quản trị: ')));
  const password = await ask('Mật khẩu: ', true);
  const jar = new Map();
  const cookie = () => [...jar].map(([k, v]) => `${k}=${v}`).join('; ');
  const call = async (url, init = {}) => {
    const r = await fetch(new URL(url, server), { redirect: 'manual', ...init, headers: { ...(init.headers ?? {}), cookie: cookie() } });
    for (const c of r.headers.getSetCookie?.() ?? []) { const [kv] = c.split(';'); const i = kv.indexOf('='); jar.set(kv.slice(0, i), kv.slice(i + 1)); }
    return r;
  };
  const verifier = b64url(crypto.randomBytes(32));
  const challenge = b64url(crypto.createHash('sha256').update(verifier).digest());
  const state = b64url(crypto.randomBytes(12));
  const q = new URLSearchParams({ client_id: 'ems-web', redirect_uri: redirectUri, response_type: 'code', scope: 'openid profile', state,
    code_challenge: challenge, code_challenge_method: 'S256' });
  let r = await call(`/connect/authorize?${q}`);
  let loc = r.headers.get('location') ?? '';
  if (!loc.includes('/account/login')) throw new Error(`/connect/authorize trả ${r.status} – kiểm tra client ems-web và --redirect`);
  const page = await (await call(loc)).text();
  const af = (page.match(/name="__af" value="([^"]+)"/) ?? [])[1];
  const returnUrl = new URL(loc, server).searchParams.get('returnUrl') ?? '';
  r = await call('/account/login', { method: 'POST', headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ companyCode: company, loginName: login, password, returnUrl, __af: af ?? '' }) });
  loc = r.headers.get('location') ?? '';
  if (r.status === 200) {
    const msg = ((await r.text()).match(/role="alert">([^<]+)</) ?? [])[1];
    throw new Error(`Đăng nhập không thành công: ${msg ? msg.replace(/&#x([0-9a-f]+);/gi, (_, h) => String.fromCodePoint(parseInt(h, 16))).replace(/&quot;/g, '"').replace(/&amp;/g, '&') : 'sai thông tin hoặc tài khoản bị khóa'}`);
  }
  if (loc.includes('/account/change-password')) throw new Error('Tài khoản quản trị phải đổi mật khẩu lần đầu trên trình duyệt trước khi dùng công cụ.');
  for (let i = 0; i < 5 && !loc.startsWith(redirectUri); i++) { r = await call(loc); loc = r.headers.get('location') ?? ''; }
  const back = new URL(loc);
  if (back.searchParams.get('state') !== state || !back.searchParams.get('code')) throw new Error(`Không nhận được mã ủy quyền (${back.searchParams.get('error') ?? r.status})`);
  const t = await fetch(`${server}/connect/token`, { method: 'POST', headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body: new URLSearchParams({ grant_type: 'authorization_code', code: back.searchParams.get('code'), redirect_uri: redirectUri, client_id: 'ems-web', code_verifier: verifier }) });
  if (!t.ok) throw new Error(`/connect/token trả ${t.status}`);
  return (await t.json()).access_token;
}

// ---------- API ----------
let token;
try {
  token = args.token ? String(args.token) : await oidcLogin();
} catch (e) {
  console.error(`LỖI đăng nhập: ${e.message}`);
  process.exit(1);
}
async function api(method, path, body) {
  const r = await fetch(`${server}/api/v1${path}`, {
    method, headers: { Authorization: `Bearer ${token}`, ...(body ? { 'Content-Type': 'application/json' } : {}) }, body: body ? JSON.stringify(body) : undefined,
  });
  const text = await r.text();
  const json = text ? JSON.parse(text) : null;
  if (!r.ok) throw new Error(`${method} ${path} → ${r.status} ${json?.detail ?? json?.title ?? ''}`.trim());
  return json;
}
const search = async (path, code, key = 'code') =>
  ((await api('GET', `${path}?Search=${encodeURIComponent(code)}&Page_Size=50`)).items ?? []).find((x) => String(x[key]).toLowerCase() === code.toLowerCase());
const cache = new Map();
const once = (k, f) => (cache.has(k) ? cache.get(k) : (cache.set(k, f()), cache.get(k)));

const results = [];
for (const login of [...new Set(rows.map((r) => r.loginName))]) {
  const mine = rows.filter((r) => r.loginName === login);
  const note = [];
  let created = false;
  try {
    // Kiểm đủ vai trò, đơn vị, nhân viên TRƯỚC khi tạo – dòng sai không để lại tài khoản dở dang.
    const plan = [];
    for (const r of mine) {
      const role = await once(`r:${r.roleCode}`, () => search('/Role', r.roleCode));
      if (!role) throw new Error(`không có vai trò ${r.roleCode} (soạn trên màn Vai trò trước)`);
      const dept = r.scope === 'Department' ? await once(`d:${r.departmentCode}`, () => search('/Department', r.departmentCode)) : null;
      if (r.scope === 'Department' && !dept) throw new Error(`không có đơn vị ${r.departmentCode}`);
      plan.push({ r, role, dept });
    }
    const employeeCode = mine.find((r) => r.employeeCode)?.employeeCode;
    let user = await search('/User', login, 'loginName');
    if (!user) {
      const employee = employeeCode ? await once(`e:${employeeCode}`, () => search('/Employee', employeeCode)) : null;
      if (employeeCode && !employee) throw new Error(`không có nhân viên ${employeeCode} (hoặc thiếu quyền HR.Employee.Read)`);
      user = await api('POST', '/User', { loginName: login, type: employee ? 'Employee' : 'Service', employeeId: employee?.id ?? null, identitySubject: null });
      created = true;
      note.push('tạo mới');
    } else note.push('đã có');
    const current = await api('GET', `/User/${user.id}/Roles`);
    for (const { r, role, dept } of plan) {
      const already = (current ?? []).some((x) => x.roleId === role.id && x.scopeType === r.scope && (x.scopeId ?? null) === (dept?.id ?? null) && x.isEffective);
      if (already) { note.push(`${r.roleCode}: đã gán`); continue; }
      await api('POST', `/User/${user.id}/Roles`, { roleId: role.id, scopeType: r.scope, scopeId: dept?.id ?? null, effectiveFrom: null, effectiveTo: null });
      note.push(`${r.roleCode}/${r.scope}${dept ? `:${r.departmentCode}` : ''}`);
    }
    let password = '';
    if (created || args['reset-password']) {
      try {
        password = (await api('POST', `/User/${user.id}/Temporary_Password`)).password;
      } catch (e) {
        throw new Error(`${note.join('; ')} – chưa cấp được mật khẩu tạm (${e.message}); sửa quyền rồi chạy lại với --reset-password`);
      }
    }
    results.push({ login, password, note: note.join('; ') });
    console.log(`  ĐẠT  ${login}: ${note.join('; ')}${password ? '; đã cấp mật khẩu tạm' : ''}`);
  } catch (e) {
    results.push({ login, password: '', note: `LỖI: ${e.message}` });
    console.log(`  LỖI  ${login}: ${e.message}`);
  }
}
const esc = (s) => (/[",]/.test(s) ? `"${s.replace(/"/g, '""')}"` : s);
fs.writeFileSync(args.out, `﻿loginName,matKhauTam,ghiChu\n${results.map((r) => [r.login, r.password, r.note].map(esc).join(',')).join('\n')}\n`, { mode: 0o600 });
const failed = results.filter((r) => r.note.startsWith('LỖI')).length;
console.log(`\n${results.length - failed}/${results.length} tài khoản xong. Mật khẩu tạm ghi ở ${args.out} – trao riêng từng người rồi xóa tệp.`);
process.exit(failed);
