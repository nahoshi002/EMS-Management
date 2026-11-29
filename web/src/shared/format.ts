const numberFormat = new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 4 });

/** Số tiền/số lượng theo định dạng Việt Nam; kèm mã tiền tệ nếu có. */
export function formatAmount(value: number | null | undefined, currency?: string | null): string {
  if (value === null || value === undefined) return '';
  return currency ? `${numberFormat.format(value)} ${currency}` : numberFormat.format(value);
}

/** Rút gọn ID để hiển thị. */
export const shortId = (id: string | null | undefined) => (id ? id.slice(0, 8) : '');
