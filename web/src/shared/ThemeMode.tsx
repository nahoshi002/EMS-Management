import { DesktopOutlined, MoonOutlined, SunOutlined } from '@ant-design/icons';
import { App, ConfigProvider, Segmented, theme as antdTheme } from 'antd';
import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { tx } from '@/i18n';
import { accentFor, categoricalFor, otherFor, seriesFor, themeFor } from './theme';

/**
 * Nền tối (chủ dự án 2026-12-06): Sáng / Tối / Theo máy. Lựa chọn nhớ trên máy (đọc trước lần vẽ đầu – không nháy nền trắng) và lưu theo tài khoản
 * (PUT /Me/Theme) để máy khác và app dùng cùng chế độ; sau đăng nhập, chế độ của tài khoản thắng (AuthContext gọi applyAccountTheme).
 */
export type ThemeMode = 'light' | 'dark' | 'system';
export const THEME_MODES: ThemeMode[] = ['light', 'dark', 'system'];

const STORAGE_KEY = 'ems.theme';
const darkQuery = () => (typeof window !== 'undefined' && window.matchMedia ? window.matchMedia('(prefers-color-scheme: dark)') : null);

export const toThemeMode = (value: string | null | undefined): ThemeMode =>
  value === 'light' || value === 'dark' ? value : 'system';

function storedMode(): ThemeMode {
  try {
    return toThemeMode(localStorage.getItem(STORAGE_KEY));
  } catch {
    return 'system';
  }
}

function remember(mode: ThemeMode) {
  try {
    localStorage.setItem(STORAGE_KEY, mode);
  } catch {
    /* trình duyệt chặn lưu trữ */
  }
}

interface ThemeState {
  mode: ThemeMode;
  dark: boolean;
  setMode: (mode: ThemeMode) => void;
}

const ThemeContext = createContext<ThemeState>({ mode: 'system', dark: false, setMode: () => undefined });

// Chế độ của tài khoản (AuthContext) → provider đang chạy.
let accountListener: ((mode: ThemeMode) => void) | null = null;
export function applyAccountTheme(value: string | null | undefined) {
  const mode = toThemeMode(value);
  remember(mode);
  accountListener?.(mode);
}

/** Đặt biến CSS --ems-* theo token antd đang dùng – component dùng `color: 'var(--ems-danger)'` thay vì mã màu cứng. */
function CssVariables({ dark }: { dark: boolean }) {
  const { token } = antdTheme.useToken();
  useEffect(() => {
    const root = document.documentElement;
    const vars: Record<string, string> = {
      '--ems-primary': token.colorPrimary,
      '--ems-text': token.colorText,
      '--ems-text-heading': token.colorTextHeading,
      '--ems-text-secondary': token.colorTextSecondary,
      '--ems-danger': token.colorError,
      '--ems-danger-bg': token.colorErrorBg,
      '--ems-danger-border': token.colorErrorBorder,
      '--ems-success': token.colorSuccess,
      '--ems-warning': token.colorWarning,
      '--ems-bg-layout': token.colorBgLayout,
      '--ems-bg-container': token.colorBgContainer,
      '--ems-border': token.colorBorderSecondary,
      '--ems-accent': accentFor(dark),
      '--ems-series-1': seriesFor(dark)[0],
      '--ems-series-2': seriesFor(dark)[1],
      ...Object.fromEntries(categoricalFor(dark).map((c, i) => [`--ems-cat-${i + 1}`, c])),
      '--ems-cat-other': otherFor(dark),
      '--ems-shadow': dark ? '0 0 0 1px rgba(255,255,255,0.04)' : '0 1px 2px rgba(16,24,40,0.04), 0 2px 8px rgba(16,24,40,0.05)',
      '--ems-shadow-hover': dark ? '0 0 0 1px rgba(255,255,255,0.10), 0 8px 24px rgba(0,0,0,0.6)' : '0 4px 12px rgba(16,24,40,0.08), 0 12px 28px rgba(31,78,121,0.10)',
    };
    for (const [k, v] of Object.entries(vars)) root.style.setProperty(k, v);
    root.dataset.theme = dark ? 'dark' : 'light';
    root.style.colorScheme = dark ? 'dark' : 'light';
  }, [token, dark]);
  return null;
}

/** Bọc ConfigProvider của antd: chọn bộ màu sáng/tối theo lựa chọn + cài đặt máy. */
export function ThemeModeProvider({ locale, children }: { locale: Parameters<typeof ConfigProvider>[0]['locale']; children: ReactNode }) {
  const [mode, setModeState] = useState<ThemeMode>(storedMode);
  const [systemDark, setSystemDark] = useState(() => darkQuery()?.matches ?? false);

  useEffect(() => {
    const query = darkQuery();
    if (!query) return;
    const onChange = (e: MediaQueryListEvent) => setSystemDark(e.matches);
    query.addEventListener('change', onChange);
    return () => query.removeEventListener('change', onChange);
  }, []);

  useEffect(() => {
    accountListener = setModeState;
    return () => {
      accountListener = null;
    };
  }, []);

  const setMode = useCallback((next: ThemeMode) => {
    remember(next);
    setModeState(next);
  }, []);

  const dark = mode === 'dark' || (mode === 'system' && systemDark);
  const value = useMemo(() => ({ mode, dark, setMode }), [mode, dark, setMode]);
  return (
    <ThemeContext.Provider value={value}>
      {/* Danh sách chọn rộng theo nội dung (tối thiểu bằng ô chọn) để thấy đủ mã + tên khi ô hẹp; giới hạn chiều rộng ở global.css. */}
      <ConfigProvider locale={locale} theme={themeFor(dark)} popupMatchSelectWidth={false}>
        <CssVariables dark={dark} />
        {children}
      </ConfigProvider>
    </ThemeContext.Provider>
  );
}

export const useThemeMode = () => useContext(ThemeContext);

/** Nút Sáng/Tối/Theo máy. <paramref name="account"/>: đã đăng nhập → lưu vào tài khoản (PUT /Me/Theme). */
export function ThemeSwitch({ account = false, size = 'small' }: { account?: boolean; size?: 'small' | 'middle' }) {
  const { mode, setMode } = useThemeMode();
  const { message } = App.useApp();
  const t = tx.themeMode;
  const change = async (next: ThemeMode) => {
    const previous = mode;
    setMode(next);
    if (!account) return;
    try {
      await unwrap(api.PUT('/api/v1/Me/Theme', { body: { theme: next } }));
    } catch (e) {
      setMode(previous);
      message.error(errorMessage(e));
    }
  };
  return (
    <Segmented<ThemeMode>
      size={size}
      aria-label={t.label}
      value={mode}
      onChange={(v) => void change(v)}
      options={[
        { value: 'light', icon: <SunOutlined />, title: t.light, label: <span className="ems-sr-only">{t.light}</span> },
        { value: 'dark', icon: <MoonOutlined />, title: t.dark, label: <span className="ems-sr-only">{t.dark}</span> },
        { value: 'system', icon: <DesktopOutlined />, title: t.system, label: <span className="ems-sr-only">{t.system}</span> },
      ]}
    />
  );
}
