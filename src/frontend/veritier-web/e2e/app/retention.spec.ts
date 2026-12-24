import { expect, test } from '@playwright/test';
import { check, findInList, headersOf, secondAnalyst, signInAs } from './support.ts';

test('an analyst ends a relationship, and the closed file says from when it can be erased', async ({
  page,
  request,
}) => {
  const fileId = await (await secondAnalyst(request)).create();
  const path = `/api/v1/customer-files/${fileId}`;
  for (const [user, what, data] of [
    ['analyst2', 'submission', { version: 1 }],
    ['reviewer', 'decisions', { version: 2, kind: 'Approve' }],
  ] as const) {
    const response = await request.post(`${path}/${what}`, { headers: await headersOf(request, user), data });
    expect(response.status()).toBe(200);
  }

  await signInAs(page, 'Analyst', `/customer-files/${fileId}`);
  const end = page.getByRole('button', { name: 'End the relationship' });
  await end.click();
  await expect(page.getByText('Choose a reason first.')).toBeVisible();
  await check(page);
  await page.getByLabel('Reason for ending the relationship').selectOption('The customer never answered');
  await end.click();
  const question = page.getByRole('group', { name: 'End the relationship with this customer?' });
  await expect(question).toBeFocused();
  await expect(question).toContainText('This is final');
  await check(page);
  await question.getByRole('button', { name: 'Yes, end it' }).click();

  await expect(page.getByText('You ended the relationship with this customer.')).toBeFocused();
  await expect(page.getByText(/^The data of this customer can be erased from/)).toBeVisible();
  await expect(page.getByText('This file is closed. This is final.')).toBeVisible();
  await expect(page.getByText('Relationship ended')).toBeVisible();
  await expect(end).toHaveCount(0);
  await check(page);

  // A guest finds it by its state.
  await signInAs(page, 'Guest', '/customer-files?status=Closed');
  await (await findInList(page, fileId)).click();
  await expect(page.getByText(/ended\. The customer never answered\.$/)).toBeVisible();
  await expect(page.getByRole('main').getByRole('button', { name: /relationship|Erase/ })).toHaveCount(0);
  await check(page);
});

test('the end of a relationship during a review says that the review ends too', async ({ page, request }) => {
  const fileId = await (await secondAnalyst(request)).create();
  for (const [user, what, data] of [
    ['analyst2', 'submission', { version: 1 }],
    ['reviewer', 'decisions', { version: 2, kind: 'Approve' }],
    ['analyst2', 'reviews', { version: 3, reason: 'RequestedEarly' }],
  ] as const) {
    const headers = await headersOf(request, user);
    const response = await request.post(`/api/v1/customer-files/${fileId}/${what}`, { headers, data });
    expect(response.status()).toBe(200);
  }

  await signInAs(page, 'Analyst', `/customer-files/${fileId}`);
  await page.getByLabel('Reason for ending the relationship').selectOption('We ended it');
  await page.getByRole('button', { name: 'End the relationship' }).click();
  const question = page.getByRole('group', { name: 'End the relationship with this customer?' });
  await expect(question).toContainText('This file is in review. The review ends without a decision.');
  await check(page);
  await question.getByRole('button', { name: 'Yes, end it' }).click();
  await expect(page.getByText('This file is closed. This is final.')).toBeVisible();
});

test('an admin erases a draft because the customer asked for it', async ({ page, request }) => {
  const analyst = await secondAnalyst(request);
  const fileId = await analyst.create({ givenName: 'Vorinelda', familyName: 'Quaxmire' });
  await signInAs(page, 'Admin', `/customer-files/${fileId}`);
  await check(page);
  await page.getByRole('button', { name: 'Erase at the customer’s request' }).click();
  const question = page.getByRole('group', { name: 'Erase the data of this customer?' });
  await expect(question).toBeFocused();
  await expect(question).toContainText('Nothing brings it back.');
  await check(page);
  await question.getByRole('button', { name: 'Yes, erase it' }).click();

  await expect(page.getByText('You erased the data of this customer.')).toBeFocused();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText(`Erased file ${fileId.slice(0, 13)}`);
  await expect(page.getByText(/The customer asked for it while the file was a draft\./)).toBeVisible();
  await expect(page.getByText('Data erased')).toBeVisible();
  await expect(page.getByText('Vorinelda')).toHaveCount(0);
  await check(page);

  await signInAs(page, 'Guest', '/customer-files?status=Erased');
  const link = await findInList(page, fileId);
  await expect(link).toHaveText(`Erased file ${fileId.slice(0, 13)}`);
  await check(page);
  await link.click();
  await expect(page.getByText('This file was erased.')).toBeVisible();
  await check(page);
});

test('the privacy notice explains it to everybody', async ({ page }) => {
  await page.goto('/privacy');
  await expect(page.getByRole('heading', { name: 'How long customer data is kept' })).toBeVisible();
  await check(page);
});
