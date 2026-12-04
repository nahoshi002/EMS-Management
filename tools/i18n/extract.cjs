// Trích câu tiếng Việt cần dịch của máy chủ (ADR-0013) theo từng project và ghi/gộp vào <project>/Localization/en.json
// (giữ bản dịch đã có; câu mới để rỗng – điền sau). Nguồn câu:
//  - chuỗi thường trong lời gọi tạo lỗi Error.X(…), new Error(…), Invalid(…), Field(…)
//  - đối số đầu của Texts.T("…") / Texts.F("…") / LocalizedText.Encode("…")
//  - [PermissionInfo("tên", "mô tả")]
//  - MỌI chuỗi tiếng Việt trong tệp danh mục: SettingCatalog, ExportTitles, RoleTemplateData, CorrectionPolicy, PortalNotifier (Titles)
//  - ModelCatalog.g.cs (danh mục bảng/trường của công cụ sửa dữ liệu) → Localization/en.catalog.json
// Dùng (từ gốc repo): node tools/i18n/extract.cjs src [--report] [--only=Asset,Documents] [--catalog]
//   --report: chỉ in số câu thiếu, không ghi; --catalog: ghi cả en.catalog.json (danh mục bảng/trường).
const fs = require('fs'), path = require('path');
const VI = /[\u00C0-\u1EF9\u0110\u0111]/;
const ROOT = require("path").resolve(process.argv[2] ?? "src");
const REPORT = process.argv.includes('--report');
// --only=Asset,Documents : chỉ các project có đường dẫn chứa một trong các tên (agent chạy song song không ghi đè nhau)
const ONLY = (process.argv.find((a) => a.startsWith('--only=')) ?? '').slice(7).split(',').filter(Boolean);
const WHOLE = /(SettingCatalog|ExportTitles|RoleTemplateData|CorrectionPolicy|PortalNotifier)\.cs$/;
const CATALOG = /ModelCatalog\.g\.cs$/;

function walk(d, o = []) {
  for (const e of fs.readdirSync(d, { withFileTypes: true })) {
    if (['bin', 'obj', 'Migrations'].includes(e.name)) continue;
    const p = path.join(d, e.name);
    if (e.isDirectory()) walk(p, o); else if (p.endsWith('.cs')) o.push(p);
  }
  return o;
}
function skipString(s, i) { i++; while (i < s.length) { if (s[i] === '\\') { i += 2; continue; } if (s[i] === '"') return i + 1; i++; } return i; }
function matchParen(s, i) {
  let depth = 0;
  for (; i < s.length; i++) {
    const c = s[i];
    if (c === '"') { i = skipString(s, i) - 1; continue; }
    if (c === '(') depth++; else if (c === ')') { depth--; if (depth === 0) return i; }
  }
  return -1;
}
const unescape = (lit) => lit.replace(/\\(["\\nrt])/g, (m, c) => ({ n: '\n', r: '\r', t: '\t', '"': '"', '\\': '\\' }[c]));
function plainLiterals(span) {
  const out = [];
  for (let k = 0; k < span.length; k++) {
    if (span[k] !== '"') continue;
    const end = skipString(span, k);
    const prev = span[k - 1];
    if (prev !== '$' && prev !== '@') {
      const lit = span.slice(k + 1, end - 1);
      if (VI.test(lit)) out.push(unescape(lit));
    }
    k = end - 1;
  }
  return out;
}
function projectOf(file) {
  let d = path.dirname(file);
  while (d.length > ROOT.length) {
    if (fs.readdirSync(d).some((f) => f.endsWith('.csproj'))) return d;
    d = path.dirname(d);
  }
  return null;
}
const CALL = /\b(Error\.(Validation|Conflict|BusinessRule|Forbidden|NotFound|Failure|Unauthorized|PreconditionFailed|PreconditionRequired)|new Error|Invalid|Field|PermissionInfo)\(/g;
const TEXTS = /(Texts\.[TF]|LocalizedText\.Encode)\(\s*"((?:[^"\\]|\\.)*)"/g;
const sets = new Map(); // key: <projectDir>|<file name> → Set
const add = (dir, file, text) => { const k = dir + '|' + file; (sets.get(k) ?? sets.set(k, new Set()).get(k)).add(text); };
for (const file of walk(ROOT)) {
  // bỏ dòng chú thích (// và ///) – tránh lấy ví dụ trong tài liệu XML
  const s = fs.readFileSync(file, 'utf8').split('\n').filter((l) => !/^\s*\/\//.test(l)).join('\n');
  const dir = projectOf(file);
  if (!dir) continue;
  if (ONLY.length && !ONLY.some((o) => dir.includes(o))) continue;
  // en.catalog.json chỉ ghi khi có --catalog (một agent riêng dịch tệp này)
  if (CATALOG.test(file)) { if (process.argv.includes('--catalog')) for (const t of plainLiterals(s)) add(dir, 'en.catalog.json', t); continue; }
  if (WHOLE.test(file)) { for (const t of plainLiterals(s)) add(dir, 'en.json', t); }
  for (const m of s.matchAll(TEXTS)) add(dir, 'en.json', unescape(m[2]));
  for (const m of s.matchAll(CALL)) {
    const open = m.index + m[0].length - 1;
    const close = matchParen(s, open);
    if (close < 0) continue;
    for (const t of plainLiterals(s.slice(open, close + 1))) add(dir, 'en.json', t);
  }
}
let total = 0, missing = 0;
for (const [key, set] of [...sets].sort()) {
  const [dir, name] = key.split('|');
  const target = path.join(dir, 'Localization', name);
  const existing = fs.existsSync(target) ? JSON.parse(fs.readFileSync(target, 'utf8')) : {};
  const obj = { ...existing };
  for (const k of set) if (!(k in obj)) obj[k] = '';
  const sorted = Object.fromEntries(Object.keys(obj).sort().map((k) => [k, obj[k]]));
  const empty = Object.values(sorted).filter((v) => !v).length;
  total += set.size; missing += empty;
  console.log(`${path.basename(dir)}/${name}: ${set.size} câu, thiếu ${empty}`);
  if (!REPORT && set.size > 0) { fs.mkdirSync(path.dirname(target), { recursive: true }); fs.writeFileSync(target, JSON.stringify(sorted, null, 2) + '\n'); }
}
console.log('TOTAL', total, 'MISSING', missing);
