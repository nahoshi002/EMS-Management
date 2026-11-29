import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
// Sinh mục 7 (Phân công và danh sách ca) của docs/plan/uat-plan-*.md từ sổ 06 và docs/guides.
// Cách dùng: giải nén sổ 06 (.xlsx là tệp zip) vào một thư mục, vd PowerShell: Expand-Archive 06_...xlsx -DestinationPath <dir> (đổi đuôi .zip nếu cần)
//   node tools/uat-plan/generate.mjs <dir> > bang-ca.md
const book = path.resolve(process.argv[2] ?? '');
const repo = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..', '..');
if (!fs.existsSync(path.join(book, 'xl', 'workbook.xml'))) throw new Error('Tham số 1 phải là thư mục giải nén sổ 06 (có xl/workbook.xml).');

const read = (p) => fs.readFileSync(path.join(book, p), 'utf8').replace(/^\uFEFF/, '').replace(/<(\/?)x:/g, '<$1');
const decode = (s) => s.replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, '&');
const shared = [...read('xl/sharedStrings.xml').matchAll(/<si>([\s\S]*?)<\/si>/g)].map((m) => decode([...m[1].matchAll(/<t[^>]*>([\s\S]*?)<\/t>/g)].map((t) => t[1]).join('')));
function sheet(name) {
  const rows = [];
const rid = read('xl/workbook.xml').match(new RegExp(`<sheet name="${name}"[^>]*r:id="([^"]+)"`))[1];
const target = read('xl/_rels/workbook.xml.rels').match(new RegExp(`Id="${rid}"[^>]*Target="([^"]+)"|Target="([^"]+)"[^>]*Id="${rid}"`));
const file = (target[1] ?? target[2]).replace(/^\/?xl\//, '');
const xml = read(`xl/${file}`);
for (const row of xml.matchAll(/<row[^>]*>([\s\S]*?)<\/row>/g)) {
  const cells = [];
  for (const c of row[1].matchAll(/<c r="([A-Z]+)\d+"([^>]*?)(?:\/>|>([\s\S]*?)<\/c>)/g)) {
    const col = c[1].split('').reduce((n, ch) => n * 26 + ch.charCodeAt(0) - 64, 0) - 1;
    const attrs = c[2]; const inner = c[3] ?? '';
    let v = '';
    if (/t="s"/.test(attrs)) v = shared[Number((inner.match(/<v>(\d+)<\/v>/) ?? [])[1])] ?? '';
    else if (/t="inlineStr"/.test(attrs)) v = decode([...inner.matchAll(/<t[^>]*>([\s\S]*?)<\/t>/g)].map((t) => t[1]).join(''));
    else v = decode((inner.match(/<v>([\s\S]*?)<\/v>/) ?? [])[1] ?? '');
    cells[col] = v.replace(/\s+/g, ' ').trim();
  }
  rows.push(Array.from(cells, (x) => x ?? ''));
}
return rows;
}
const guides = path.join(repo, 'EMS-Management', 'EMS_repo_starter', 'docs', 'guides') + '/';

const reqs = new Map(sheet('Yeu_cau').filter((r) => /^(FR|NFR)-/.test(r[0])).map((r) => [r[0], { name: r[2], priority: r[5], release: r[6], owner: r[7], screen: r[9] }]));
const cases = sheet('UAT').filter((r) => /^UAT-(X-)?\d+$/.test(r[0])).map((r) => ({ code: r[0], req: r[1], group: r[2], scenario: r[3], expected: r[6] }));

const CHAPTER = { ORG: '01', IAM: '02', HR: '03', TIME: '04', PAY: '05', FIN: '06', AST: '07', EQC: '08', INV: '09', PUR: '10', DOC: '11', CER: '12',
  TRN: '13', PRJ: '14', RSK: '15', CRM: '16', CASE: '17', EML: '18', SYS: '19' };
const files = fs.readdirSync(guides).filter((f) => /^\d\d-.*\.md$/.test(f));
const fileOf = (n) => files.find((f) => f.startsWith(`${n}-`));
// Mục thao tác của hướng dẫn = các mục ### dưới "## Các màn hình" (có "Đường dẫn" menu). Phần "Quy tắc cần nhớ"/"Lỗi thường gặp" không dùng
// để chỉ nơi làm (chỉ là tóm tắt), tránh ghép sai đường dẫn.
const sections = files.flatMap((f) => {
  const out = [];
  let h2 = '';
  for (const part of fs.readFileSync(guides + f, 'utf8').split(/\n(?=#{2,3} )/)) {
    const m2 = part.match(/^## (.+)/);
    if (m2) { h2 = m2[1].trim(); continue; }
    const m3 = part.match(/^### (.+)/);
    if (!m3 || h2 !== 'Các màn hình') continue;
    out.push({ file: f, title: m3[1].trim(), text: part, path: (part.match(/\*\*Đường dẫn:\*\*\s*([^\n]+)/) ?? [])[1]?.trim() });
  }
  return out;
});
const slug = (t) => t.toLowerCase().normalize('NFC').replace(/[^\p{L}\p{N} -]/gu, '').trim().replace(/ /g, '-');

// Chọn mục thao tác theo từ khóa của tên kịch bản (sổ 06 gán mọi FR một phân hệ vào cùng màn hình -01 nên mã UI không đủ phân biệt).
const STOP = new Set(['và', 'của', 'theo', 'cho', 'các', 'có', 'khi', 'với', 'trong', 'một', 'đã', 'hồ', 'sơ']);
const words = (t) => t.toLowerCase().normalize('NFC').split(/[^\p{L}\p{N}]+/u).filter((w) => w.length > 1 && !STOP.has(w));
const matches = [];
function bestSection(c) {
  const chapter = fileOf(CHAPTER[c.group]);
  const ws = words(`${c.scenario} ${reqs.get(c.req)?.name ?? ''}`);
  const bigrams = ws.slice(1).map((w, i) => `${ws[i]} ${w}`);
  let best = null;
  for (const s of sections.filter((x) => x.file === chapter)) {
    const body = s.text.toLowerCase().normalize('NFC');
    const title = s.title.toLowerCase();
    const score = bigrams.filter((b) => body.includes(b)).length * 3 + ws.filter((w) => body.includes(w)).length
      + ws.filter((w) => title.includes(w)).length * 2 + (new RegExp(`${c.req}\\b`).test(s.text) ? 5 : 0);
    if (!best || score > best.score) best = { s, score };
  }
  return best && best.score >= 4 ? best.s : null;
}
// Chỉnh tay sau khi rà kết quả tự động (null = không có màn hình riêng → trỏ về chương).
const OVERRIDES = {
  'UAT-005': '01:Đơn vị', 'UAT-006': '03:Nhân viên', 'UAT-008': '01:Đơn vị', 'UAT-014': '19:Ủy quyền', 'UAT-024': '03:Hồ sơ của tôi',
  'UAT-032': '04:Kỳ công', 'UAT-036': '05:Bảng lương', 'UAT-056': '08:Đánh giá điều kiện sử dụng (trong khung chi tiết thiết bị)',
  'UAT-077': '11:Sổ văn bản', 'UAT-103': '15:Sổ rủi ro', 'UAT-112': '16:Chương trình chăm sóc', 'UAT-124': '08:Giấy kiểm định',
  'UAT-143': '18:Đợt gửi email', 'UAT-146': '18:Thông báo', 'UAT-147': null, 'UAT-149': '19:Việc cần duyệt', 'UAT-150': '19:Quy trình duyệt',
  'UAT-151': null, 'UAT-153': null, 'UAT-X-001': '08:Đánh giá điều kiện sử dụng (trong khung chi tiết thiết bị)', 'UAT-X-016': '09:Chứng từ kho',
};
function where(c) {
  if (c.group === 'NFR') return NFR_DOCS[c.req] ?? '[21. Vận hành](../guides/21-van-hanh.md)';
  const o = OVERRIDES[c.code];
  const hit = o === null ? null : o ? sections.find((s) => `${s.file.slice(0, 2)}:${s.title}` === o) ?? (() => { throw new Error(`override ${o}`); })() : bestSection(c);
  matches.push(`${c.code}\t${c.scenario}\t${hit ? `${hit.file.slice(0, 2)}:${hit.title}` : '-'}`);
  if (hit) return `[${hit.title}](../guides/${hit.file}#${slug(hit.title)})${hit.path ? ` – ${hit.path}` : ''}`;
  const f = fileOf(CHAPTER[c.group]);
  return f ? `[Chương ${CHAPTER[c.group]}](../guides/${f})` : '—';
}
const NFR_DOCS = {
  'NFR-PERF-001': '[Đo tải](loadtest-baseline-2026-11-15-dev.md) – chạy lại trên UAT',
  'NFR-DATA-002': '[Sổ tay sao lưu – khôi phục](backup-restore-runbook.md)',
};
for (const c of cases) if (c.group === 'NFR' && /SEC/.test(c.req)) NFR_DOCS[c.req] ??= '[Rà soát bảo mật](security-review-2026-11-15.md)';

const esc = (s) => (s ?? '').replace(/\|/g, '\\|');
const byOwner = new Map();
for (const c of cases) {
  const r = reqs.get(c.req) ?? {};
  const owner = r.owner || 'Chưa ghi chủ nghiệp vụ';
  if (!byOwner.has(owner)) byOwner.set(owner, []);
  byOwner.get(owner).push({ ...c, ...r });
}
const owners = [...byOwner.entries()].sort((a, b) => b[1].length - a[1].length);
let md = '';
md += '| Chủ nghiệp vụ (người chạy) | Nhóm | Số ca | Must | Đợt |\n| --- | --- | --- | --- | --- |\n';
for (const [owner, list] of owners) {
  md += `| ${owner} | ${[...new Set(list.map((x) => x.group))].join(', ')} | ${list.length} | ${list.filter((x) => x.priority === 'Must').length} | ${[...new Set(list.map((x) => x.release))].join(', ')} |\n`;
}
md += `| **Tổng** (gồm ${cases.filter((c) => c.code.startsWith('UAT-X')).length} ca trọng yếu UAT-X) | | **${cases.length}** | **${cases.filter((c) => reqs.get(c.req)?.priority === 'Must').length}** | |\n\n`;
for (const [owner, list] of owners) {
  md += `### ${owner}\n\n| Mã UAT | Yêu cầu | Kịch bản | Làm ở đâu trong EMS | Kết quả mong đợi (sổ 06) |\n| --- | --- | --- | --- | --- |\n`;
  for (const c of list) md += `| ${c.code.startsWith('UAT-X') ? `**${c.code}** (trọng yếu)` : c.code} | ${c.req} (${c.priority ?? '?'}, ${c.release ?? '?'}) | ${esc(c.scenario)} | ${esc(where(c))} | ${esc(c.expected)} |\n`;
  md += '\n';
}
process.stdout.write(md);
console.error(`ca=${cases.length} chủ nghiệp vụ=${owners.length} trỏ về chương=${matches.filter((m) => m.endsWith('\t-')).length}`);
