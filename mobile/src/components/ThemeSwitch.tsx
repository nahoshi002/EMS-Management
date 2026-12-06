import { useState } from 'react';
import { api, unwrap } from '@/api/client';
import { tx } from '@/i18n';
import { setThemeMode, useThemeMode, type ThemeMode } from '@/lib/theme';
import { ErrorText, Segmented } from './ui';

/**
 * Sáng / Tối / Theo máy (nền tối 2026-12-06). <paramref name="account"/>: đã đăng nhập → lưu vào tài khoản (PUT /Me/Theme) để web và máy khác cùng
 * chế độ; màn đăng nhập → chỉ nhớ trên máy. Giao diện dựng lại ngay theo bảng màu mới.
 */
export function ThemeSwitch({ account = false }: { account?: boolean }) {
  const { mode } = useThemeMode();
  const [error, setError] = useState<unknown>(null);
  const change = async (next: ThemeMode) => {
    if (next === mode) return;
    setError(null);
    const previous = mode;
    await setThemeMode(next);
    if (!account) return;
    try {
      await unwrap(api.PUT('/api/v1/Me/Theme', { body: { theme: next } }));
    } catch (e) {
      await setThemeMode(previous);
      setError(e);
    }
  };
  return (
    <>
      <Segmented<ThemeMode> value={mode} onChange={(v) => void change(v)}
        options={[
          { value: 'light', label: tx.themeMode.light },
          { value: 'dark', label: tx.themeMode.dark },
          { value: 'system', label: tx.themeMode.system },
        ]} />
      <ErrorText error={error} />
    </>
  );
}
