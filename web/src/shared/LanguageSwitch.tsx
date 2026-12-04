import { GlobalOutlined } from '@ant-design/icons';
import { App, Segmented } from 'antd';
import { useState } from 'react';
import { api, unwrap } from '@/api/client';
import { errorMessage } from '@/api/problem';
import { language, switchLanguage, tx, type Language } from '@/i18n';

/**
 * Nút đổi ngôn ngữ VI/EN (ADR-0013). <paramref name="account"/>: đã đăng nhập → lưu vào tài khoản (PUT /Me/Language) để máy khác, app và thông báo
 * cùng ngôn ngữ; chưa đăng nhập (trang đăng nhập, khảo sát) → chỉ nhớ trên máy. Đổi xong tải lại trang.
 */
export function LanguageSwitch({ account = false, size = 'small' }: { account?: boolean; size?: 'small' | 'middle' }) {
  const { message } = App.useApp();
  const [busy, setBusy] = useState(false);
  const change = async (next: Language) => {
    if (next === language || busy) return;
    setBusy(true);
    try {
      if (account) await unwrap(api.PUT('/api/v1/Me/Language', { body: { language: next } }));
      switchLanguage(next);
    } catch (e) {
      message.error(errorMessage(e));
      setBusy(false);
    }
  };
  return (
    <Segmented<Language>
      size={size}
      aria-label={tx.language.label}
      disabled={busy}
      value={language}
      onChange={(v) => void change(v)}
      options={[
        { value: 'vi', label: <span lang="vi" title={tx.language.vi}><GlobalOutlined /> VI</span> },
        { value: 'en', label: <span lang="en" title={tx.language.en}>EN</span> },
      ]}
    />
  );
}
