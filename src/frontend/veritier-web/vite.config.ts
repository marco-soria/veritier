import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';
import { runtimeConfigPlugin } from './vite/runtimeConfigPlugin.ts';

const apiUrl = process.env.API_URL ?? 'http://localhost:5217';

export default defineConfig({
  plugins: [react(), tailwindcss(), runtimeConfigPlugin(process.env)],
  server: {
    // The redirect URI registered in Entra names this port, so another one must fail instead of being picked.
    port: Number(process.env.PORT ?? 5173),
    strictPort: true,
    proxy: { '/api': apiUrl, '/dev/token': apiUrl },
  },
  build: {
    sourcemap: false,
    // The CSP allows no data: addresses.
    assetsInlineLimit: 0,
    rolldownOptions: { input: ['index.html', 'redirect.html'] },
  },
  test: {
    include: ['src/**/*.test.{ts,tsx}', 'vite/**/*.test.ts'],
    environment: 'jsdom',
    setupFiles: 'src/testSetup.ts',
    restoreMocks: true,
    unstubGlobals: true,
  },
});
