import { defineConfig, devices } from '@playwright/test';

// scripts/e2e.ps1 and scripts/web-image-smoke.ps1 start what the tests need and set the address.
const baseURL = process.env.E2E_BASE_URL;
if (!baseURL) {
  throw new Error('Run the tests through scripts/e2e.ps1 or scripts/web-image-smoke.ps1.');
}

export default defineConfig({
  forbidOnly: true,
  timeout: 30_000,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: { ...devices['Desktop Chrome'], baseURL, trace: 'retain-on-failure' },
  projects: [
    // The Vite server with the real api in Development.
    { name: 'app', testDir: 'e2e/app' },
    // The same database after the seed command.
    { name: 'seeded', testDir: 'e2e/seeded' },
    // The production container with a mocked Entra.
    { name: 'image', testDir: 'e2e/image' },
  ],
});
