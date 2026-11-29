import type { TablePaginationConfig } from 'antd';
import type { ColumnsType } from 'antd/es/table';
import { useRef, useState } from 'react';
import { vi } from '@/i18n/vi';
import { decorateColumns, toParam, type ColumnFilter, type ListField } from './columnFilters';

export interface Paged<T> {
  items: T[];
  pageNumber: number | string;
  pageSize: number | string;
  totalCount: number | string;
  /** Cột lọc được do máy chủ trả (ADR-0011). */
  fields?: ListField[] | null;
}

/**
 * Trạng thái phân trang + tìm kiếm + lọc theo cột cho bảng danh sách (Page_Number, Page_Size, Search, Filter – tài liệu 03, ADR-0011).
 * <c>columns(cols, data)</c> gắn ô lọc cho các cột máy chủ cho lọc; <c>filters</c>/<c>setFilters</c> dùng cho khung tìm nâng cao.
 */
export function useListState(defaultPageSize = 20) {
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(defaultPageSize);
  const [search, setSearchState] = useState('');
  const [filters, setFiltersState] = useState<ColumnFilter[]>([]);
  const labels = useRef<Record<string, string>>({});

  const setSearch = (value: string) => {
    setSearchState(value.trim());
    setPage(1);
  };

  const setFilters = (next: ColumnFilter[]) => {
    setFiltersState(next);
    setPage(1);
  };

  /** Thay các điều kiện của một cột (ô lọc trên cột). */
  const setField = (field: string, next: ColumnFilter[]) => setFilters([...filters.filter((f) => f.field !== field), ...next]);

  const query = {
    Page_Number: page,
    Page_Size: pageSize,
    ...(search ? { Search: search } : {}),
    ...(filters.length ? { Filter: filters.map(toParam) } : {}),
  };

  const pagination = (data: Paged<unknown> | undefined): TablePaginationConfig => ({
    current: page,
    pageSize,
    total: data ? Number(data.totalCount) : 0,
    showSizeChanger: true,
    pageSizeOptions: [10, 20, 50, 100],
    showTotal: (total) => vi.common.total(total),
    onChange: (p, s) => {
      setPage(s !== pageSize ? 1 : p);
      setPageSize(s);
    },
  });

  /** Gắn ô lọc trên cột theo <c>data.fields</c>. */
  // NoInfer: kiểu dòng lấy từ prop columns của Table (không suy từ các cột) để render(…) vẫn có kiểu đúng.
  const columns = <T,>(cols: NoInfer<ColumnsType<T>>, data: { fields?: ListField[] | null } | undefined): ColumnsType<T> =>
    decorateColumns(cols, data?.fields, filters, setField, labels.current);

  /** Gọi khi đổi bộ lọc để quay về trang 1. */
  const resetPage = () => setPage(1);

  return { page, pageSize, search, setSearch, filters, setFilters, setField, labels: labels.current, query, pagination, columns, resetPage };
}

export type ListState = ReturnType<typeof useListState>;
