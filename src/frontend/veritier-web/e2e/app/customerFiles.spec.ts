import { expect, test, type Page } from '@playwright/test';
import {
  check,
  expectNoViolations,
  findInList,
  newDocumentNumber,
  secondAnalyst,
  signInAs,
  syntheticFile,
  tabTo,
} from './support.ts';

const heading = (page: Page) => page.getByRole('heading', { level: 1 });
const save = (page: Page) => page.getByRole('button', { name: 'Save' }).click();

async function fillForm(page: Page, givenName: string, number: string) {
  await page.getByLabel('Given name').fill(givenName);
  await page.getByLabel('Family name').fill('Samplename');
  await page.getByLabel('Date of birth').fill('1991-04-05');
  await page.getByLabel('Nationality').selectOption({ label: 'Chile' });
  await page.getByLabel('Country of residence').selectOption({ label: 'Peru' });
  await page.getByLabel('Document type').selectOption({ label: 'Passport' });
  await page.getByLabel('Issuing country').selectOption({ label: 'Chile' });
  await page.getByLabel('Document number').fill(number);
  await page.getByLabel('Occupation').selectOption({ label: 'Student' });
  await page.getByLabel('Expected monthly volume (USD)').selectOption({ label: 'Under 1,000' });
  await page.getByLabel('Source of funds').selectOption({ label: 'Savings' });
  await page.getByRole('radio', { name: 'No' }).check();
}

test('an analyst creates a file, corrects it, meets a duplicate and a stale version, and leaves no trace', async ({
  page,
  request,
}) => {
  const consoleOutput: string[] = [];
  page.on('console', (message) => consoleOutput.push(message.text()));
  page.on('pageerror', (error) => consoleOutput.push(error.message));
  const number = newDocumentNumber();
  const personal = ['Qwertina', 'Editina', 'Samplename', '1991-04-05', number, number.slice(-4)];
  // The address has a uuid, which can have any four digits.
  expect(number.slice(-4)).toMatch(/[G-SU-Y]/);
  const expectNoTrace = async () => {
    const places = await page.evaluate(() =>
      [
        location.href,
        document.title,
        JSON.stringify(history.state),
        JSON.stringify(Object.entries(localStorage)),
        JSON.stringify(Object.entries(sessionStorage)),
      ].join('\n'),
    );
    for (const value of personal) {
      expect(places).not.toContain(value);
      expect(consoleOutput.join('\n')).not.toContain(value);
    }
  };

  await signInAs(page, 'Analyst', '/customer-files');
  await page.getByRole('link', { name: 'New file' }).click();
  await expect(heading(page)).toBeFocused();

  // Everything is missing: one message per field, and the summary leads to them.
  await save(page);
  await expect(page.getByRole('link', { name: 'Enter the document number.' })).toBeVisible();
  await expect(page.getByRole('main').getByRole('listitem')).toHaveCount(12);
  await page.getByRole('link', { name: 'Choose the nationality.' }).click();
  await expect(page.getByLabel('Nationality')).toBeFocused();
  await expect(page).toHaveURL('/customer-files/new');

  await fillForm(page, 'Qwertina', number);
  await expectNoTrace();
  await save(page);
  await expect(page.getByText('The file was saved.')).toBeVisible();
  await expect(heading(page)).toHaveText('Qwertina Samplename');
  await expect(page.getByText('5 April 1991')).toBeVisible();
  await expect(page.getByText(`ends in ${number.slice(-4)}`)).toBeVisible();
  await expect(page).toHaveTitle('Customer file · VeriTier');
  await expectNoTrace();
  const address = page.url();
  const id = address.split('/').at(-1) ?? '';

  // The same document again.
  await page.getByRole('link', { name: 'Customer files', exact: true }).click();
  await page.getByRole('link', { name: 'New file' }).click();
  await fillForm(page, 'Qwertina', number);
  await save(page);
  await expect(page.getByText('This document already has a customer file.')).toBeVisible();
  await expect(page.getByLabel('Document number')).toHaveValue(number);
  await expectNoTrace();
  await page.getByRole('link', { name: 'Open the existing file' }).click();
  await expect(page).toHaveURL(address);

  // Another analyst saves first.
  await page.getByRole('link', { name: 'Edit' }).click();
  await expect(page.getByLabel('Given name')).toHaveValue('Qwertina');
  await (await secondAnalyst(request)).edit(id, { occupation: 'Retired' });
  await page.getByLabel('Given name').fill('Editina');
  await save(page);
  await expect(page.getByText(/Somebody changed it/)).toBeVisible();
  await expect(page.getByLabel('Given name')).toHaveValue('Editina');
  await page.getByRole('button', { name: 'Load the current version' }).click();
  await expect(page.getByLabel('Occupation')).toHaveValue('Retired');
  await expect(page.getByLabel('Given name')).toHaveValue('Qwertina');

  // The number stays empty, so the file keeps it. Another issuing country needs it again.
  await page.getByLabel('Given name').fill('Editina');
  await page.getByLabel('Issuing country').selectOption({ label: 'Peru' });
  await save(page);
  await expect(page.getByRole('link', { name: /Enter the document number again/ })).toBeVisible();
  await page.getByLabel('Issuing country').selectOption({ label: 'Chile' });
  await save(page);
  await expect(heading(page)).toHaveText('Editina Samplename');
  await expect(page).toHaveURL(address);
  await expectNoTrace();
  expect(consoleOutput.filter((line) => !/\[vite\]|React DevTools|status of 4\d\d/.test(line))).toEqual([]);
});

test('the form works with the keyboard alone', async ({ page }) => {
  await signInAs(page, 'Reviewer', '/customer-files/new');
  const type = async (label: string, text: string) => {
    await tabTo(page.getByLabel(label));
    await page.keyboard.type(text);
  };

  await tabTo(page.getByRole('button', { name: 'Save' }));
  await page.keyboard.press('Enter');
  const link = page.getByRole('link', { name: 'Enter the given name.' });
  await tabTo(link);
  await page.keyboard.press('Enter');
  await expect(page.getByLabel('Given name')).toBeFocused();
  await page.keyboard.type('Keyboardina');
  await type('Family name', 'Testperson');
  await type('Date of birth', '02031990');
  await type('Nationality', 'Peru');
  await type('Country of residence', 'Brazil');
  await type('Document type', 'Pass');
  await type('Issuing country', 'Peru');
  await type('Document number', newDocumentNumber());
  await type('Occupation', 'Student');
  await type('Expected monthly volume (USD)', 'Under');
  await type('Source of funds', 'Pension');
  await tabTo(page.getByRole('radio', { name: 'Yes' }));
  await page.keyboard.press('Space');
  await tabTo(page.getByRole('button', { name: 'Save' }));
  await page.keyboard.press('Enter');

  await expect(heading(page)).toHaveText('Keyboardina Testperson');
  await expect(heading(page)).toBeFocused();
  await expect(page.getByText('3 February 1990')).toBeVisible();
});

for (const identity of ['Guest', 'Admin']) {
  test(`${identity} reads and sees no way to write`, async ({ page, request }) => {
    const givenName = `Read${identity}`;
    const id = await (await secondAnalyst(request)).create({ givenName });

    await signInAs(page, identity, '/customer-files');
    await (await findInList(page, id)).click();
    await expect(page.getByText('National identity card').or(page.getByText('Passport'))).toBeVisible();
    await expect(page.getByRole('link', { name: 'Edit' })).toHaveCount(0);
    await page.getByRole('link', { name: 'All customer files' }).click();
    await expect(await findInList(page, id)).toHaveText(`${givenName} Testperson`);
    await expect(page.getByRole('link', { name: 'New file' })).toHaveCount(0);

    await signInAs(page, identity, '/customer-files/new');
    await expect(page.getByText(/Only an analyst or a reviewer/)).toBeVisible();
  });
}

test('a guest who signs in after an analyst, without a reload, sees no way to write', async ({ page, request }) => {
  await (await secondAnalyst(request)).create();
  await signInAs(page, 'Analyst', '/customer-files');
  await expect(page.getByRole('link', { name: 'New file' })).toBeVisible();
  await page.evaluate(() => {
    document.documentElement.dataset.sameDocument = 'yes';
  });

  await page.getByRole('button', { name: 'Sign out' }).click();
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('button', { name: 'Guest', exact: true }).click();

  await page.getByRole('main').getByRole('listitem').getByRole('link').first().click();
  await expect(page.getByText(/^ends in/)).toBeVisible();
  await expect(page.getByRole('link', { name: 'Edit' })).toHaveCount(0);
  await page.getByRole('link', { name: 'All customer files' }).click();
  await expect(page.getByRole('main').getByRole('listitem').first()).toBeVisible();
  await expect(page.getByRole('link', { name: 'New file' })).toHaveCount(0);
  await expect(page.locator('html')).toHaveAttribute('data-same-document', 'yes');
});

test('"Show more" shows each file once', async ({ page, request }) => {
  const analyst = await secondAnalyst(request);
  const created = await Promise.all(Array.from({ length: 105 }, () => analyst.create({ familyName: 'Manyperson' })));

  await signInAs(page, 'Guest', '/customer-files');
  const links = page.getByRole('main').getByRole('listitem').getByRole('link');
  await expect(links).toHaveCount(50);
  const showMore = page.getByRole('button', { name: 'Show more' });
  await showMore.click();
  await expect(page.getByText('50 more files shown.')).toBeVisible();
  await expect(links).toHaveCount(100);
  await expect(showMore).toBeFocused();
  // How many pages there are depends on the other tests.
  const end = page.getByText('These are all the files.');
  await expect(async () => {
    if (await showMore.isVisible()) {
      await showMore.click({ timeout: 1_000 });
    }
    await expect(end).toBeFocused({ timeout: 1_000 });
  }).toPass();

  const shown = await links.evaluateAll((all) => all.map((link) => link.getAttribute('href')?.split('/').at(-1)));
  expect(new Set(shown).size).toBe(shown.length);
  expect(shown).toEqual(expect.arrayContaining(created));
});

test('the filters work with the keyboard and stay in the address', async ({ page, request }) => {
  await (await secondAnalyst(request)).create();
  await signInAs(page, 'Guest', '/customer-files');
  const shown = page.getByText(/files? shown\.$/);
  await expect(shown).toBeVisible();

  await tabTo(page.getByLabel('Status'));
  await page.keyboard.type('Draft');
  await tabTo(page.getByRole('button', { name: 'Apply' }));
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL('/customer-files?status=Draft');
  await expect(page.getByRole('button', { name: 'Apply' })).toBeFocused();
  // The address changes just before the page does, and a choice made in between would be lost.
  await expect(page.getByRole('button', { name: 'Clear' })).toBeVisible();
  await expect(shown).toBeVisible();

  await page.getByLabel('Tier').selectOption('Enhanced');
  await page.getByRole('button', { name: 'Apply' }).click();
  await expect(page.getByText(/^No files match the status “Draft” and the tier “Enhanced”/)).toBeVisible();
  await expect(page).toHaveURL('/customer-files?status=Draft&tier=Enhanced');
  await check(page);

  await page.goBack();
  await expect(page.getByLabel('Tier')).toHaveValue('');
  await expect(page.getByLabel('Status')).toHaveValue('Draft');
  await expect(shown).toBeVisible();

  // Development sign-in does not survive a reload; the address does.
  await page.reload();
  await page.getByRole('button', { name: 'Sign in' }).click();
  await page.getByRole('button', { name: 'Guest', exact: true }).click();
  await expect(page.getByLabel('Status')).toHaveValue('Draft');
  await expect(page).toHaveURL('/customer-files?status=Draft');

  await page.getByRole('button', { name: 'Clear' }).click();
  await expect(page).toHaveURL('/customer-files');
});

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`${colorScheme} theme`, () => {
    test.use({ colorScheme });

    test('axe finds nothing, and nothing scrolls sideways at 320 px', async ({ page, request }) => {
      const analyst = await secondAnalyst(request);
      const longName = 'Zyxwvutsrqponmlkjihgfedcba'.repeat(3);
      const id = await analyst.create({ ...syntheticFile(), givenName: longName });
      const check = async () => {
        await expectNoViolations(page);
        const size = page.viewportSize();
        await page.setViewportSize({ width: 320, height: 640 });
        expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(320);
        if (size) {
          await page.setViewportSize(size);
        }
      };

      await signInAs(page, 'Analyst', '/customer-files');
      await expect(page.getByRole('main').getByRole('listitem').first()).toBeVisible();
      await check();
      await (await findInList(page, id)).click();
      await expect(page.getByText(/^ends in/)).toBeVisible();
      await check();
      await page.getByRole('link', { name: 'Edit' }).click();
      await expect(page.getByLabel('Given name')).toHaveValue(longName);
      await check();
      await page.getByLabel('Given name').fill('');
      await page.getByLabel('Document number').fill('1');
      await save(page);
      const link = page.getByRole('link', { name: 'Enter the given name.' });
      await expect(link).toBeVisible();
      await check();
      await link.hover();
      await expect(link).toHaveCSS('color', colorScheme === 'dark' ? 'rgb(255, 255, 255)' : 'rgb(67, 45, 215)');
      await expect(link).toHaveCSS('text-decoration-line', 'underline');
    });
  });
}
