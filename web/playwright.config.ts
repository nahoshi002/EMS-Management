import { defineConfig } from '@playwright/test';

/**
 * Kiểm thử E2E (web + API) chạy trên Google Chrome đã cài sẵn (channel 'chrome') – không tải trình duyệt riêng.
 * Cần API dev đang chạy (mặc định http://localhost:5080, cơ sở dữ liệu LocalDB có dữ liệu thử); Vite được tự bật nếu chưa chạy.
 * Không chạy trong CI cho tới khi có môi trường API + dữ liệu thử dùng chung.
 */
const webUrl = process.env.E2E_WEB_URL ?? 'http://localhost:5173';

export default defineConfig({
  testDir: './e2e',
  testMatch: '**/*.e2e.ts',
  globalSetup: './e2e/global-setup.ts',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  retries: 0,
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report' }]],
  outputDir: 'test-results',
  use: {
    baseURL: webUrl,
    channel: 'chrome',
    locale: 'vi-VN',
    timezoneId: 'Asia/Ho_Chi_Minh',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  webServer: {
    command: 'npm run dev',
    url: webUrl,
    reuseExistingServer: true,
    timeout: 60_000,
  },
});
