import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import { App as AntApp, ConfigProvider } from 'antd';
import viVN from 'antd/locale/vi_VN';
import type { ReactElement } from 'react';

/** Bọc component bằng antd (vi_VN) + TanStack Query cho test. */
export function renderWithProviders(ui: ReactElement) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return {
    client,
    ...render(
      <ConfigProvider locale={viVN}>
        <AntApp>
          <QueryClientProvider client={client}>{ui}</QueryClientProvider>
        </AntApp>
      </ConfigProvider>,
    ),
  };
}
