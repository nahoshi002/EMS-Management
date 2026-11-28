import { ClearOutlined } from '@ant-design/icons';
import { Button, Input, Table, Tooltip } from 'antd';
import type { TableProps } from 'antd';
import type { ReactNode } from 'react';
import { vi } from '@/i18n/vi';
import { ListToolbar } from './PageParts';
import { useClientList } from './useClientList';

/** Thanh công cụ của ClientTable – để bảng dùng chung (vd ChangeRequestTable) nhận cấu hình từ trang. */
export type ClientToolbarProps = {
  /**
   * <c>full</c>: thanh công cụ chung của màn danh sách (ô tìm, Tìm nâng cao, Tải lại, Xuất, Thêm mới);
   * <c>compact</c> (mặc định): bảng trong drawer/tab – ô tìm gọn hiện khi nhiều hơn 10 dòng hoặc đang lọc;
   * <c>none</c>: chỉ lọc trên cột + phân trang.
   */
  toolbar?: 'full' | 'compact' | 'none';
  pageSize?: number;
  searchPlaceholder?: string;
  onReload?: () => void;
  onCreate?: () => void;
  createLabel?: string;
  /** Bộ lọc riêng của màn (đặt bên trái thanh công cụ). */
  filters?: ReactNode;
  exportType?: string;
  exportParams?: Record<string, string | number | boolean | string[] | null | undefined>;
  /** Tìm ở máy chủ (API có tham số Search) thay cho tìm trên dữ liệu đã tải. */
  onSearch?: (value: string) => void;
};

type Props<T> = Omit<TableProps<T>, 'pagination'> & ClientToolbarProps;

/**
 * Bảng cho danh sách trả mảng (yêu cầu 2026-11-28): phân trang, ô tìm không dấu và lọc theo cột đồng nhất với các màn danh sách phân trang
 * ở máy chủ (useListState + ListToolbar). Dùng thay cho <Table> – giữ nguyên các prop khác.
 */
export function ClientTable<T extends object>({
  dataSource, columns, toolbar = 'compact', pageSize, searchPlaceholder, onReload, onCreate, createLabel, filters, exportType, exportParams, onSearch, ...rest
}: Props<T>) {
  const list = useClientList<T>(dataSource, { compact: toolbar !== 'full', pageSize });
  const cols = list.columns<T>(columns ?? []);
  const showCompact = toolbar === 'compact' && (list.total > 10 || list.active);
  return (
    <>
      {toolbar === 'full' && (
        <ListToolbar onSearch={onSearch ?? list.setSearch} searchPlaceholder={searchPlaceholder} onReload={onReload ?? (() => undefined)} onCreate={onCreate} createLabel={createLabel}
          filters={filters} exportType={exportType} exportParams={exportParams} list={list} />
      )}
      {showCompact && (
        <div className="ems-toolbar ems-toolbar-compact">
          <div className="ems-toolbar-filters">
            <Input.Search size="small" allowClear placeholder={searchPlaceholder ?? vi.common.searchPlaceholder} onSearch={list.setSearch} style={{ width: 240 }} />
            {list.filters.length > 0 && (
              <Tooltip title={vi.listFilter.clearAll}>
                <Button size="small" icon={<ClearOutlined />} aria-label={vi.listFilter.clearAll} onClick={() => list.setFilters([])}>
                  {vi.listFilter.active(list.filters.length)}
                </Button>
              </Tooltip>
            )}
          </div>
        </div>
      )}
      <Table<T> {...rest} columns={cols} dataSource={list.rows} pagination={list.pagination} />
    </>
  );
}
