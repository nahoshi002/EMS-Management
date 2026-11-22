import { PlusOutlined, ReloadOutlined } from '@ant-design/icons';
import { Button, Input, Popconfirm, Space } from 'antd';
import type { ReactNode } from 'react';
import { useSearchParams } from 'react-router-dom';
import { vi } from '@/i18n/vi';

/** Thanh công cụ danh sách: tìm kiếm + bộ lọc + tải lại + thêm mới. */
export function ListToolbar({
  onSearch,
  searchPlaceholder,
  onReload,
  onCreate,
  filters,
}: {
  onSearch?: (value: string) => void;
  /** Gợi ý riêng khi màn không tìm theo mã/tên (vd người trình, loại dữ liệu). */
  searchPlaceholder?: string;
  onReload: () => void;
  onCreate?: () => void;
  filters?: ReactNode;
}) {
  return (
    <Space wrap style={{ marginBottom: 16 }}>
      {onSearch && (
        <Input.Search allowClear placeholder={searchPlaceholder ?? vi.common.searchPlaceholder} onSearch={onSearch} style={{ width: 260 }} />
      )}
      {filters}
      <Button icon={<ReloadOutlined />} onClick={onReload}>
        {vi.common.reload}
      </Button>
      {onCreate && (
        <Button type="primary" icon={<PlusOutlined />} onClick={onCreate}>
          {vi.common.create}
        </Button>
      )}
    </Space>
  );
}

/** Nút thao tác cần xác nhận (kích hoạt, ngừng, trình duyệt…). */
export function ConfirmButton({
  title,
  onConfirm,
  children,
  danger,
  loading,
}: {
  title: string;
  onConfirm: () => void;
  children: ReactNode;
  danger?: boolean;
  loading?: boolean;
}) {
  return (
    <Popconfirm title={title} onConfirm={onConfirm} okText={vi.common.confirm} cancelText={vi.common.cancel}>
      <Button size="small" danger={danger} loading={loading}>
        {children}
      </Button>
    </Popconfirm>
  );
}

/** Tham số ?open=<id> (từ hộp việc duyệt) để mở thẳng hồ sơ. */
export function useOpenParam(): [string | null, () => void] {
  const [params, setParams] = useSearchParams();
  const id = params.get('open');
  const clear = () => {
    const next = new URLSearchParams(params);
    next.delete('open');
    setParams(next, { replace: true });
  };
  return [id, clear];
}
