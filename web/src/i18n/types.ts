import type { Vi } from './vi';

/**
 * Cùng cấu trúc với từ điển tiếng Việt nhưng giá trị là chữ bất kỳ (vi.ts dùng `as const` nên kiểu là chính câu tiếng Việt).
 * Hàm giữ nguyên tham số – bản dịch thiếu khóa, thừa khóa hoặc sai tham số là lỗi tsc.
 */
export type DeepText<T> = T extends (...args: infer A) => string
  ? (...args: A) => string
  : T extends string
    ? string
    : T extends readonly (infer U)[]
      ? readonly DeepText<U>[]
      : { readonly [K in keyof T]: DeepText<T[K]> };

export type Dict = DeepText<Vi>;

/** Một phần từ điển theo nhóm khóa gốc (mỗi tệp en/*.ts dịch một nhóm). */
export type DictPart<K extends keyof Dict> = Pick<Dict, K>;
