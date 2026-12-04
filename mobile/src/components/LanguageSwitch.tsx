import { useState } from 'react';
import { api, unwrap } from '@/api/client';
import { setLanguage, tx, useLanguage, type Language } from '@/i18n';
import { ErrorText, Segmented } from './ui';

/**
 * Đổi ngôn ngữ VI/EN (ADR-0013). <paramref name="account"/>: đã đăng nhập → lưu vào tài khoản (PUT /Me/Language) để web, thông báo, push cùng ngôn ngữ;
 * màn đăng nhập → chỉ nhớ trên máy. Giao diện dựng lại ngay theo ngôn ngữ mới.
 */
export function LanguageSwitch({ account = false }: { account?: boolean }) {
  const current = useLanguage();
  const [error, setError] = useState<unknown>(null);
  const change = async (next: Language) => {
    if (next === current) return;
    setError(null);
    try {
      if (account) await unwrap(api.PUT('/api/v1/Me/Language', { body: { language: next } }));
      await setLanguage(next);
    } catch (e) {
      setError(e);
    }
  };
  return (
    <>
      <Segmented<Language> value={current} onChange={(v) => void change(v)}
        options={[{ value: 'vi', label: tx.language.vi }, { value: 'en', label: tx.language.en }]} />
      <ErrorText error={error} />
    </>
  );
}
