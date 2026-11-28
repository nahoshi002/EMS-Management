import { useEffect, useMemo, useState } from 'react';

/**
 * Tìm + phân trang đồng nhất cho mọi danh sách trên app (yêu cầu 2026-11-28, cùng tinh thần với web):
 * tìm không phân biệt dấu trên mọi chữ của mục, hiện từng trang 10 mục, nút "Xem thêm".
 */

/** Bỏ dấu tiếng Việt + chữ thường: "nguyen" khớp "Nguyễn". */
export function fold(s: string): string {
  return s.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/đ/g, 'd').replace(/Đ/g, 'D').toLowerCase();
}

/** Chữ của một mục để tìm (chuỗi, số; đi sâu 2 cấp đối tượng). */
export function searchText(value: unknown, depth = 0): string {
  if (value === null || value === undefined) return '';
  if (typeof value === 'string' || typeof value === 'number') return String(value);
  if (typeof value !== 'object' || depth > 2) return '';
  return Object.values(value as Record<string, unknown>).map((v) => searchText(v, depth + 1)).join(' ');
}

export function matchesSearch(item: unknown, search: string, text?: (item: never) => string): boolean {
  const q = fold(search.trim());
  if (!q) return true;
  return fold(text ? text(item as never) : searchText(item)).includes(q);
}

/**
 * @param text Chữ hiển thị của mục (vd tên loại nghỉ tiếng Việt) – thêm vào phần được tìm.
 */
export function useSearchList<T>(items: readonly T[] | undefined, options?: { pageSize?: number; text?: (item: T) => string }) {
  const pageSize = options?.pageSize ?? 10;
  const [search, setSearch] = useState('');
  const [pages, setPages] = useState(1);
  useEffect(() => setPages(1), [search]);
  const filtered = useMemo(() => {
    const q = fold(search.trim());
    if (!q) return [...(items ?? [])];
    return (items ?? []).filter((item) => fold(`${searchText(item)} ${options?.text?.(item) ?? ''}`).includes(q));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [items, search]);
  const visible = filtered.slice(0, pages * pageSize);
  return {
    search,
    setSearch,
    visible,
    /** Số mục khớp tìm kiếm. */
    total: filtered.length,
    /** Số mục trước khi tìm. */
    all: items?.length ?? 0,
    remaining: filtered.length - visible.length,
    more: () => setPages((p) => p + 1),
  };
}

/** Giá trị trễ (gõ xong mới tìm ở máy chủ). */
export function useDebounced<T>(value: T, ms = 400): T {
  const [v, setV] = useState(value);
  useEffect(() => {
    const id = setTimeout(() => setV(value), ms);
    return () => clearTimeout(id);
  }, [value, ms]);
  return v;
}
