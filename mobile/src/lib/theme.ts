import { useSyncExternalStore } from 'react';
import { Appearance, StyleSheet } from 'react-native';
import { secureStorage } from './secureStorage';

/**
 * Nền tối của app (chủ dự án 2026-12-06): Sáng / Tối / Theo máy – cùng lựa chọn với web, lưu theo tài khoản (PUT /Me/Theme) và nhớ trên máy.
 * `colors` là MỘT đối tượng dùng chung: đổi nền thì thay giá trị tại chỗ, tăng phiên bản; style tạo bằng `themedStyles` tự tính lại theo phiên bản,
 * và `ThemeGate` (_layout) dựng lại cây giao diện – component không phải sửa từng chỗ dùng `colors.x`.
 */
export type ThemeMode = 'light' | 'dark' | 'system';

/** Bảng màu cùng tông với bản web (web/src/shared/theme.ts): xanh bệnh viện, nền xám xanh nhạt, menu xanh đậm. */
export const lightPalette = {
  primary: '#1765ad',
  primarySoft: '#e8f1fb',
  navy: '#0f2744',
  danger: '#cf1322',
  dangerSoft: '#fff1f0',
  dangerBorder: '#ffccc7',
  warning: '#ad6800',
  warningSoft: '#fff7e6',
  success: '#237804',
  successSoft: '#f0f9eb',
  text: '#1f2937',
  muted: '#6b7280',
  faint: '#9ca3af',
  border: '#e5e7eb',
  background: '#f3f5f9',
  card: '#ffffff',
  subtle: '#f8fafc', // khối phụ trong thẻ (ô chia, biểu mẫu nhỏ)
  neutralSoft: '#f3f4f6', // nền nhãn trung tính, ô ngày
  segment: '#eceff4', // nền nút chọn nhiều mục
  input: '#fafbfc',
  onPrimary: '#ffffff', // chữ/biểu tượng trên nền màu chính, nền xanh đậm
  shadow: '#0f2744',
};

export type Palette = typeof lightPalette;

export const darkPalette: Palette = {
  primary: '#4c9be0',
  primarySoft: '#16314d',
  navy: '#0b1626',
  danger: '#ff6b6b',
  dangerSoft: '#3a1618',
  dangerBorder: '#7a2a2e',
  warning: '#f0b23b',
  warningSoft: '#3a2c10',
  success: '#5cc46a',
  successSoft: '#163020',
  text: '#e6eaf0',
  muted: '#9aa4b2',
  faint: '#6b7584',
  border: '#2a3442',
  background: '#0d131c',
  card: '#151c27',
  subtle: '#1b2331',
  neutralSoft: '#222b38',
  segment: '#1f2835',
  input: '#111823',
  onPrimary: '#ffffff',
  shadow: '#000000',
};

export const colors: Palette = { ...lightPalette };

const STORAGE_KEY = 'ems.theme';
let mode: ThemeMode = 'system';
let dark = false;
let version = 0;
const listeners = new Set<() => void>();

export const toThemeMode = (value: string | null | undefined): ThemeMode => (value === 'light' || value === 'dark' ? value : 'system');

function apply(force = false) {
  const nextDark = mode === 'dark' || (mode === 'system' && Appearance.getColorScheme() === 'dark');
  if (!force && nextDark === dark && version > 0) {
    listeners.forEach((l) => l());
    return;
  }
  dark = nextDark;
  Object.assign(colors, dark ? darkPalette : lightPalette);
  version++;
  listeners.forEach((l) => l());
}

let appearanceSubscribed = false;

/** Đọc lựa chọn đã nhớ (gọi một lần lúc mở app) và theo dõi cài đặt sáng/tối của máy. */
export async function loadThemeMode(): Promise<void> {
  try {
    mode = toThemeMode(await secureStorage.getItem(STORAGE_KEY));
  } catch {
    mode = 'system';
  }
  apply(true);
  if (!appearanceSubscribed) {
    appearanceSubscribed = true;
    Appearance.addChangeListener(() => apply());
  }
}

/** Đổi chế độ (nhớ trên máy). Lưu vào tài khoản do nơi gọi làm (PUT /Me/Theme). */
export async function setThemeMode(next: ThemeMode): Promise<void> {
  mode = next;
  apply();
  try {
    await secureStorage.setItem(STORAGE_KEY, next);
  } catch {
    /* không lưu được: lần mở sau theo máy */
  }
}

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => listeners.delete(listener);
};

/** Chế độ đang chọn và nền đang dùng (component dựng lại khi đổi). */
export function useThemeMode(): { mode: ThemeMode; dark: boolean } {
  const key = useSyncExternalStore(subscribe, () => `${mode}|${dark ? 1 : 0}`, () => `${mode}|${dark ? 1 : 0}`);
  const [m, d] = key.split('|');
  return { mode: m as ThemeMode, dark: d === '1' };
}

export const isDark = () => dark;

/**
 * Thay cho StyleSheet.create ở cấp module: style được tạo lại khi đổi nền (lần đọc đầu tiên sau khi đổi), vì hàm tạo đọc `colors` lúc chạy.
 */
type Styles = Parameters<typeof StyleSheet.create>[0];

export function themedStyles<T extends Styles>(factory: () => T & Styles): Readonly<T> {
  let cache: Readonly<T> | undefined;
  let at = -1;
  const current = (): Readonly<T> => {
    if (at !== version || !cache) {
      cache = StyleSheet.create(factory());
      at = version;
    }
    return cache as Readonly<T>;
  };
  return new Proxy({} as Readonly<T>, {
    get: (_target, key) => current()[key as keyof T],
    has: (_target, key) => key in current(),
    ownKeys: () => Reflect.ownKeys(current()),
    getOwnPropertyDescriptor: (_target, key) => ({ ...Reflect.getOwnPropertyDescriptor(current(), key), configurable: true }),
  });
}
