import { expect, test, type Page } from '@playwright/test';
import { check, signInAs } from '../app/support.ts';

// The run has one database and an edition is published once, so the first test prepares the others. The project `app`
// depends on this one: its tests find the list published.
test.describe.configure({ mode: 'serial' });

const heading = (page: Page) => page.getByRole('heading', { level: 1 });
const entries = (page: Page) => page.getByRole('main').getByRole('listitem');

test('an admin publishes the available edition in two steps and sees it', async ({ page }) => {
  await signInAs(page, 'Admin', '/screening-lists');
  await expect(page.getByText('No version has been published yet.')).toBeVisible();
  await page.getByRole('button', { name: 'Publish edition 2026-12' }).click();
  const question = page.getByRole('group', { name: 'Publish edition 2026-12?' });
  await expect(question).toBeFocused();
  await expect(question).toContainText('This cannot be undone.');
  await check(page);

  await question.getByRole('button', { name: 'Yes, publish it' }).click();
  await expect(page.getByText('Edition 2026-12 was published as version 1.').locator('..')).toBeFocused();
  await expect(entries(page)).toHaveText([/Version 1 Active.*Edition 2026-12.*240 entries, threshold 0\.88/]);
  // The next edition is offered at once. These tests leave it: e2e/screening publishes it.
  await expect(page.getByText(/^Edition 2026-12-24, 24 December 2026, 246 entries\.$/)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Publish edition 2026-12-24' })).toBeVisible();
  await check(page);
});

for (const identity of ['Guest', 'Analyst', 'Reviewer']) {
  test(`${identity} reads every entry and sees no way to publish`, async ({ page }) => {
    await signInAs(page, identity, '/screening-lists');
    await expect(entries(page)).toHaveCount(1);
    await expect(page.getByText('Available edition')).toHaveCount(0);
    await expect(page.getByRole('button', { name: /Publish/ })).toHaveCount(0);

    await page.getByRole('link', { name: 'Version 1' }).click();
    await expect(heading(page)).toHaveText('Screening list, version 1');
    await expect(page).toHaveTitle('Screening list · VeriTier');
    await expect(page.getByText(/Every name on this list is invented/)).toBeVisible();
    await expect(entries(page)).toHaveCount(50);
    if (identity === 'Guest') {
      await check(page);
    }

    for (const count of [100, 150, 200, 240]) {
      await page.getByRole('button', { name: 'Show more' }).click();
      await expect(entries(page)).toHaveCount(count);
    }
    await expect(page.getByText('These are all the entries.')).toBeFocused();
    const references = await entries(page).evaluateAll((all) => all.map((row) => row.firstElementChild?.textContent));
    expect(new Set(references).size).toBe(240);
  });
}
