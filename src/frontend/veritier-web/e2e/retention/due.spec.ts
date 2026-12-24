import { expect, test } from '@playwright/test';
import { check, headersOf, signInAs } from '../app/support.ts';

// scripts/e2e.ps1 filled the database with files from two months ago: a closed one, a rejected one, an approved one and 31 drafts,
// one of which somebody changed in the database.
test.describe.configure({ mode: 'serial' });

test('nobody but an admin sees what is due', async ({ page, request }) => {
  await signInAs(page, 'Analyst', '/retention');
  await expect(page.getByText(/^Only an admin can erase/)).toBeVisible();
  await expect(page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Retention' })).toHaveCount(0);
  await check(page);
  const refused = await request.post('/api/v1/retention/erasures', {
    headers: await headersOf(request, 'analyst'),
    data: {},
  });
  expect(refused.status()).toBe(403);
});

test('an admin erases what is due, and the changed file stays', async ({ page }) => {
  await signInAs(page, 'Admin', '/retention');
  await expect(page.getByText(/^The period of 33 files is over\. The first 10:$/)).toBeVisible();
  await check(page);
  await page.getByRole('button', { name: 'Erase the 33 files that are due' }).click();
  const question = page.getByRole('group', { name: 'Erase 33 files?' });
  await expect(question).toBeFocused();
  await check(page);

  // The second request waits, so that the page can be looked at.
  let goOn: () => void = () => undefined;
  const isLookedAt = new Promise<void>((resolve) => (goOn = resolve));
  let requests = 0;
  await page.route('**/api/v1/retention/erasures', async (route) => {
    if (++requests === 2) {
      await isLookedAt;
    }
    await route.continue();
  });
  await question.getByRole('button', { name: 'Yes, erase them' }).click();
  await expect(page.getByText(/^Erasing… \d+ files erased\. \d+ due\.$/)).toBeVisible();
  await expect.poll(() => requests).toBe(2);
  await expect(page.getByText('7 days after the rejection', { exact: true })).toBeVisible();
  await check(page);
  goOn();

  await expect(page.getByText('The run is complete. 32 files erased.')).toBeVisible();
  await expect(page.getByText(/^1 file was not erased,/)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Erase the file that is due' })).toBeVisible();
  await check(page);

  await page.getByRole('link', { name: 'Check the trail in Audit' }).click();
  await page.getByRole('button', { name: 'Run the check' }).click();
  await expect(page.getByText('The check found 1 problem.')).toBeVisible();
  await expect(page.getByText(/^32 files were erased\./)).toBeVisible();
  await check(page);
});

test('a guest reads the history of an erased file and finds nobody by name', async ({ page }) => {
  await signInAs(page, 'Guest', '/customer-files?status=Erased&order=OldestFirst');
  await expect(page.getByText('32 files shown.')).toBeVisible();
  await check(page);
  // The oldest one had a hit, a case, a decision and an end.
  await page
    .getByRole('link', { name: /^Erased file/ })
    .first()
    .click();
  await expect(page.getByText(/The period after the end of the relationship was over\./)).toBeVisible();
  await expect(page.getByText('Case finished')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Open the case' })).toHaveCount(0);
  await expect(page.getByText('Data erased')).toBeVisible();
  await check(page);
});
