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

/** Đổi ngôn ngữ (nhớ trên máy) – giao diện dựng lại. Lưu vào tài khoản do nơi gọi làm trước (PUT /Me/Language). */
export async function setLanguage(next: Language): Promise<void> {
  if (next === language) return;
  language = next;
  tx = next === 'en' ? en : vi;
  listeners.forEach((l) => l());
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
      tx = language === 'en' ? en : vi;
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
