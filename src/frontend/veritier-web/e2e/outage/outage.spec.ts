import { execFileSync } from 'node:child_process';
import { expect, test, type Page } from '@playwright/test';
import { check, signInAs } from '../app/support.ts';

// scripts/e2e.ps1 gives these tests a PostgreSQL server of their own, with the files of "Retention", because they stop it.
test.describe.configure({ mode: 'serial', timeout: 90_000 });

const container = process.env.E2E_DATABASE_CONTAINER ?? '';
const stopDatabase = () => execFileSync('docker', ['stop', '--timeout', '5', container]);
const startDatabase = () => execFileSync('docker', ['start', container]);
const message = (page: Page) => page.getByText('VeriTier cannot be reached.', { exact: true });
/** The pauses grow, so coming back can take as long as the outage did. */
const isBack = { timeout: 40_000 };

test.afterEach(() => {
  startDatabase();
});

test('a list stays readable, and goes on by itself when the database is back', async ({ page }) => {
  await signInAs(page, 'Analyst', '/customer-files');
  await expect(page.getByText('34 files shown.')).toBeVisible();
  let loads = 0;
  page.on('load', () => loads++);

  stopDatabase();
  await page.getByRole('button', { name: 'Apply' }).click();

  await expect(message(page)).toHaveCount(1);
  await expect(message(page)).toBeVisible();
  await expect(page.getByText('34 files shown.')).toBeVisible();
  await check(page);

  startDatabase();
  await expect(message(page)).toHaveCount(0, isBack);
  await expect(page.getByText('34 files shown.')).toBeVisible();
  expect(loads).toBe(0);
});

test('a page that opens during an outage says it once, and "Try now" goes on', async ({ page }) => {
  await signInAs(page, 'Analyst', '/customer-files');
  stopDatabase();
  await page.getByRole('link', { name: 'Reviews' }).click();

  await expect(message(page)).toHaveCount(1);
  await expect(page.getByText('Not loaded yet.').first()).toBeVisible();
  await check(page);

  startDatabase();
  await expect(async () => {
    const tryNow = page.getByRole('button', { name: 'Try now' });
    if (await tryNow.isVisible()) {
      await tryNow.click({ timeout: 1_000 });
    }
    await expect(message(page)).toHaveCount(0, { timeout: 2_000 });
  }).toPass(isBack);
  await expect(page.getByText('Not loaded yet.')).toHaveCount(0);
});

test('a form keeps what was typed and is sent again only by the user', async ({ page }) => {
  await signInAs(page, 'Analyst', '/customer-files/new');
  await page.getByLabel('Given name').fill('Zyxoutina');
  await page.getByLabel('Family name').fill('Testperson');
  await page.getByLabel('Date of birth').fill('1990-02-03');
  await page.getByLabel('Nationality').selectOption('PE');
  await page.getByLabel('Country of residence').selectOption('BR');
  await page.getByLabel('Document type').selectOption('Passport');
  await page.getByLabel('Issuing country').selectOption('PE');
  await page.getByLabel('Document number').fill('ZZ-OUTAGE-1');
  await page.getByLabel('Occupation').selectOption('Retired');
  await page.getByLabel('Expected monthly volume (USD)').selectOption('Under1000');
  await page.getByLabel('Source of funds').selectOption('Pension');
  await page.getByLabel('No', { exact: true }).check();
  let writes = 0;
  page.on('request', (request) => {
    if (request.method() === 'POST' && request.url().endsWith('/customer-files')) {
      writes++;
    }
  });

  stopDatabase();
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByText('VeriTier cannot be reached now. It may have been saved.')).toBeVisible();
  await expect(page.getByLabel('Document number')).toHaveValue('ZZ-OUTAGE-1');
  await check(page);

  startDatabase();
  await expect.poll(async () => (await page.request.get(`${process.env.E2E_API_URL ?? ''}/health`)).status()).toBe(200);
  await expect(page.getByLabel('Given name')).toHaveValue('Zyxoutina');
  expect(writes).toBe(1);
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Zyxoutina Testperson' })).toBeVisible();
  expect(writes).toBe(2);
});

test('a run stops, keeps its sum and is continued by the user', async ({ page }) => {
  await signInAs(page, 'Admin', '/retention');
  await page.getByRole('button', { name: 'Erase the 33 files that are due' }).click();
  // The database goes away between two requests of the run.
  let requests = 0;
  await page.route('**/api/v1/retention/erasures', async (route) => {
    if (++requests === 2) {
      stopDatabase();
    }
    await route.continue();
  });
  await page.getByRole('button', { name: 'Yes, erase them' }).click();

  await expect(page.getByText(/^The run stopped\. 2\d files erased\.$/)).toBeVisible();
  await expect(message(page)).toHaveCount(1);
  await check(page);

  startDatabase();
  await expect(message(page)).toHaveCount(0, isBack);
  expect(requests).toBe(2);
  await page.getByRole('button', { name: 'Continue' }).click();

  await expect(page.getByText('The run is complete. At least 32 files erased.')).toBeVisible();
  await check(page);
});
