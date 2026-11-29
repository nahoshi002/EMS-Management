import type { TablePaginationConfig } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import dayjs from 'dayjs';
import { useMemo, useRef, useState } from 'react';
import { vi } from '@/i18n/vi';
import { columnField, decorateColumns, type ColumnFilter, type ListField } from './columnFilters';
import { fold, UUID_RE } from './text';

/**
 * Danh sách trả mảng (không phân trang ở máy chủ) – cùng bề mặt với useListState (ô tìm, lọc theo cột, tìm nâng cao, phân trang) nhưng
 * lọc ngay trên dữ liệu đã tải (yêu cầu 2026-11-28 "mọi trang danh sách phân trang + thanh tìm kiếm đồng nhất").
 * Kiểu cột suy từ dữ liệu: chữ → chứa; mã trạng thái/loại → chọn nhiều; ngày, thời điểm, số → khoảng; đúng/sai → chọn.
 */

export { fold } from './text';

const DATE = /^\d{4}-\d{2}-\d{2}$/;
const DATETIME = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/;
const GUID = UUID_RE;
const CODE = /^[A-Z][A-Za-z0-9_]*$/;
/** Tên cột dạng mã liệt kê (trạng thái, loại…) – cột "code" chữ hoa thường không phải liệt kê. */
const ENUM_NAME = /(status|state|type|kind|mode|level|category|classification|role|result|channel|severity|source|basis|action|decision)$/i;

function valueAt(row: unknown, path: (string | number)[]): unknown {
  let v: unknown = row;
  for (const p of path) {
    if (v === null || v === undefined || typeof v !== 'object') return undefined;
    v = (v as Record<string | number, unknown>)[p];
  }
  return v;
}

/** Suy kiểu trường lọc từ các giá trị mẫu; không đủ mẫu → null (không gắn ô lọc). */
export function inferField(name: string, values: unknown[]): ListField | null {
  const present = values.filter((v) => v !== null && v !== undefined && v !== '');
  if (present.length === 0) return null;
  if (present.every((v) => typeof v === 'boolean')) return { name, kind: 'Bool' };
  if (present.every((v) => typeof v === 'number')) return { name, kind: 'Number' };
  if (!present.every((v) => typeof v === 'string')) return null;
  const s = present as string[];
  if (s.every((v) => GUID.test(v))) return { name, kind: 'Guid' };
  if (s.every((v) => DATE.test(v))) return { name, kind: 'Date' };
  if (s.every((v) => DATETIME.test(v))) return { name, kind: 'DateTime' };
  if (ENUM_NAME.test(name) && s.every((v) => CODE.test(v))) {
    const options = [...new Set(s)].sort();
    if (options.length <= 30) return { name, kind: 'Enum', options };
  }
  return { name, kind: 'Text' };
}

/** Một điều kiện có khớp giá trị không (cùng ngữ nghĩa với ListFilters ở máy chủ, ADR-0011). */
export function matchesFilter(value: unknown, kind: string, f: ColumnFilter): boolean {
  if (f.op === '~') return value !== null && value !== undefined && fold(String(value)).includes(fold(f.value));
  if (f.op === '=') return f.value.split('|').includes(String(value));
  if (value === null || value === undefined || value === '') return false;
  if (kind === 'Number') {
    const n = Number(value);
    return f.op === '>=' ? n >= Number(f.value) : n <= Number(f.value);
  }
  if (kind === 'Date') return f.op === '>=' ? String(value) >= f.value : String(value) <= f.value;
  // Thời điểm: "đến ngày D" = trước 00:00 ngày D+1 giờ máy người dùng (quy ước [đầu, cuối) D16).
  const t = dayjs(String(value));
  return f.op === '>=' ? !t.isBefore(dayjs(f.value).startOf('day')) : t.isBefore(dayjs(f.value).add(1, 'day').startOf('day'));
}

function searchText(row: unknown, depth = 0): string {
  if (row === null || row === undefined) return '';
  if (typeof row === 'string' || typeof row === 'number') return String(row);
  if (typeof row !== 'object' || depth > 1) return '';
  return Object.values(row as Record<string, unknown>).map((v) => searchText(v, depth + 1)).join(' ');
}

export function useClientList<T>(rows: readonly T[] | undefined, options?: { pageSize?: number; compact?: boolean }) {
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(options?.pageSize ?? (options?.compact ? 10 : 20));
  const [search, setSearchState] = useState('');
  const [filters, setFiltersState] = useState<ColumnFilter[]>([]);
  const labels = useRef<Record<string, string>>({});
  const paths = useRef<Record<string, (string | number)[]>>({});
  const fieldsRef = useRef<ListField[]>([]);

  const setSearch = (value: string) => {
    setSearchState(value.trim());
    setPage(1);
  };
  const setFilters = (next: ColumnFilter[]) => {
    setFiltersState(next);
    setPage(1);
  };
  const setField = (field: string, next: ColumnFilter[]) => setFilters([...filters.filter((f) => f.field !== field), ...next]);

  const all = useMemo(() => (rows ?? []) as T[], [rows]);
  // Chuỗi tìm đã bỏ dấu của từng dòng – tính một lần khi dữ liệu đổi, không phải mỗi lần gõ / lọc (tối ưu 2026-11-29).
  const index = useMemo(() => all.map((row) => fold(searchText(row))), [all]);

  const filtered = useMemo(() => {
    const kinds = new Map(fieldsRef.current.map((f) => [f.name, f.kind]));
    const q = fold(search);
    return all.filter((row, i) =>
      (!q || index[i].includes(q))
      && filters.every((f) => matchesFilter(valueAt(row, paths.current[f.field] ?? [f.field]), kinds.get(f.field) ?? 'Text', f)));
  }, [all, index, search, filters]);

  // Kiểu cột suy từ mẫu dữ liệu: nhớ theo (dữ liệu, cột) – trước đây suy lại ở mỗi lần vẽ của mọi bảng.
  const inferred = useRef<{ rows: unknown; byName: Map<string, ListField | null> }>({ rows: undefined, byName: new Map() });

  /** Gắn ô lọc cho các cột có dataIndex (kiểu suy từ dữ liệu đã tải). */
  const columns = <R,>(cols: NoInfer<ColumnsType<R>>): ColumnsType<R> => {
    if (inferred.current.rows !== all) inferred.current = { rows: all, byName: new Map() };
    const cache = inferred.current.byName;
    const fields: ListField[] = [];
    for (const col of cols as { dataIndex?: unknown; key?: unknown }[]) {
      const name = columnField(col);
      const d = col.dataIndex;
      if (!name || (typeof d !== 'string' && !Array.isArray(d))) continue;
      const path = Array.isArray(d) ? (d as (string | number)[]) : [d];
      paths.current[name] = path;
      const cacheKey = `${name}|${path.join('.')}`;
      if (!cache.has(cacheKey)) cache.set(cacheKey, inferField(name, all.slice(0, 200).map((r) => valueAt(r, path))));
      const field = cache.get(cacheKey);
      if (field) fields.push(field);
    }
    // Giữ kiểu của cột đang lọc dù dữ liệu mới không còn mẫu.
    for (const f of fieldsRef.current) if (!fields.some((x) => x.name === f.name) && filters.some((x) => x.field === f.name)) fields.push(f);
    fieldsRef.current = fields;
    return decorateColumns(cols, fields, filters, setField, labels.current);
  };

  const pagination: TablePaginationConfig = {
    current: page,
    pageSize,
    showSizeChanger: !options?.compact,
    pageSizeOptions: [10, 20, 50, 100],
    hideOnSinglePage: !!options?.compact,
    showTotal: (total) => vi.common.total(total),
    onChange: (p, s) => {
      setPage(s !== pageSize ? 1 : p);
      setPageSize(s);
    },
  };

  return {
    kind: 'client' as const,
    page, pageSize, search, setSearch, filters, setFilters, setField, labels: labels.current,
    /** Dòng sau khi tìm + lọc (Table tự cắt theo trang). */
    rows: filtered,
    total: all.length,
    pagination,
    columns,
    /** Trường lọc được (gọi trong lúc render con – sau khi columns() đã chạy). */
    clientFields: () => fieldsRef.current.filter((f) => f.kind !== 'Guid'),
    active: search.length > 0 || filters.length > 0,
    resetPage: () => setPage(1),
  };
}

export type ClientListState = ReturnType<typeof useClientList>;
