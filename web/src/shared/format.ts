import { locale } from '@/i18n';

let numberFormat: Intl.NumberFormat | null = null;

/** Số tiền/số lượng theo định dạng của ngôn ngữ đang dùng (vi-VN / en-US); kèm mã tiền tệ nếu có. */
export function formatAmount(value: number | null | undefined, currency?: string | null): string {
  if (value === null || value === undefined) return '';
  numberFormat ??= new Intl.NumberFormat(locale(), { maximumFractionDigits: 4 });
  return currency ? `${numberFormat.format(value)} ${currency}` : numberFormat.format(value);
}

/** Rút gọn ID để hiển thị. */
export const shortId = (id: string | null | undefined) => (id ? id.slice(0, 8) : '');
