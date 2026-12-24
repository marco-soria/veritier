import { AxeBuilder } from '@axe-core/playwright';
import { expect, type APIRequestContext, type Locator, type Page } from '@playwright/test';

/** Opens the page signed out and signs in from there. A reload signs out: the development token is only in memory. */
export async function signInAs(page: Page, identity: string, path = '/access') {
  await page.goto(path);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('button', { name: identity, exact: true }).click();
  // The identity list is a list too: without this, a test could take it for the page's own.
  await expect(page.getByRole('button', { name: 'Sign out' })).toBeVisible();
}

export async function expectNoViolations(page: Page) {
  expect((await new AxeBuilder({ page }).analyze()).violations).toEqual([]);
}

/** Axe in both themes, and nothing scrolls sideways at 320 px. */
export async function check(page: Page) {
  const size = page.viewportSize();
  for (const colorScheme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme });
    await expectNoViolations(page);
  }
  await page.setViewportSize({ width: 320, height: 640 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320);
  if (size) {
    await page.setViewportSize(size);
  }
}

export async function tabTo(target: Locator) {
  await expect(target).toBeVisible();
  for (let presses = 0; presses < 40; presses++) {
    await target.page().keyboard.press('Tab');
    if (await target.evaluate((element) => element === document.activeElement)) {
      return;
    }
  }
  throw new Error('Tab never reached the control.');
}

/** The link of a file in the list. Other tests create files at the same time, so it can be on any page. */
export async function findInList(page: Page, id: string): Promise<Locator> {
  const link = page.locator(`a[href="/customer-files/${id}"]`);
  const showMore = page.getByRole('button', { name: 'Show more' });
  await expect(async () => {
    if (!(await link.isVisible())) {
      await showMore.click({ timeout: 1_000 });
    }
    await expect(link).toBeVisible({ timeout: 1_000 });
  }).toPass();
  return link;
}

/** Of an open case page. */
export const hits = (page: Page) => page.getByRole('radiogroup');

/** Starts the case of the open page. */
export async function start(page: Page) {
  await page.getByRole('button', { name: 'Start the case' }).click();
  const question = page.getByRole('group', { name: 'Start this case?' });
  await expect(question).toBeFocused();
  await expect(question).toContainText('Whoever works on a case cannot decide on it later.');
  await question.getByRole('button', { name: 'Yes, start it' }).click();
  await expect(page.getByText(/^You started the case/)).toBeFocused();
}

/** The same answer for every hit. */
export async function find(page: Page, finding: string, reason?: string) {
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

let numbers = 0;

/** Unique in the run's database, and obviously synthetic. */
export const newDocumentNumber = () => `ZZ${process.pid.toString()}X${(++numbers).toString().padStart(6, '0')}X`;

export const syntheticFile = () => ({
  givenName: 'Zyxwina',
  familyName: 'Testperson',
  dateOfBirth: '1990-02-03',
  nationality: 'PE',
  countryOfResidence: 'BR',
  documentType: 'Passport',
  documentIssuingCountry: 'PE',
  documentNumber: newDocumentNumber(),
  occupation: 'Retired',
  expectedMonthlyVolumeUsd: 'Under1000',
  sourceOfFunds: 'Pension',
  isPoliticallyExposed: false,
});

export async function headersOf(request: APIRequestContext, user: string) {
  const answer = await request.post('/dev/token', { data: { user } });
  const { accessToken } = (await answer.json()) as { accessToken: string };
  return { Authorization: `Bearer ${accessToken}` };
}

/** The first analyst starts the case and finishes it with the same finding for every hit. */
export async function finishCase(request: APIRequestContext, caseId: string, finding: string) {
  const headers = await headersOf(request, 'analyst');
  const path = `/api/v1/cases/${caseId}`;
  expect((await request.post(`${path}/start`, { headers, data: { version: 1 } })).status()).toBe(200);
  const { hits } = (await (await request.get(path, { headers })).json()) as { hits: { reference: string }[] };
  const findings = hits.map(({ reference }) => ({
    reference,
    finding,
    ...(finding === 'FalsePositive' && { reason: 'DifferentDateOfBirth' }),
  }));
  expect((await request.post(`${path}/findings`, { headers, data: { version: 2, findings } })).status()).toBe(200);
}

/** The second analyst, straight at the api. */
export async function secondAnalyst(request: APIRequestContext) {
  const headers = await headersOf(request, 'analyst2');

  const create = async (change: Partial<ReturnType<typeof syntheticFile>> = {}) => {
    const response = await request.post('/api/v1/customer-files', {
      headers,
      data: { ...syntheticFile(), ...change },
    });
    expect(response.status()).toBe(201);
    return ((await response.json()) as { id: string }).id;
  };

  return {
    create,
    /** A submitted file that has a case. */
    submit: async (change: Partial<ReturnType<typeof syntheticFile>>) => {
      const fileId = await create(change);
      const path = `/api/v1/customer-files/${fileId}`;
      const response = await request.post(`${path}/submission`, { headers, data: { version: 1 } });
      expect(response.status()).toBe(200);
      const { id } = (await (await request.get(`${path}/case`, { headers })).json()) as { id: string };
      return { fileId, caseId: id };
    },
    edit: async (id: string, change: object) => {
      const path = `/api/v1/customer-files/${id}`;
      const current = (await (await request.get(path, { headers })).json()) as object;
      const response = await request.put(path, { headers, data: { ...current, ...change } });
      expect(response.status()).toBe(200);
    },
  };
}
