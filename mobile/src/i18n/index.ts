import { useSyncExternalStore } from 'react';
import { secureStorage } from '@/lib/secureStorage';
import { en } from './en';
import { vi, type Vi } from './vi';

/**
 * Đa ngôn ngữ của app (ADR-0013, 2026-11-29): tiếng Việt mặc định + tiếng Anh. Ngôn ngữ lưu theo tài khoản (PUT /Me/Language) và nhớ trên máy
 * (để màn đăng nhập đúng ngôn ngữ). App không dùng từ điển ở cấp module nên đổi ngay: `LanguageGate` dựng lại cây giao diện khi ngôn ngữ đổi.
 */
export type Language = 'vi' | 'en';

const STORAGE_KEY = 'ems.lang';
const listeners = new Set<() => void>();

export let language: Language = 'vi';

/** Từ điển hiện hành – `tx.common.save`… (cùng cấu trúc với vi.ts). */
export let tx: Vi = vi;

export const toLanguage = (value: string | null | undefined): Language => (value?.toLowerCase().startsWith('en') ? 'en' : 'vi');

/** Mã locale cho toLocaleString / Intl. */
export const locale = () => (language === 'en' ? 'en-US' : 'vi-VN');

/**
 * Bản sửa của Thư viện ngôn ngữ (khóa "app:<đường dẫn>", ADR-0013): tải từ máy chủ khi biết địa chỉ (đăng nhập / mở lại phiên) và khi đổi ngôn ngữ;
 * chỉ thay mục chữ (không thay hàm có tham số). Không nhớ trên máy – kho khóa giới hạn dung lượng; mất mạng thì dùng bản gốc.
 */
const overrides: Partial<Record<Language, Record<string, string>>> = {};
let overrideServer = '';

/** Ghi đè các mục chữ theo đường dẫn "common.save" (bỏ qua đường dẫn không có hoặc không phải chữ). */
export function applyOverrides(target: object, values: Record<string, string>): void {
  for (const [path, value] of Object.entries(values)) {
    const parts = path.split('.');
    let node: Record<string, unknown> | undefined = target as Record<string, unknown>;
    for (const part of parts.slice(0, -1)) {
      const next: unknown = node?.[part];
      node = next !== null && typeof next === 'object' ? (next as Record<string, unknown>) : undefined;
    }
    const leaf = parts[parts.length - 1];
    if (node && typeof node[leaf] === 'string' && typeof value === 'string') node[leaf] = value;
  }
}

const cloneDictionary = <T,>(value: T): T =>
  typeof value === 'function' || value === null || typeof value !== 'object' || Array.isArray(value)
    ? value
    : (Object.fromEntries(Object.entries(value as object).map(([k, v]) => [k, cloneDictionary(v)])) as T);

function build(lang: Language): Vi {
  const base = lang === 'en' ? en : vi;
  const edited = overrides[lang];
  if (!edited || Object.keys(edited).length === 0) return base;
  const dictionary = cloneDictionary(base);
  applyOverrides(dictionary, edited);
  return dictionary;
}

async function fetchOverrides(lang: Language): Promise<void> {
  if (!overrideServer) return;
  try {
    const request = new Request(`${overrideServer}/api/v1/Public/Translation/app/${lang}`, { headers: { Accept: 'application/json' } });
    const response = await globalThis.fetch(request);
    if (!response.ok) return;
    overrides[lang] = (await response.json()) as Record<string, string>;
    if (lang === language) {
      tx = build(lang);
      listeners.forEach((l) => l());
    }
  } catch {
    /* mất mạng: dùng bản gốc */
  }
}

/** Gọi khi biết địa chỉ máy chủ (đã chuẩn hóa) – tải bản sửa của ngôn ngữ đang dùng. */
export function loadOverrides(server: string): Promise<void> {
  overrideServer = server;
  return fetchOverrides(language);
}

/** Đổi ngôn ngữ (nhớ trên máy) – giao diện dựng lại. Lưu vào tài khoản do nơi gọi làm trước (PUT /Me/Language). */
export async function setLanguage(next: Language): Promise<void> {
  if (next === language) return;
  language = next;
  tx = build(next);
  listeners.forEach((l) => l());
  void fetchOverrides(next);
  try {
    await secureStorage.setItem(STORAGE_KEY, next);
  } catch {
    /* không lưu được: lần mở sau về tiếng Việt */
  }
}

/** Đọc lựa chọn đã nhớ (gọi một lần lúc mở app). */
export async function loadLanguage(): Promise<Language> {
  try {
    const stored = await secureStorage.getItem(STORAGE_KEY);
    if (stored) {
      language = toLanguage(stored);
      tx = build(language);
    }
  } catch {
    /* giữ tiếng Việt */
  }
  return language;
}

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => listeners.delete(listener);
};

/** Ngôn ngữ hiện hành (component dựng lại khi đổi). */
export function useLanguage(): Language {
  return useSyncExternalStore(subscribe, () => language, () => language);
}
