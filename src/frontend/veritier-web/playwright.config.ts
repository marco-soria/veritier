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
    // The Vite server with the real api in Development. Publishes the screening list, once per database.
    { name: 'list', testDir: 'e2e/list' },
    // The same, with the list published. `--project=app` runs `list` first.
    { name: 'app', testDir: 'e2e/app', dependencies: ['list'] },
    // The same database after the seed command. No dependency: the list cannot be published again.
    { name: 'seeded', testDir: 'e2e/seeded' },
    // A database of its own, because these publish the second list. scripts/e2e.ps1 makes it.
    { name: 'screening', testDir: 'e2e/screening' },
    // Another one, with files from two months ago.
    { name: 'retention', testDir: 'e2e/retention' },
    // The same files on a PostgreSQL server of its own, because these stop it.
    { name: 'outage', testDir: 'e2e/outage' },
    // The pictures of the README, on the database of scripts/demo.ps1. Nothing else starts it.
    { name: 'readme', testDir: 'e2e/readme' },
    // The production container with a mocked Entra.
    { name: 'image', testDir: 'e2e/image' },
  ],
});
