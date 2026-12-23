import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import { check, newDocumentNumber, secondAnalyst, signInAs, tabTo, type syntheticFile } from './support.ts';

/** PEP-0033 of the edition with its own values, and the second name of PEP-0004, which has no nationality. */
const strong = { givenName: 'Velumeplo', familyName: 'Oskustra', dateOfBirth: '1964-05-28', nationality: 'PE' };
const weak = { givenName: 'Quiladran', familyName: 'Wexustra-Besomiro' };

/** screeningLists.spec.ts publishes the list, and its first test needs a database without one. */
test.beforeEach(async ({ request }) => {
  const analyst = await secondAnalyst(request);
  await expect.poll(() => analyst.countLists(), { timeout: 25_000 }).toBe(1);
});

/** Submitted by the second analyst. */
const submitted = async (request: APIRequestContext, change: Partial<ReturnType<typeof syntheticFile>>) =>
  (await secondAnalyst(request)).submit({ ...change, documentNumber: newDocumentNumber() });

const hits = (page: Page) => page.getByRole('radiogroup');

async function start(page: Page) {
  await page.getByRole('button', { name: 'Start the case' }).click();
  const question = page.getByRole('group', { name: 'Start this case?' });
  await expect(question).toBeFocused();
  await expect(question).toContainText('Whoever works on a case cannot decide on it later.');
  await question.getByRole('button', { name: 'Yes, start it' }).click();
  await expect(page.getByText(/^You started the case/)).toBeFocused();
}

/** The same answer for every hit. */
async function find(page: Page, finding: string, reason?: string) {
  await expect(hits(page).first()).toBeVisible();
  for (const hit of await hits(page).all()) {
    await hit.getByRole('radio', { name: finding }).check();
  }
  if (reason) {
    for (const select of await page.getByRole('combobox').all()) {
      await select.selectOption(reason);
    }
  }
}

async function finish(page: Page, confirm: string) {
  await page.getByRole('button', { name: 'Finish the case' }).click();
  await expect(page.getByRole('group', { name: 'Finish this case?' })).toBeFocused();
  await expect(page.getByText(/This cannot be undone/)).toBeVisible();
  await check(page);
  await page.getByRole('button', { name: confirm }).click();
}

test('a weak hit goes from the queue to dismissed', async ({ page, request }) => {
  const { caseId } = await submitted(request, weak);
  await signInAs(page, 'Analyst', '/cases');
  await expect(page.getByLabel('Status')).toHaveValue('Open');
  const row = page.getByRole('listitem').filter({ has: page.locator(`a[href="/cases/${caseId}"]`) });
  await expect(row).toContainText('weak hit');
  await expect(row).toContainText('Standard tier');
  await check(page);
  await row.getByRole('link').click();
  await expect(page).toHaveTitle('Case · VeriTier');
  await expect(page.getByText('Not on the list').first()).toBeVisible();
  await check(page);

  await start(page);
  await find(page, 'Another person', 'Different date of birth');
  await check(page);
  await finish(page, 'Yes, dismiss it');

  await expect(page.getByText('The case was dismissed.')).toBeFocused();
  await expect(page.getByText(/because of a different date of birth/).first()).toBeVisible();
  await expect(page.getByRole('button', { name: /the case/ })).toHaveCount(0);
  await check(page);

  // The queue of open cases does not have it any more.
  await page.getByRole('link', { name: 'All cases' }).click();
  await expect(page.getByText(/shown, the oldest first|There are no cases/)).toBeVisible();
  await expect(page.locator(`a[href="/cases/${caseId}"]`)).toHaveCount(0);
  await page.getByLabel('Status').selectOption('Dismissed');
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(page).toHaveURL('/cases?status=Dismissed');
  await expect(page.locator(`a[href="/cases/${caseId}"]`)).toBeVisible();
});

test('a strong hit goes to a reviewer, and the file shows the state', async ({ page, request }) => {
  const { fileId } = await submitted(request, strong);
  await signInAs(page, 'Reviewer', `/customer-files/${fileId}`);
  await expect(page.getByRole('heading', { name: 'Review case' })).toBeVisible();
  await page.getByRole('link', { name: 'Open the case page' }).click();
  await start(page);
  await find(page, 'The same person');
  await finish(page, 'Yes, send it to a reviewer');
  await expect(page.getByText('The case was sent to a reviewer.')).toBeFocused();

  await page.getByRole('link', { name: 'Customer file', exact: true }).click();
  const state = page.locator('p').filter({ has: page.getByRole('link', { name: 'Open the case page' }) });
  await expect(state).toContainText('Sent to a reviewer.');
  await check(page);
});

test('an Enhanced file without hits is worked with the keyboard', async ({ page, request }) => {
  const { caseId } = await submitted(request, { isPoliticallyExposed: true });
  await signInAs(page, 'Analyst', `/cases/${caseId}`);
  await expect(page.getByText(/^No hits\. The case exists because the tier is Enhanced/)).toBeVisible();
  await check(page);

  for (const name of ['Start the case', 'Yes, start it', 'Finish the case', 'Yes, send it to a reviewer']) {
    await tabTo(page.getByRole('button', { name }));
    await page.keyboard.press('Enter');
  }
  await expect(page.getByText('The case was sent to a reviewer.')).toBeFocused();
});

test('a guest sees the case and no action', async ({ page, request }) => {
  const { caseId } = await submitted(request, weak);
  await signInAs(page, 'Guest', `/cases/${caseId}`);

  await expect(page.getByRole('table', { name: 'The customer and PEP-0004' })).toBeVisible();
  await expect(page.getByRole('table', { name: 'Points by factor' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Start the case' })).toHaveCount(0);
  await expect(hits(page)).toHaveCount(0);
  await check(page);
});
