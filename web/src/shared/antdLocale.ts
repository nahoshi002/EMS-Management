import type { Locale } from 'antd/es/locale';
import { language } from '@/i18n';

/**
 * Locale của antd (lịch, phân trang, xác nhận…) theo ngôn ngữ phiên – tối ưu 2026-12-06: chỉ tải bản của ngôn ngữ đang dùng thay vì nạp cả hai
 * vào gói khởi động. main.tsx gọi loadAntdLocale() trước khi nạp App (ngôn ngữ cố định tới khi tải lại trang).
 */
let current: Locale | undefined;

export async function loadAntdLocale(): Promise<void> {
  current = language === 'en' ? (await import('antd/es/locale/en_US')).default : (await import('antd/es/locale/vi_VN')).default;
}

/** Locale đã tải (chưa gọi loadAntdLocale – như trong test – thì antd dùng mặc định tiếng Anh). */
export const antdLocale = (): Locale | undefined => current;
