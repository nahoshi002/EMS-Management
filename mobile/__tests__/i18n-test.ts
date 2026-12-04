import { en } from '@/i18n/en';
import { vi } from '@/i18n/vi';

/** Đa ngôn ngữ (ADR-0013): từ điển tiếng Anh của app đủ khóa như tiếng Việt và không sót chữ tiếng Việt. */
const VIETNAMESE = /[À-ÖØ-öø-ỹ]/;

function leaves(node: unknown, path = ''): [string, unknown][] {
  if (node === null || typeof node !== 'object' || Array.isArray(node)) return [[path, node]];
  return Object.entries(node as Record<string, unknown>).flatMap(([k, v]) => leaves(v, path ? `${path}.${k}` : k));
}

const sample = (value: unknown): string => {
  if (typeof value !== 'function') return Array.isArray(value) ? value.join(' ') : String(value);
  const fn = value as (...args: unknown[]) => unknown;
  return String(fn(...Array.from({ length: fn.length }, (_, i) => (i % 2 === 0 ? 2 : 'X'))));
};

it('tiếng Anh có đúng mọi khóa của tiếng Việt', () => {
  const viKeys = leaves(vi).map(([k]) => k).sort();
  const enKeys = leaves(en).map(([k]) => k).sort();
  expect(enKeys).toEqual(viKeys);
});

it('tiếng Anh không còn chữ tiếng Việt (trừ tên ngôn ngữ) và không mục rỗng', () => {
  const leftovers = leaves(en)
    .filter(([k]) => k !== 'language.vi')
    .map(([k, v]) => [k, sample(v)] as const)
    .filter(([, text]) => VIETNAMESE.test(text) || text.trim() === '');
  expect(leftovers).toEqual([]);
});
