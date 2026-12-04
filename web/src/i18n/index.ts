import { vi, type Vi } from './vi';

/**
 * Đa ngôn ngữ (ADR-0013, 2026-11-29): tiếng Việt mặc định + tiếng Anh. Ngôn ngữ lưu theo tài khoản (PUT /Me/Language); trước khi đăng nhập
 * lấy lựa chọn trên máy (localStorage). Từ điển chọn MỘT LẦN lúc khởi động – trước khi nạp các module dùng `tx` (main.tsx gọi initI18n rồi mới
 * import App) – nên chữ dùng ở cấp module (menu, quy tắc form…) cũng đúng ngôn ngữ. Đổi ngôn ngữ = lưu rồi tải lại trang.
 * Bản sửa của thư viện ngôn ngữ (bảng Translation, khóa "web:<đường dẫn>") đè lên chữ gốc; bản tải về được nhớ để lần sau áp ngay.
 */
export type Language = 'vi' | 'en';
export const LANGUAGES: Language[] = ['vi', 'en'];

const STORAGE_KEY = 'ems.lang';
const OVERRIDES_KEY = (language: Language) => `ems.i18n.${language}`;

const read = (key: string): string | null => {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
};
const write = (key: string, value: string) => {
  try {
    localStorage.setItem(key, value);
  } catch {
    /* trình duyệt chặn lưu trữ: bỏ qua */
  }
};

export const toLanguage = (value: string | null | undefined): Language => (value?.toLowerCase().startsWith('en') ? 'en' : 'vi');

/** Ngôn ngữ đã chọn trên máy (chưa chọn → tiếng Việt). */
export const storedLanguage = (): Language => toLanguage(read(STORAGE_KEY));

/** Ngôn ngữ của phiên chạy hiện tại (cố định tới khi tải lại trang). */
export let language: Language = 'vi';

/** Từ điển hiện hành – dùng `tx.common.save`… (cùng cấu trúc với vi.ts). */
export let tx: Vi = vi;

/** Mã locale cho Intl / toLocaleString. */
export const locale = () => (language === 'en' ? 'en-US' : 'vi-VN');

/** Ghi đè các mục chữ theo đường dẫn "common.save" (bỏ qua đường dẫn không tồn tại hoặc không phải chữ). */
export function applyOverrides(target: object, overrides: Record<string, string>): void {
  for (const [path, value] of Object.entries(overrides)) {
    const parts = path.split('.');
    let node = target as Record<string, unknown>;
    for (const part of parts.slice(0, -1)) {
      const next = node?.[part];
      if (next === null || typeof next !== 'object') {
        node = undefined as never;
        break;
      }
      node = next as Record<string, unknown>;
    }
    const leaf = parts[parts.length - 1];
    if (node && typeof node[leaf] === 'string' && typeof value === 'string') node[leaf] = value;
  }
}

const cloneDictionary = <T>(value: T): T =>
  typeof value === 'function' || value === null || typeof value !== 'object'
    ? value
    : (Object.fromEntries(Object.entries(value as object).map(([k, v]) => [k, cloneDictionary(v)])) as T);

/** Gọi MỘT LẦN trước khi nạp giao diện. */
export async function initI18n(): Promise<void> {
  language = storedLanguage();
  const base = language === 'en' ? ((await import('./en')).en as unknown as Vi) : vi;
  const cached = read(OVERRIDES_KEY(language));
  const dictionary = cached ? cloneDictionary(base) : base;
  if (cached) {
    try {
      applyOverrides(dictionary, JSON.parse(cached) as Record<string, string>);
    } catch {
      /* bản nhớ hỏng: bỏ qua */
    }
  }
  tx = dictionary;
  if (typeof document !== 'undefined') document.documentElement.lang = language;
  void refreshOverrides(language);
}

/** Tải bản sửa mới nhất (không chặn giao diện) – áp dụng từ lần mở trang sau. */
async function refreshOverrides(current: Language): Promise<void> {
  try {
    const response = await fetch(`/api/v1/Public/Translation/web/${current}`, { headers: { Accept: 'application/json' } });
    if (!response.ok) return;
    write(OVERRIDES_KEY(current), JSON.stringify(await response.json()));
  } catch {
    /* mất mạng: dùng bản nhớ */
  }
}

/** Đổi ngôn ngữ trên máy rồi tải lại trang (lưu vào tài khoản do nơi gọi làm trước – PUT /Me/Language). */
export function switchLanguage(next: Language, reload = true): void {
  write(STORAGE_KEY, next);
  if (reload && next !== language && typeof window !== 'undefined') window.location.reload();
}
