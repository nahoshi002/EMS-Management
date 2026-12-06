import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import '@/shared/global.css';
import { initI18n } from '@/i18n';

// Đa ngôn ngữ (ADR-0013): chọn từ điển TRƯỚC khi nạp giao diện – mọi module dùng `tx` (kể cả ở cấp module) đều nhận đúng ngôn ngữ.
async function start() {
  await initI18n();
  await import('@/shared/dates');
  await (await import('@/shared/antdLocale')).loadAntdLocale();
  const { App } = await import('./App');
  const root = document.getElementById('root');
  if (!root) throw new Error('Thiếu phần tử #root.');
  createRoot(root).render(
    <StrictMode>
      <App />
    </StrictMode>,
  );
}

void start();
