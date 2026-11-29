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
    // Tách mã theo trang (2026-11-29): antd không ép vào một gói 1,3 MB nữa – Rollup chia theo thành phần mà từng trang dùng,
    // lần đầu chỉ tải phần cần cho trang đang mở. react / query vẫn tách riêng để cache lâu dài.
    chunkSizeWarningLimit: 600,
    rollupOptions: {
      output: {
        manualChunks: {
          react: ['react', 'react-dom', 'react-router-dom'],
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