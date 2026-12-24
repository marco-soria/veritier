import { expect, test, type Page } from '@playwright/test';
import { check, finishCase, headersOf, newDocumentNumber, secondAnalyst, signInAs, tabTo } from './support.ts';

/** Letters that no other test and no other run in this database has: only letters can be in a name. */
const unique = () => Array.from({ length: 10 }, () => 'bcdfghjklm'[Math.floor(Math.random() * 10)]).join('');

/** The second name of PEP-0004, which is a weak hit. Invented. */
const weak = { givenName: 'Quiladran', familyName: 'Wexustra-Besomiro' };

const shown = (page: Page) => page.getByText(/^\d+ (of \d+ )?(files?|cases?) shown\.$/);
const apply = (page: Page) => page.getByRole('button', { name: 'Apply' }).click();

test('a part of the name without its accent finds a customer, and Back finds the list as it was', async ({
  page,
  request,
}) => {
  const letters = unique();
  const id = await (await secondAnalyst(request)).create({ givenName: `Ñandú${letters}`, familyName: 'Órbexil-Zyx' });
  const addresses: string[] = [];
  page.on('request', (sent) => addresses.push(sent.url()));
  await signInAs(page, 'Guest', '/customer-files');
  await expect(shown(page)).toBeVisible();

  await tabTo(page.getByLabel('Name'));
  await page.keyboard.type(`zyx nandu${letters}`);
  await page.keyboard.press('Enter');
  const link = page.locator(`a[href="/customer-files/${id}"]`);
  await expect(page.getByText('1 file shown.')).toBeVisible();
  await expect(link).toBeVisible();
  await check(page);

  await page.getByLabel('Status').selectOption('Draft');
  await apply(page);
  await expect(page).toHaveURL('/customer-files?status=Draft');
  await link.click();
  await expect(page.getByText('Personal details')).toBeVisible();
  await page.goBack();
  await expect(page.getByLabel('Name')).toHaveValue(`zyx nandu${letters}`);
  await expect(page.getByText('1 file shown.')).toBeVisible();
  expect(addresses.filter((address) => address.toLowerCase().includes(letters))).toEqual([]);

  await page.getByLabel('Name').fill(`${letters} zyx`);
  await apply(page);
  // Not the start of a word.
  await expect(page.getByText(`No files match the name “${letters} zyx” and the status “Draft”.`)).toBeVisible();
  await expect(page).toHaveTitle('Customer files · VeriTier');
  await check(page);
  await page.getByLabel('Name').fill('z');
  await apply(page);
  await expect(page.getByText('Type at least 2 letters of the name.')).toBeVisible();
  await check(page);

  // The development sign-in does not survive a reload, and neither does the name. The filter does.
  await page.reload();
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('button', { name: 'Guest', exact: true }).click();
  await expect(page.getByLabel('Status')).toHaveValue('Draft');
  await expect(page.getByLabel('Name')).toHaveValue('');
});

test('two filters find an open case with only weak hits', async ({ page, request }) => {
  const { caseId } = await (await secondAnalyst(request)).submit({ ...weak, documentNumber: newDocumentNumber() });
  await signInAs(page, 'Reviewer', '/cases');
  await page.getByLabel('Tier').selectOption('Standard');
  await page.getByLabel('Hits').selectOption('Only weak hits');
  await page.getByLabel('Order').selectOption('Newest first');
  await page.getByLabel('Name').fill('besomiro');
  await apply(page);

  await expect(page).toHaveURL('/cases?tier=Standard&hits=OnlyWeak&order=NewestFirst');
  await expect(page.locator(`a[href="/cases/${caseId}"]`)).toBeVisible();
  const rows = page.getByRole('main').getByRole('listitem');
  await expect(rows.filter({ hasNotText: 'weak hit' })).toHaveCount(0);
  await expect(rows.filter({ hasNotText: 'Standard tier' })).toHaveCount(0);
  await check(page);
});

test('an approved file is in "Decisions"', async ({ page, request }) => {
  const letters = unique();
  const { fileId, caseId } = await (
    await secondAnalyst(request)
  ).submit({ givenName: `Zyx${letters}`, isPoliticallyExposed: true, documentNumber: newDocumentNumber() });
  await finishCase(request, caseId, 'Unclear');
  const decided = await request.post(`/api/v1/customer-files/${fileId}/decisions`, {
    headers: await headersOf(request, 'reviewer'),
    data: { version: 2, kind: 'Approve' },
  });
  expect(decided.status()).toBe(200);

  await signInAs(page, 'Reviewer', '/decisions');
  await page.getByLabel('Name').fill(`zyx${letters}`);
  await apply(page);
  await expect(page.getByText(/^No files match the name/)).toBeVisible();
  await page.getByLabel('Status').selectOption('Approved');
  await apply(page);

  await expect(page).toHaveURL('/decisions?state=Approved');
  await expect(page.getByText('1 file shown.')).toBeVisible();
  await expect(page.getByLabel('Case')).toHaveCount(0);
  await expect(page.getByRole('main').getByRole('listitem')).toContainText(/Approved.*Next review on.*by you/);
  await check(page);
});

test('on a small screen the filters are closed, still count, and leave the results in sight', async ({
  page,
  request,
}) => {
  const letters = unique();
  const id = await (await secondAnalyst(request)).create({ givenName: `Zyx${letters}` });
  await page.setViewportSize({ width: 375, height: 812 });
  await signInAs(page, 'Analyst', '/customer-files');
  const first = page.getByRole('main').getByRole('listitem').first();
  await expect(first).toBeInViewport();
  const status = page.getByLabel('Status');
  await expect(status).toBeHidden();

  await page.getByText('Filters and order', { exact: true }).click();
  await status.selectOption('Draft');
  await page.getByLabel('Order').selectOption('Oldest first');
  await check(page);
  await apply(page);
  await expect(page).toHaveURL('/customer-files?status=Draft&order=OldestFirst');
  await expect(page.getByText('Filters and order (2 active)')).toBeVisible();
  await expect(status).toBeHidden();
  await expect(first).toBeInViewport();

  await page.getByLabel('Name').fill(`zyx${letters}`);
  await page.keyboard.press('Enter');
  await expect(page.locator(`a[href="/customer-files/${id}"]`)).toBeInViewport();
  await expect(page).toHaveURL('/customer-files?status=Draft&order=OldestFirst');
  await expect(page.getByRole('button', { name: 'Apply' })).toBeFocused();
  await check(page);

  // A wide screen has everything open, also after the window grows.
  await page.setViewportSize({ width: 1280, height: 720 });
  await expect(status).toBeVisible();
  await expect(page.getByText(/^Filters and order/)).toBeHidden();
});
