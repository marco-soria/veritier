import { expect, test, type APIRequestContext, type Locator, type Page } from '@playwright/test';
import {
  check,
  findInList,
  finishCase,
  headersOf,
  newDocumentNumber,
  secondAnalyst,
  signInAs,
  type syntheticFile,
} from './support.ts';

/** The second name of PEP-0004, and SAN-0002 with its own values. The names are invented. */
const weak = { givenName: 'Quiladran', familyName: 'Wexustra-Besomiro' };
const sanctions = { givenName: 'Quilovidran', familyName: 'Tarvulund', dateOfBirth: '1971-11-02', nationality: 'CL' };

/** Prepared by the second analyst, and worked by the first one. */
async function finished(
  request: APIRequestContext,
  change: Partial<ReturnType<typeof syntheticFile>>,
  finding: string,
) {
  const file = await (await secondAnalyst(request)).submit({ ...change, documentNumber: newDocumentNumber() });
  await finishCase(request, file.caseId, finding);
  return file;
}

const decision = (page: Page) => page.getByRole('form', { name: 'Decision' });

async function decide(page: Page, kind: string, reason?: string) {
  await decision(page).getByRole('radio', { name: kind }).check();
  if (reason) {
    await decision(page).getByRole('combobox').selectOption(reason);
  }
  await decision(page).getByRole('button', { name: 'Decide' }).click();
  await expect(page.getByRole('group', { name: `${kind}?` })).toBeFocused();
  await check(page);
}

const confirm = (page: Page, name: string) => page.getByRole('button', { name }).click();

test('a reviewer approves an Enhanced file from the queue', async ({ page, request }) => {
  const { fileId } = await finished(request, { isPoliticallyExposed: true }, 'Unclear');
  await signInAs(page, 'Reviewer', '/decisions');
  await page.getByLabel('Tier').selectOption('Enhanced');
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(page).toHaveURL('/decisions?tier=Enhanced');
  await check(page);
  await (await findInList(page, fileId)).click();

  await decide(page, 'Approve');
  await expect(page.getByText(/Its next review is on/)).toBeVisible();
  await confirm(page, 'Yes, approve it');

  await expect(page.getByText('You approved the file.')).toBeFocused();
  await expect(page.getByText(/^Approved\. The next review is on/)).toBeVisible();
  await expect(decision(page)).toHaveCount(0);
  await check(page);
  await page.getByRole('link', { name: 'Decisions' }).click();
  await expect(page.getByText(/oldest submission first|No file waits/)).toBeVisible();
  await expect(page.locator(`a[href="/customer-files/${fileId}"]`)).toHaveCount(0);
});

test('whoever prepared the file or worked on its case is refused, in the page and by the api', async ({
  page,
  request,
}) => {
  const { fileId } = await finished(request, weak, 'FalsePositive');
  for (const [identity, user, code, why] of [
    ['Second analyst', 'analyst2', 'prepared_by_you', /You created, edited or submitted this file/],
    ['Analyst', 'analyst', 'worked_by_you', /You worked on a case of this file/],
  ] as const) {
    await signInAs(page, identity, `/customer-files/${fileId}`);
    await expect(page.getByText(why)).toBeVisible();
    await expect(decision(page)).toHaveCount(0);
    await check(page);

    const answer = await request.post(`/api/v1/customer-files/${fileId}/decisions`, {
      headers: await headersOf(request, user),
      data: { version: 2, kind: 'Approve' },
    });
    expect(answer.status()).toBe(403);
    expect(await answer.json()).toMatchObject({ code });
  }
});

test('a confirmed sanctions match can only be rejected', async ({ page, request }) => {
  const { fileId } = await finished(request, sanctions, 'ConfirmedMatch');
  await signInAs(page, 'Reviewer', `/customer-files/${fileId}`);
  await expect(page.getByText(/the file can only be rejected/)).toBeVisible();
  await expect(decision(page).getByRole('radio')).toHaveCount(1);

  await decide(page, 'Reject', 'Confirmed match on a sanctions list');
  await confirm(page, 'Yes, reject it');

  await expect(page.getByText('You rejected the file.')).toBeFocused();
  await expect(page.getByRole('link', { name: 'Edit' })).toHaveCount(0);
  await check(page);
});

test('a file goes back, is corrected, submitted again and approved', async ({ page, request }) => {
  const { fileId, caseId } = await finished(request, weak, 'Unclear');
  await signInAs(page, 'Reviewer', `/customer-files/${fileId}`);
  await decide(page, 'Request information', 'Identity details');
  await confirm(page, 'Yes, send it back');
  await expect(page.getByText('You sent the file back to be corrected.')).toBeFocused();
  const message = page.getByText('More information was requested: identity details.');
  await expect(message).toBeVisible();
  const top = async (target: Locator) => (await target.boundingBox())?.y ?? NaN;
  expect(await top(message)).toBeLessThan(await top(page.getByRole('link', { name: 'Edit' })));
  await check(page);

  // The second analyst corrects it. The names stay, so there is a second case.
  await signInAs(page, 'Second analyst', `/customer-files/${fileId}`);
  await page.getByRole('link', { name: 'Edit' }).click();
  await page.getByLabel('Date of birth').fill('1991-02-03');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByText('The file was saved.')).toBeVisible();
  await page.getByRole('button', { name: 'Submit again' }).click();
  await page.getByRole('button', { name: 'Yes, submit it' }).click();
  await expect(page.getByText('The file was submitted.')).toBeFocused();
  const second = page.getByRole('link', { name: 'Open the case page' });
  await expect(second).toBeVisible();
  const address = await second.getAttribute('href');
  expect(address).not.toBe(`/cases/${caseId}`);

  // The first case keeps its results, without the values that are different now.
  await signInAs(page, 'Reviewer', `/cases/${caseId}`);
  await expect(page.getByText('This case belongs to an earlier submission of the file.')).toBeVisible();
  await expect(page.getByRole('columnheader', { name: 'Customer' })).toHaveCount(0);
  await expect(page.getByText(/199[01]/)).toHaveCount(0);
  await check(page);

  await finishCase(request, address?.split('/').at(-1) ?? '', 'Unclear');
  await signInAs(page, 'Reviewer', `/customer-files/${fileId}`);
  await decision(page).getByRole('radio', { name: 'Approve' }).check();
  await expect(page.getByText('What the case found')).toBeVisible();
  await page
    .getByRole('checkbox', { name: 'I state that PEP-0004 and PEP-0067, marked as unclear, are other people.' })
    .check();
  await decide(page, 'Approve');
  await confirm(page, 'Yes, approve it');
  await expect(page.getByText('You approved the file.')).toBeFocused();
  await expect(page.getByText(/^With the statement/)).toBeVisible();
  await expect(page.getByText(/by you$/)).toHaveCount(2);
});

test('a guest reads why there is no decision yet', async ({ page, request }) => {
  const { fileId } = await finished(request, weak, 'FalsePositive');
  await signInAs(page, 'Guest', `/customer-files/${fileId}`);

  await expect(page.getByText(/Your account can only read/)).toBeVisible();
  await expect(page.getByText(/^PEP-0004, politically exposed person: Another person/)).toBeVisible();
  await expect(decision(page)).toHaveCount(0);
  await check(page);
});
