/// <reference types="vitest/config" />
import { fileURLToPath, URL } from 'node:url';
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

// Dev: http://localhost:5173, gọi API qua proxy /api → Ems.Api (http://localhost:5080) nên không cần CORS.
export default defineConfig({
  plugins: [react()],
  resolve: { alias: { '@': fileURLToPath(new URL('./src', import.meta.url)) } },
  server: {
    port: 5173,
    // KT-01: máy chủ đăng nhập OIDC (/connect, /account, /.well-known) cũng nằm trong Ems.Api – cùng nguồn với SPA như khi triển khai.
    proxy: Object.fromEntries(
      ['/api', '/connect', '/account', '/.well-known'].map((p) => [p, { target: process.env.EMS_API_URL ?? 'http://localhost:5080', changeOrigin: true }]),
    ),
  },
  build: {
    // antd ~1 MB đã nén tối thiểu – tách vendor để trình duyệt cache lâu dài.
    chunkSizeWarningLimit: 1400,
    rollupOptions: {
      output: {
        manualChunks: {
          react: ['react', 'react-dom', 'react-router-dom'],
          antd: ['antd', '@ant-design/icons', 'dayjs'],
          query: ['@tanstack/react-query', 'openapi-fetch'],
        },
      },
    },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    css: false,
  },
});