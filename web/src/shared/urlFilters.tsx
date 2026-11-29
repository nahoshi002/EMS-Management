import { Tag } from 'antd';
import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { vi } from '@/i18n/vi';

/**
 * Bộ lọc ban đầu lấy từ URL – thẻ trang chủ mở danh sách đã lọc đúng điều kiện đếm (ui-gaps 2026-11-22). Tên tham số trùng tham số API
 * (vd `?Status=Locked`, `?Overdue=true`, `?View=Expiring`). Chỉ đọc một lần khi mở màn; người dùng đổi bộ lọc trên màn như bình thường.
 */
export function useUrlFilters() {
  const [params, setParams] = useSearchParams();
  const [initial] = useState(() => new URLSearchParams(params));
  return {
    get: (name: string): string | undefined => initial.get(name) ?? undefined,
    flag: (name: string): boolean => initial.get(name) === 'true',
    /** Xóa tham số khỏi URL (khi bỏ lọc) để tải lại trang không lọc lại. */
    clear: (name: string) => {
      const next = new URLSearchParams(params);
      next.delete(name);
      setParams(next, { replace: true });
    },
  };
}

/** Nhãn "Đang lọc: …" cho điều kiện đến từ thẻ trang chủ mà màn không có ô lọc riêng; bấm × để bỏ. */
export function ViewFilterTag({ view, onClear }: { view: string | undefined; onClear: () => void }) {
  if (!view) return null;
  return (
    <Tag color="blue" closable onClose={(e) => { e.preventDefault(); onClear(); }} style={{ padding: '4px 8px', marginBottom: 8 }}>
      {vi.common.filteredBy(vi.views[view] ?? view)}
    </Tag>
  );
}
