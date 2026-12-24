import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import { check, findInList, headersOf, secondAnalyst, signInAs } from './support.ts';

/** Prepared by the second analyst and approved by the reviewer. It has no case. */
async function approved(request: APIRequestContext) {
  const fileId = await (await secondAnalyst(request)).create();
  const path = `/api/v1/customer-files/${fileId}`;
  const send = async (user: string, what: string, data: object) => {
    const response = await request.post(`${path}/${what}`, { headers: await headersOf(request, user), data });
    expect(response.status()).toBe(200);
  };
  await send('analyst2', 'submission', { version: 1 });
  await send('reviewer', 'decisions', { version: 2, kind: 'Approve' });
  return { fileId, send };
}

const start = (page: Page) => page.getByRole('button', { name: 'Start the review' });
const queueLink = (page: Page, fileId: string) => page.locator(`a[href="/customer-files/${fileId}"]`);

test('an early review goes from the queue to a new approval by another person', async ({ page, request }) => {
  const { fileId } = await approved(request);
  await signInAs(page, 'Reviewer', '/reviews');
  await page.getByLabel('Status').selectOption('Later');
  await page.getByLabel('Order').selectOption('Latest first');
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(page).toHaveURL('/reviews?status=Later&order=NewestFirst');
  await expect(page.getByText(/^No review is due\. The next one is due on/)).toBeVisible();
  await check(page);
  await (await findInList(page, fileId)).click();

  // The rows of the queue have a date too.
  await expect(page.getByRole('heading', { name: 'Next review' })).toBeVisible();
  await expect(page.getByText(/^Due on/)).toBeVisible();
  await check(page);
  await page.getByLabel('Reason for a review before its date').selectOption('The review was asked for early');
  await start(page).click();
  const question = page.getByRole('group', { name: 'Start this review?' });
  await expect(question).toBeFocused();
  await expect(question).toContainText('Whoever starts a review cannot decide on this file later.');
  await expect(question).toContainText('another reviewer has to decide.');
  await check(page);
  await question.getByRole('button', { name: 'Yes, start it' }).click();

  await expect(page.getByText(/^You started the review/)).toBeFocused();
  await expect(page.getByText('This file is in review: the review was asked for early.')).toBeVisible();
  await expect(page.getByText(/^Review started/)).toBeVisible();
  await check(page);
  await page.getByRole('link', { name: 'Reviews', exact: true }).click();
  await page.getByLabel('Status').selectOption('In review');
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(await findInList(page, fileId)).toBeVisible();
  await expect(page.getByText(/^In review since/).first()).toBeVisible();
  await check(page);

  // The second analyst submits it without a change. It leaves the queue for the decisions.
  await signInAs(page, 'Second analyst', `/customer-files/${fileId}`);
  await expect(page.getByText(/by somebody else\. The date of the review was/)).toBeVisible();
  await page.getByRole('button', { name: 'Submit again' }).click();
  await page.getByRole('button', { name: 'Yes, submit it' }).click();
  await expect(page.getByText('The file was submitted.')).toBeFocused();
  await page.getByRole('link', { name: 'Reviews', exact: true }).click();
  await expect(page.getByText(/files? shown\.|There are no approved files/)).toBeVisible();
  await expect(queueLink(page, fileId)).toHaveCount(0);

  // Whoever started the review is refused, in the page and by the api.
  await signInAs(page, 'Reviewer', `/customer-files/${fileId}`);
  await expect(page.getByText(/or started a review of it, so somebody else has to decide\./)).toBeVisible();
  await expect(page.getByRole('form', { name: 'Decision' })).toHaveCount(0);
  const refused = await request.post(`/api/v1/customer-files/${fileId}/decisions`, {
    headers: await headersOf(request, 'reviewer'),
    data: { version: 5, kind: 'Approve' },
  });
  expect(refused.status()).toBe(403);
  expect(await refused.json()).toMatchObject({ code: 'prepared_by_you' });

  await signInAs(page, 'Analyst', `/customer-files/${fileId}`);
  await page.getByRole('radio', { name: 'Approve' }).check();
  await page.getByRole('button', { name: 'Decide' }).click();
  await page.getByRole('button', { name: 'Yes, approve it' }).click();
  await expect(page.getByText('You approved the file.')).toBeFocused();
  await expect(start(page)).toBeVisible();
  await check(page);
});

test('a guest reads the queue, the date and a review, and starts none', async ({ page, request }) => {
  const { fileId, send } = await approved(request);
  await signInAs(page, 'Guest', `/customer-files/${fileId}`);
  await expect(page.getByText(/^Due on/)).toBeVisible();
  await expect(page.getByText(/An analyst or a reviewer starts the review\.$/)).toBeVisible();
  await expect(start(page)).toHaveCount(0);
  await check(page);

  await send('analyst', 'reviews', { version: 3, reason: 'CircumstancesChanged' });
  await signInAs(page, 'Guest', '/reviews?status=InReview');
  await (await findInList(page, fileId)).click();
  await expect(page.getByText('This file is in review: the circumstances of the customer changed.')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Edit' })).toHaveCount(0);
  await check(page);
});
