/// <reference types="vitest/config" />
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// The dev server proxies /api to the AMS API so the browser sees one origin.
// That keeps the refresh cookie first-party and SameSite=Strict.
const apiUrl = process.env.AMS_API_URL ?? 'http://localhost:5180';

export default defineConfig({
  plugins: [react()],
  // Bundles go under /static (cached for a year by the API); /assets is an app route, the asset register.
  build: { assetsDir: 'static' },
  server: {
    port: 5173,
    strictPort: true,
    proxy: { '/api': { target: apiUrl, changeOrigin: false } },
  },
  preview: {
    port: 4173,
    proxy: { '/api': { target: apiUrl, changeOrigin: false } },
  },
  test: {
    environment: 'jsdom',
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
    css: false,
  },
});
