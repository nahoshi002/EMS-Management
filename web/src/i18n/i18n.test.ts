import { describe, expect, it } from 'vitest';
import { en } from './en';
import { applyOverrides, toLanguage } from './index';
import { vi } from './vi';

/** Đa ngôn ngữ (ADR-0013): từ điển tiếng Anh đủ khóa như tiếng Việt, không sót chữ tiếng Việt, bản sửa của thư viện ngôn ngữ áp đúng chỗ. */
// Chữ cái tiếng Việt (bỏ dấu nhân × và chia ÷).
const VIETNAMESE = /[À-ÖØ-öø-ỹ]/;
/** Ký hiệu văn bản theo NĐ 30 (QĐ, 12/QĐ-BV) là mã – giữ nguyên. */
const CODES = new Set(['language.vi', 'document.symbolHint', 'labels.t12QdBv']);

function leaves(node: unknown, path = ''): [string, unknown][] {
  if (node === null || typeof node !== 'object' || Array.isArray(node)) return [[path, node]];
  return Object.entries(node as Record<string, unknown>).flatMap(([k, v]) => leaves(v, path ? `${path}.${k}` : k));
}

/** Gọi hàm với tham số mẫu để lấy chữ (số → 2, còn lại → 'X'). */
function sample(value: unknown): string {
  if (typeof value !== 'function') return String(value);
  const fn = value as (...args: unknown[]) => unknown;
  return String(fn(...Array.from({ length: fn.length }, (_, i) => (i % 2 === 0 ? 2 : 'X'))));
}

describe('từ điển tiếng Anh', () => {
  it('có đúng mọi khóa của tiếng Việt (kể cả nhóm ép kiểu Record như labels, views)', () => {
    const viKeys = leaves(vi).map(([k]) => k).sort();
    const enKeys = leaves(en).map(([k]) => k).sort();
    expect(enKeys.filter((k) => !viKeys.includes(k))).toEqual([]);
    expect(viKeys.filter((k) => !enKeys.includes(k))).toEqual([]);
  });

  it('không còn chữ tiếng Việt (trừ tên ngôn ngữ "Tiếng Việt") và không mục rỗng', () => {
    const leftovers = leaves(en)
      .filter(([k]) => !CODES.has(k))
      .map(([k, v]) => [k, sample(v)] as const)
      .filter(([, text]) => VIETNAMESE.test(text) || text.trim() === '');
    expect(leftovers).toEqual([]);
  });
});

describe('thư viện ngôn ngữ (bản sửa trên CSDL)', () => {
  it('ghi đè đúng mục chữ theo đường dẫn, bỏ qua đường dẫn sai và mục dạng hàm', () => {
    const dictionary = { common: { save: 'Lưu', total: (n: number) => `Tổng ${n}` }, nav: { home: 'Trang chủ' } };
    applyOverrides(dictionary, { 'common.save': 'Ghi', 'common.total': 'x', 'nope.key': 'y', 'nav.home.deep': 'z' });
    expect(dictionary.common.save).toBe('Ghi');
    expect(dictionary.common.total(3)).toBe('Tổng 3');
    expect(dictionary.nav.home).toBe('Trang chủ');
  });

  it('mã ngôn ngữ lạ hoặc trống → tiếng Việt', () => {
    expect(toLanguage('en-US')).toBe('en');
    expect(toLanguage('fr')).toBe('vi');
    expect(toLanguage(null)).toBe('vi');
  });
});
