import { expect, test, type APIRequestContext, type Page } from '@playwright/test';
import { check, find, signInAs, start } from '../app/support.ts';

// scripts/e2e.ps1 runs these after the other tests, on the same database, once it has run the seed command.

const entries = (page: Page) => page.getByRole('main').getByRole('listitem');
const tier = (page: Page) => page.getByText(/^(Simplified|Standard|Enhanced), \d+ points$/);

/** The newest Enhanced file with a strong hit, and the reference of that hit. */
async function findPlanted(request: APIRequestContext) {
  const { accessToken } = (await (await request.post('/dev/token', { data: { user: 'guest' } })).json()) as {
    accessToken: string;
  };
  const get = async (path: string): Promise<unknown> =>
    (
      await request.get(`/api/v1/customer-files${path}`, { headers: { Authorization: `Bearer ${accessToken}` } })
    ).json();
  const { items } = (await get('?tier=Enhanced')) as { items: { id: string }[] };
  for (const { id } of items) {
    const { run } = (await get(`/${id}/assessment`)) as { run: { hits: { reference: string; strength: string }[] } };
    const strong = run.hits.find((hit) => hit.strength === 'Strong');
    if (strong) {
      return { id, reference: strong.reference };
    }
  }
  throw new Error('No Enhanced file on the first page has a strong hit.');
}

async function filterBy(page: Page, label: string, value: string) {
  await page.getByLabel(label).selectOption(value);
  await page.getByRole('button', { name: 'Apply' }).click();
}

test('an analyst finds a planted file by its tier and submits a seeded draft; a guest reads the same', async ({
  page,
  request,
}) => {
  const planted = await findPlanted(request);
  await signInAs(page, 'Analyst', '/customer-files');
  await filterBy(page, 'Tier', 'Enhanced');
  await expect(page.getByText(/^50 of \d+ files shown\.$/)).toBeVisible();
  await expect(entries(page)).toHaveCount(50);
  await expect(entries(page).filter({ hasText: 'Enhanced tier' })).toHaveCount(50);
  await check(page);
  await page.locator(`a[href="/customer-files/${planted.id}"]`).click();
  const hit = page.getByRole('listitem').filter({ hasText: planted.reference });
  await expect(hit).toContainText('Strong hit');
  await expect(tier(page)).toHaveText(/^Enhanced/);

  // Back keeps the filter.
  await page.goBack();
  await expect(page).toHaveURL('/customer-files?tier=Enhanced');
  await expect(entries(page)).toHaveCount(50);
  await page.getByRole('button', { name: 'Show more' }).click();
  await expect(page.getByText(/ more files? shown\.$/)).toBeVisible();
  await expect(entries(page).filter({ hasNotText: 'Enhanced tier' })).toHaveCount(0);

  await page.getByRole('button', { name: 'Clear' }).click();
  await expect(page).toHaveURL('/customer-files');
  await expect(page.getByLabel('Tier')).toHaveValue('');
  await filterBy(page, 'Status', 'Draft');
  // The newest files are the seeded ones.
  await expect(page).toHaveURL('/customer-files?status=Draft');
  // First the list before goes away, then the drafts arrive.
  await expect(entries(page).filter({ hasNotText: 'Draft' })).toHaveCount(0);
  // The seed command leaves 20 drafts. How many others there are depends on the tests before these.
  await expect(entries(page).filter({ hasText: 'Draft' }).nth(19)).toBeVisible();
  await entries(page).getByRole('link').first().click();
  await page.getByRole('button', { name: 'Submit' }).click();
  await page.getByRole('button', { name: 'Yes, submit it' }).click();
  await expect(page.getByText('The file was submitted.')).toBeFocused();
  const result = (await tier(page).textContent()) ?? '';
  const draft = new URL(page.url()).pathname;

  await signInAs(page, 'Guest', draft);
  await expect(tier(page)).toHaveText(result);
  await expect(page.getByRole('button', { name: 'Submit' })).toHaveCount(0);
  await signInAs(page, 'Guest', '/customer-files?tier=Enhanced');
  await page.locator(`a[href="/customer-files/${planted.id}"]`).click();
  await expect(hit).toContainText('Strong hit');
});

/** What the owner looks for in the demo data. */
for (const { path, chosen, text } of [
  { path: '/customer-files', chosen: { Status: 'Submitted', Tier: 'Enhanced' }, text: 'Enhanced tier' },
  { path: '/customer-files', chosen: { Status: 'Draft' }, text: 'Draft' },
  { path: '/cases', chosen: { Tier: 'Standard', Hits: 'Only weak hits' }, text: 'weak hit' },
  { path: '/cases', chosen: { Tier: 'Enhanced', Hits: 'Strong hit' }, text: 'strong hit' },
  { path: '/cases', chosen: { Tier: 'Enhanced', Hits: 'No hits' }, text: 'Enhanced tier' },
  { path: '/decisions', chosen: { Tier: 'Simplified', Case: 'No case' }, text: 'No case' },
]) {
  test(`${path} with ${JSON.stringify(chosen)} has only what was asked for`, async ({ page }) => {
    await signInAs(page, 'Guest', path);
    for (const [label, option] of Object.entries(chosen)) {
      await page.getByLabel(label).selectOption(option);
    }
    await page.getByRole('button', { name: 'Apply' }).click();

    await expect(page.getByRole('button', { name: 'Clear' })).toBeVisible();
    await expect(page.getByText(/^\d+ (of \d+ )?(files?|cases?) shown\.$/)).toBeVisible();
    await expect(entries(page).first()).toContainText(text);
    await expect(entries(page).filter({ hasNotText: text })).toHaveCount(0);
  });
}

/** The exit gate of Phase 3. */
test('an analyst finishes the case of an Enhanced file and is refused; a reviewer approves it; the check is clean', async ({
  page,
  request,
}) => {
  const { id } = await findPlanted(request);
  const file = `/customer-files/${id}`;
  await signInAs(page, 'Analyst', file);
  await page.getByRole('link', { name: 'Open the case page' }).click();
  await start(page);
  await find(page, 'Unclear');
  await page.getByRole('button', { name: 'Finish the case' }).click();
  await page.getByRole('button', { name: 'Yes, send it to a reviewer' }).click();
  await expect(page.getByText('The case was sent to a reviewer.')).toBeFocused();
  await page.getByRole('link', { name: 'Customer file', exact: true }).click();
  await expect(page.getByText(/You worked on a case of this file/)).toBeVisible();
  await expect(page.getByRole('form', { name: 'Decision' })).toHaveCount(0);

  await signInAs(page, 'Reviewer', file);
  await page.getByRole('radio', { name: 'Approve' }).check();
  await page.getByRole('checkbox', { name: /^I state that/ }).check();
  await page.getByRole('button', { name: 'Decide' }).click();
  await page.getByRole('button', { name: 'Yes, approve it' }).click();
  await expect(page.getByText('You approved the file.')).toBeFocused();
  const history = page.locator('section').filter({ has: page.getByRole('heading', { name: 'History' }) });
  await expect(history.getByRole('listitem')).toContainText([
    'Created by somebody else (Analyst)',
    'Submitted by somebody else (Analyst)',
    'Case opened by somebody else (Analyst)',
    'Case started by somebody else (Analyst)',
    'Case finished by somebody else (Analyst)',
    'Approved by you (Reviewer)',
  ]);
  await check(page);

  await signInAs(page, 'Admin', '/audit');
  await page.getByRole('button', { name: 'Run the check' }).click();
  await expect(page.getByText('Everything matches.')).toBeVisible();
  await check(page);
});
