import { expect, test, type Page } from '@playwright/test';
import { check, newDocumentNumber, secondAnalyst, signInAs } from './support.ts';

const tier = (page: Page) => page.getByText(/^(Simplified|Standard|Enhanced), \d+ points$/);

/** PEP-0033 of the edition. The name is invented. */
const onTheList = { givenName: 'Velumeplo', familyName: 'Oskustra', dateOfBirth: '1964-05-28', nationality: 'PE' };

/** screeningLists.spec.ts publishes the list, and its first test needs a database without one. */
test.beforeEach(async ({ request }) => {
  const analyst = await secondAnalyst(request);
  await expect.poll(() => analyst.countLists(), { timeout: 25_000 }).toBe(1);
});

async function submit(page: Page) {
  await page.getByRole('button', { name: 'Submit' }).click();
  const question = page.getByRole('group', { name: 'Submit this file?' });
  await expect(question).toBeFocused();
  await question.getByRole('button', { name: 'Yes, submit it' }).click();
  await expect(page.getByText('The file was submitted.')).toBeFocused();
}

test('a file on the list becomes Enhanced, explains why, and cannot be edited', async ({ page, request }) => {
  const id = await (await secondAnalyst(request)).create({ ...onTheList, documentNumber: newDocumentNumber() });
  await signInAs(page, 'Analyst', `/customer-files/${id}`);
  await page.getByRole('button', { name: 'Submit' }).click();
  await expect(page.getByText(/nobody can edit it or withdraw it/)).toBeVisible();
  await check(page);
  await page.getByRole('button', { name: 'Cancel' }).click();
  await expect(page.getByRole('button', { name: 'Submit' })).toBeFocused();

  await submit(page);

  await expect(tier(page)).toHaveText('Enhanced, 40 points');
  await expect(page.getByText('There is a strong hit on the screening list.')).toBeVisible();
  await expect(page.getByRole('row', { name: 'Total 40' })).toBeVisible();
  const hit = page.getByRole('listitem').filter({ hasText: 'PEP-0033' });
  await expect(hit).toContainText('Strong hit, score 1.0000');
  await expect(hit).toContainText('the same date of birth and the same nationality');
  await expect(page).toHaveTitle('Customer file · VeriTier');
  await expect(page.getByRole('link', { name: 'Edit' })).toHaveCount(0);
  await check(page);

  await page.getByRole('link', { name: 'risk policy version 1' }).click();
  await expect(page.getByText(/These are demo values/)).toBeVisible();
  await expect(page.getByRole('row', { name: 'Zefronia (invented) High' })).toBeVisible();
  await check(page);

  await signInAs(page, 'Analyst', `/customer-files/${id}/edit`);
  await expect(page.getByText(/not a draft any more/)).toBeVisible();
  await expect(page.getByRole('textbox')).toHaveCount(0);
});

test('a clean file is Simplified, and a guest reads the result', async ({ page, request }) => {
  const id = await (await secondAnalyst(request)).create({ givenName: 'Cleanina' });
  await signInAs(page, 'Reviewer', `/customer-files/${id}`);
  await submit(page);
  await expect(tier(page)).toHaveText('Simplified, 5 points');
  await expect(page.getByText(/^No hits\./)).toBeVisible();

  await signInAs(page, 'Guest', '/customer-files');
  await page.locator(`a[href="/customer-files/${id}"]`).click();
  await expect(tier(page)).toHaveText('Simplified, 5 points');
  await expect(page.getByRole('table', { name: 'Points by factor' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Submit' })).toHaveCount(0);
});
