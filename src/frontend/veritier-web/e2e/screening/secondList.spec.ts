import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import { check, find, finishCase, headersOf, secondAnalyst, signInAs, start } from '../app/support.ts';

// One story on a database of its own, from the first list to a decision after the second one. Every name is invented.
test.describe.configure({ mode: 'serial' });

const numbers = (page: Page) => page.getByRole('region', { name: 'Comparison with the active screening list' });
const rows = (page: Page) => page.getByRole('main').getByRole('listitem');
const compareButton = (page: Page) => page.getByRole('button', { name: 'Compare them now' });

/** The new entry of the second list has the name of the first. The entry of the second one gains a nationality. */
const newEntry = { givenName: 'Blorihask', familyName: 'Jaskihask', dateOfBirth: '1960-06-22', nationality: 'CL' };
const changedEntry = { givenName: 'Grenumedran', familyName: 'Zorurix', dateOfBirth: '1962-03-02', nationality: 'UY' };

let withNewEntry = '';
let withoutNews = '';

async function decide(request: APIRequestContext, fileId: string, data: object) {
  const headers = await headersOf(request, 'reviewer');
  const response = await request.post(`/api/v1/customer-files/${fileId}/decisions`, { headers, data });
  expect(response.status()).toBe(200);
}

test('an admin publishes the next edition and hears that nobody was compared with it', async ({ page, request }) => {
  const admin = await headersOf(request, 'admin');
  const first = await request.post('/api/v1/screening-lists', { headers: admin, data: { edition: '2026-12' } });
  expect(first.status()).toBe(201);
  const analyst = await secondAnalyst(request);
  const approve = async (change: object) => {
    const fileId = await analyst.create(change);
    const headers = await headersOf(request, 'analyst2');
    const submitted = await request.post(`/api/v1/customer-files/${fileId}/submission`, {
      headers,
      data: { version: 1 },
    });
    expect(submitted.status()).toBe(200);
    await decide(request, fileId, { version: 2, kind: 'Approve' });
    return fileId;
  };
  withNewEntry = await approve(newEntry);
  withoutNews = await approve({});
  const known = await analyst.submit(changedEntry);
  await finishCase(request, known.caseId, 'FalsePositive');
  await decide(request, known.fileId, { version: 2, kind: 'Approve' });

  await signInAs(page, 'Admin', '/screening-lists');
  await page.getByRole('button', { name: 'Publish edition 2026-12-24' }).click();
  await page.getByRole('button', { name: 'Yes, publish it' }).click();
  await expect(page.getByText('Edition 2026-12-24 was published as version 2.')).toBeVisible();
  await expect(page.getByText(/The approved files were not compared with it yet\./)).toBeVisible();
  await expect(page.getByText(/It is published already/)).toBeVisible();
  await check(page);
  await page
    .getByText(/The approved files were not compared/)
    .getByRole('link', { name: 'Reviews' })
    .click();

  // An admin reads the number and has no button.
  await expect(numbers(page)).toContainText(
    '3 approved files were not compared with the active screening list, version 2.',
  );
  await expect(compareButton(page)).toHaveCount(0);
});

test('an analyst compares the approved files and starts the review of a new hit', async ({ page }) => {
  await signInAs(page, 'Analyst', `/customer-files/${withoutNews}`);
  await expect(page.getByText(/not compared yet with the active screening list, version 2\./)).toBeVisible();
  await page.getByRole('link', { name: 'Reviews', exact: true }).first().click();
  await expect(numbers(page)).toContainText('3 approved files were not compared');
  await check(page);

  await compareButton(page).click();

  const done = page.getByText('The comparison is complete. 3 approved files compared with version 2, 2 with new hits.');
  await expect(done.locator('..')).toBeFocused();
  await expect(numbers(page)).toContainText('No approved file waits to be compared');
  await expect(rows(page).filter({ hasText: 'New hits on list version 2' })).toHaveCount(2);
  await check(page);
  await numbers(page).getByRole('link', { name: 'Show the files with new hits' }).click();
  await expect(page).toHaveURL('/reviews?status=NewHits');
  await expect(rows(page)).toHaveCount(2);
  await check(page);

  await rows(page).getByRole('link', { name: 'Grenumedran Zorurix' }).click();
  const changed = page.getByRole('listitem').filter({ hasText: 'SAN-0019' }).filter({ hasText: 'Changed entry' });
  await expect(changed).toContainText('Strong hit');
  await expect(changed).toContainText('Corroborated by the same nationality.');
  await check(page);

  await page.goto('/reviews?status=NewHits');
  await signInAs(page, 'Analyst', `/customer-files/${withNewEntry}`);
  await expect(page.getByRole('heading', { name: 'New hits on list version 2' })).toBeVisible();
  await expect(page.getByRole('listitem').filter({ hasText: 'PEP-0081' })).toContainText(
    'New entry: it was not on the list',
  );
  await expect(page.getByText(/^Compared with a new list/)).toBeVisible();
  await expect(page.getByLabel('Reason for a review before its date')).toHaveCount(0);
  await page.getByLabel('Reason for ending the relationship').selectOption('We ended it');
  await page.getByRole('button', { name: 'End the relationship' }).click();
  const end = page.getByRole('group', { name: 'End the relationship with this customer?' });
  await expect(end).toContainText('This file has new hits on list version 2 that nobody reviewed.');
  await check(page);
  await end.getByRole('button', { name: 'Cancel' }).click();
  await check(page);
  await page.getByRole('button', { name: 'Start the review' }).click();
  const question = page.getByRole('group', { name: 'Start this review?' });
  await expect(question).toContainText('Reason: there is a new screening list.');
  await question.getByRole('button', { name: 'Yes, start it' }).click();
  await expect(page.getByText('This file is in review: there is a new screening list.')).toBeVisible();
  await page.getByRole('button', { name: 'Submit again' }).click();
  await page.getByRole('button', { name: 'Yes, submit it' }).click();
  await expect(page.getByText('The file was submitted.')).toBeFocused();
});

test('a guest reads the numbers, the file without news and its history', async ({ page }) => {
  await signInAs(page, 'Guest', '/reviews');
  await expect(numbers(page)).toContainText('1 approved file has new hits and needs a review.');
  await expect(compareButton(page)).toHaveCount(0);
  await check(page);

  await page.locator(`a[href="/customer-files/${withoutNews}"]`).click();
  await expect(page.getByText(/screening list version 2: no new hits since the approval\./)).toBeVisible();
  await expect(page.getByText(/^Compared with a new list/)).toBeVisible();
  await expect(page.getByText(/^New status: Approved/)).toHaveCount(1);
  await expect(page.getByRole('button', { name: 'Start the review' })).toHaveCount(0);
  await check(page);
});

test('another analyst works the case, and the reviewer decides', async ({ page, request }) => {
  await signInAs(page, 'Second analyst', `/customer-files/${withNewEntry}`);
  await page.locator('a[href^="/cases/"]').first().click();
  await start(page);
  await find(page, 'Another person', 'Different date of birth');
  await page.getByRole('button', { name: 'Finish the case' }).click();
  await page.getByRole('button', { name: 'Yes, dismiss it' }).click();
  await expect(page.getByText('The case was dismissed.')).toBeFocused();

  // Whoever started the review is refused.
  const refused = await request.post(`/api/v1/customer-files/${withNewEntry}/decisions`, {
    headers: await headersOf(request, 'analyst'),
    data: { version: 5, kind: 'Approve' },
  });
  expect(refused.status()).toBe(403);
  await signInAs(page, 'Reviewer', `/customer-files/${withNewEntry}`);
  await page.getByRole('radio', { name: 'Approve' }).check();
  await page.getByRole('button', { name: 'Decide' }).click();
  await page.getByRole('button', { name: 'Yes, approve it' }).click();
  await expect(page.getByText('You approved the file.')).toBeFocused();
  await expect(page.getByRole('heading', { name: /^New hits/ })).toHaveCount(0);

  const check = await request.post('/api/v1/audit/check', { headers: await headersOf(request, 'admin') });
  expect(await check.json()).toMatchObject({ failureCount: 0, counts: { comparisons: 3, reviews: 1 } });
});
