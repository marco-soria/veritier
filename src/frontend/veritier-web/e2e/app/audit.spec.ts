import { expect, test, type Page } from '@playwright/test';
import { check, finishCase, newDocumentNumber, secondAnalyst, signInAs, tabTo } from './support.ts';

// All the checks are in this file, whose tests run one after the other: the api runs one check at a time. The tests of the
// other files write while it runs.

/** The second name of PEP-0004. The name is invented. */
const weak = { givenName: 'Quiladran', familyName: 'Wexustra-Besomiro' };

const history = (page: Page) => page.locator('section').filter({ has: page.getByRole('heading', { name: 'History' }) });
const matches = (page: Page) => page.getByText('Everything matches.');

for (const [identity, submittedBy, finishedBy] of [
  ['Guest', 'somebody else', 'somebody else'],
  ['Analyst', 'somebody else', 'you'],
  ['Second analyst', 'you', 'somebody else'],
  ['Reviewer', 'somebody else', 'somebody else'],
  ['Admin', 'somebody else', 'somebody else'],
] as const) {
  test(`${identity} reads the history of a file`, async ({ page, request }) => {
    const file = await (await secondAnalyst(request)).submit({ ...weak, documentNumber: newDocumentNumber() });
    await finishCase(request, file.caseId, 'FalsePositive');
    await signInAs(page, identity, `/customer-files/${file.fileId}`);

    await expect(history(page).getByRole('listitem')).toContainText([
      `Created by ${submittedBy} (Analyst)`,
      `Submitted by ${submittedBy} (Analyst)`,
      `Case opened by ${submittedBy} (Analyst)`,
      `Case started by ${finishedBy} (Analyst)`,
      `Case finished by ${finishedBy} (Analyst)`,
    ]);
    await expect(history(page)).toContainText('Risk policy version 1');
    await check(page);
    await history(page).getByRole('link', { name: 'Open the case' }).first().click();
    await expect(page).toHaveURL(`/cases/${file.caseId}`);
  });
}

test('only the admin has the audit page', async ({ page }) => {
  await signInAs(page, 'Reviewer', '/audit');
  await expect(page.getByText(/Only an admin can read the whole audit trail/)).toBeVisible();
  await expect(page.getByRole('link', { name: 'Audit' })).toHaveCount(0);
  await check(page);
});

test('the admin checks the trail, keeps the head and checks again after a change', async ({
  page,
  request,
  context,
}) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
  await signInAs(page, 'Admin');
  await page.getByRole('link', { name: 'Audit' }).click();
  await expect(page.getByText('The newest entry first.')).toBeVisible();
  await check(page);

  await page.getByRole('button', { name: 'Run the check' }).click();
  await expect(matches(page)).toBeVisible();
  await expect(page.getByText('No problems.')).toHaveCount(10);
  await check(page);
  await page.getByRole('button', { name: 'Copy the head' }).click();
  await expect(page.getByText('The head was copied.')).toBeVisible();
  const head = await page.evaluate(() => navigator.clipboard.readText());
  expect(head).toMatch(/^\d+ [0-9a-f]{64}$/);

  await (await secondAnalyst(request)).create();
  const field = page.getByRole('textbox', { name: 'Kept head' });
  await field.fill(head);
  // By keyboard.
  await tabTo(page.getByRole('button', { name: 'Check with the kept head' }));
  await page.keyboard.press('Enter');
  await expect(page.getByText('The kept head still matches.')).toBeVisible();
  await expect(matches(page)).toBeVisible();
  // The list was loaded again: it has the last entry that the check counted. Other files write many at the same time.
  const checked = await page.getByText(/^Checked .* entries,/).textContent();
  const last = /: (\d+) entries/.exec(checked ?? '')?.[1] ?? '';
  expect(Number(last)).toBeGreaterThan(Number.parseInt(head));
  await expect(page.getByText(`Entry ${last}:`, { exact: true })).toBeVisible();

  await field.fill(head.replace(/^\d+/, '9999999'));
  await field.press('Enter');
  await expect(page.getByText('The check found 1 problem.')).toBeVisible();
  await expect(page.getByText(/^The kept head does not match\. .*Entries were removed\.$/)).toBeVisible();
  await check(page);

  await field.fill('not a head');
  await field.press('Enter');
  await expect(page.getByText(/^This is not a head/)).toBeVisible();
  await expect(field).toHaveValue('not a head');
  await check(page);
});

test('problems of several groups are told in words', async ({ page }) => {
  const id = '01990000-0000-7000-8000-000000000001';
  // Nothing in the application can cause them. The integration tests tamper with the database.
  await page.route('**/api/v1/audit/check', (route) =>
    route.fulfill({
      json: {
        ranAt: '2026-12-23T12:00:00+00:00',
        counts: {
          entries: 15,
          files: 2,
          assessments: 3,
          cases: 2,
          decisions: 2,
          reviews: 0,
          comparisons: 0,
          closures: 0,
          erasures: 0,
        },
        groups: [
          { group: 'StoredValues', failures: 1, notChecked: 0 },
          { group: 'Chain', failures: 1, notChecked: 0 },
          { group: 'Cases', failures: 1, notChecked: 3 },
        ],
        failureCount: 3,
        failures: [
          { group: 'StoredValues', code: 'unreadable_value', sequence: null, subject: 'CustomerFile', subjectId: id },
          { group: 'Chain', code: 'entry_changed', sequence: 8, subject: 'ReviewCase', subjectId: id },
          { group: 'Cases', code: 'case_deleted', sequence: null, subject: 'ReviewCase', subjectId: id },
        ],
        head: { sequence: 15, hash: 'a'.repeat(64) },
      },
    }),
  );
  await signInAs(page, 'Admin', '/audit');
  await page.getByRole('button', { name: 'Run the check' }).click();

  await expect(page.getByText('The check found 3 problems.')).toBeVisible();
  await expect(page.getByText(/^1 problem\. 3 rows could not be checked/)).toBeVisible();
  await expect(page.getByText('Chain of entries, entry 8')).toBeVisible();
  // Neither the file that may not open nor the case that is gone has a link.
  await expect(page.getByText(`Id ${id}`)).toHaveCount(2);
  await expect(page.getByRole('button', { name: 'Copy the head' })).toHaveCount(0);
  await check(page);
});
