import { vi } from '@/i18n/vi';
import type { FormInstance } from 'antd';

/**
 * Kiểm tra biểu mẫu rồi mới chạy thao tác. Lỗi kiểm tra đã hiện dưới từng ô nên được nuốt ở đây
 * (tránh "unhandled rejection" khi bấm OK của Modal lúc biểu mẫu chưa hợp lệ).
 */
export function onValid<T>(form: FormInstance<T>, action: (values: T) => void | Promise<void>): () => Promise<void> {
  return async () => {
    let values: T;
    try {
      values = await form.validateFields();
    } catch {
      return;
    }
    await action(values);
  };
}

/** Quy tắc "bắt buộc" của Form.Item dùng chung (gộp 2026-11-29 – trước đây 56 tệp tự khai báo lại). */
export const required = [{ required: true, message: vi.common.required }];
