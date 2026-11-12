import type { TablePaginationConfig } from 'antd';
import { useState } from 'react';
import { vi } from '@/i18n/vi';

export interface Paged<T> {
  items: T[];
  pageNumber: number | string;
  pageSize: number | string;
  totalCount: number | string;
}

/** Trạng thái phân trang + tìm kiếm cho bảng danh sách (Page_Number, Page_Size, Search – tài liệu 03). */
export function useListState(defaultPageSize = 20) {
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(defaultPageSize);
  const [search, setSearchState] = useState('');

  const setSearch = (value: string) => {
    setSearchState(value.trim());
    setPage(1);
  };

  const query = {
    Page_Number: page,
    Page_Size: pageSize,
    ...(search ? { Search: search } : {}),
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

  /** Gọi khi đổi bộ lọc để quay về trang 1. */
  const resetPage = () => setPage(1);

  return { page, pageSize, search, setSearch, query, pagination, resetPage };
}
