import { applyOverrides } from '@/i18n';
import { en } from '@/i18n/en';
import { vi } from '@/i18n/vi';

/**
 * Thư viện ngôn ngữ (ADR-0013, 2026-12-06): màn hình trên web cần bản gốc chữ của app để người dịch đối chiếu. Danh mục được sinh từ chính từ điển của app
 * vào web/src/features/sys/appTexts.json; test này đỏ khi danh mục lệch với từ điển. Cập nhật: UPDATE_APP_TEXTS=1 npx jest i18n-catalog
 * (chỉ mục chữ – mục dạng hàm có tham số không sửa được qua thư viện).
 */
// Jest chạy trên Node nhưng app không cài @types/node – khai báo tối thiểu phần dùng tới (không thêm thư viện).
declare const __dirname: string;
declare function require(name: 'fs'): {
  existsSync(file: string): boolean;
  readFileSync(file: string, encoding: 'utf8'): string;
  writeFileSync(file: string, data: string): void;
};
declare function require(name: 'path'): { resolve(...parts: string[]): string };
const fs = require('fs');
const path = require('path');
const env = (globalThis as unknown as { process: { env: Record<string, string | undefined> } }).process.env;

const CATALOG = path.resolve(__dirname, '../../web/src/features/sys/appTexts.json');

function strings(node: unknown, prefix = ''): Record<string, string> {
  if (typeof node === 'string') return { [prefix]: node };
  if (node === null || typeof node !== 'object' || Array.isArray(node)) return {};
  return Object.assign({}, ...Object.entries(node as Record<string, unknown>).map(([k, v]) => strings(v, prefix ? `${prefix}.${k}` : k)));
}

function build(): Record<string, { vi: string; en: string }> {
  const viTexts = strings(vi);
  const enTexts = strings(en);
  return Object.fromEntries(Object.keys(viTexts).sort().map((k) => [k, { vi: viTexts[k], en: enTexts[k] ?? '' }]));
}

it('danh mục chữ app cho Thư viện ngôn ngữ trên web khớp từ điển', () => {
  const expected = JSON.stringify(build(), null, 2) + '\n';
  if (env.UPDATE_APP_TEXTS === '1') fs.writeFileSync(CATALOG, expected);
  const actual = fs.existsSync(CATALOG) ? fs.readFileSync(CATALOG, 'utf8').replace(/\r\n/g, '\n') : '';
  expect(actual).toBe(expected);
});

it('bản sửa chỉ thay mục chữ có thật, bỏ qua đường dẫn lạ và mục dạng hàm', () => {
  const dictionary = { common: { save: 'Lưu', count: (n: number) => `${n}` }, title: 'A' };
  applyOverrides(dictionary, { 'common.save': 'Ghi', 'common.count': 'x', 'missing.path': 'y', 'title.deeper': 'z' });
  expect(dictionary.common.save).toBe('Ghi');
  expect(typeof dictionary.common.count).toBe('function');
  expect(dictionary.title).toBe('A');
});
