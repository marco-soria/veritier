import { expect, test, type Browser, type Locator, type Page } from '@playwright/test';
import { find, signInAs, start } from '../app/support.ts';

/**
 * The story of take 1 on the database of scripts/demo.ps1, which is the only one that starts this project. Each step asserts what its
 * picture shows, so a page that changed fails here before the README is wrong.
 *
 * GitHub shows two pictures side by side, each about 400 px wide. A window of 640 px with two pixels for each one gives files of 1280 px
 * whose text can still be read there.
 */
const width = 640;
test.use({ viewport: { width, height: 900 }, deviceScaleFactor: 2 });

const images = '../../../docs/images';
const margin = 16;

/** From the top of one element to the end of another, in both themes. No picture shows when a list was published. */
async function picture(page: Page, name: string, first: Locator, last: Locator = first) {
  await expect(first).not.toContainText(/publish/i);
  await expect(last).not.toContainText(/publish/i);
  // The focus moves to a message after a step, and its frame is not part of the page.
  await page.evaluate(() => {
    (document.activeElement as HTMLElement | null)?.blur();
  });
  for (const colorScheme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme });
    const top = await first.boundingBox();
    const end = await last.boundingBox();
    if (!top || !end) {
      throw new Error(`Nothing to show for ${name}.`);
    }
    // The boxes are relative to the window, and the clip to the page.
    const scrolled = await page.evaluate(() => window.scrollY);
    const y = top.y + scrolled - margin;
    await page.screenshot({
      path: `${images}/${name}-${colorScheme}.png`,
      fullPage: true,
      clip: { x: 0, y, width, height: end.y + scrolled + end.height + margin - y },
    });
  }
}

const main = (page: Page) => page.getByRole('main');
const sectionOf = (page: Page, heading: string) =>
  page.locator('section').filter({ has: page.getByRole('heading', { name: heading, exact: true }) });

/** The application as an analyst sees it: the header, the filters and the first files. The README shows it at its full width. */
async function wholeWindow(browser: Browser) {
  const context = await browser.newContext({ viewport: { width: 1280, height: 800 }, deviceScaleFactor: 2 });
  const page = await context.newPage();
  await signInAs(page, 'Analyst', '/customer-files');
  await expect(page.getByRole('banner').getByRole('link', { name: 'Reviews' })).toBeInViewport();
  await expect(page.getByRole('heading', { name: 'Customer files' })).toBeInViewport();
  await expect(page.getByRole('button', { name: 'Apply' })).toBeInViewport();
  const files = main(page).getByRole('listitem');
  await expect(files.first()).toContainText('Dravomund Sundovask');
  await expect(files.nth(2)).toBeInViewport({ ratio: 1 });
  await expect(main(page)).not.toContainText(/publish/i);
  for (const colorScheme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme });
    await page.evaluate(() => {
      (document.activeElement as HTMLElement | null)?.blur();
    });
    await page.screenshot({ path: `${images}/customer-files-${colorScheme}.png` });
  }
  await context.close();
}

test('take 1 from the draft to the approval, a new list and the audit check', async ({ browser, page }) => {
  test.setTimeout(45_000);

  await signInAs(page, 'Analyst', '/customer-files');
  await main(page).getByRole('link', { name: 'New file' }).click();
  await page.getByLabel('Given name').fill('Dravomund');
  await page.getByLabel('Family name').fill('Sundovask');
  await page.getByLabel('Date of birth').fill('1965-09-18');
  await page.getByLabel('Nationality').selectOption({ label: 'Peru' });
  await page.getByLabel('Country of residence').selectOption({ label: 'Peru' });
  await page.getByLabel('Document type').selectOption({ label: 'Passport' });
  await page.getByLabel('Issuing country').selectOption({ label: 'Peru' });
  await page.getByLabel('Document number').fill('VID-2026-A1');
  await page.getByLabel('Occupation').selectOption({ label: 'Salaried employee' });
  await page.getByLabel('Expected monthly volume (USD)').selectOption({ label: '5,000 to 19,999' });
  await page.getByLabel('Source of funds').selectOption({ label: 'Salary' });
  await page.getByRole('radio', { name: 'No' }).check();
  await page.getByRole('button', { name: 'Save' }).click();
  await page.getByRole('button', { name: 'Submit', exact: true }).click();
  await page.getByRole('button', { name: 'Yes, submit it' }).click();

  const tier = sectionOf(page, 'Due-diligence tier');
  await expect(tier).toContainText('Enhanced, 50 points');
  await expect(tier).toContainText('There is a strong hit on the screening list.');
  await expect(tier).toContainText('Main name of SAN-0042');
  await expect(tier).toContainText('Corroborated by the same date of birth.');
  await picture(page, 'assessment', tier);
  const file = page.url();

  await page.getByRole('link', { name: 'Open the case page' }).click();
  await start(page);
  await find(page, 'Another person', 'Different nationality');
  await page.getByRole('button', { name: 'Finish the case' }).click();
  await page.getByRole('button', { name: 'Yes, send it to a reviewer' }).click();
  await expect(page.getByText('The case was sent to a reviewer.')).toBeFocused();
  const hits = sectionOf(page, 'Hits');
  await expect(hits).toContainText('Dravomund Sundovask');
  await expect(hits).toContainText('Dravomund Sunduvask');
  await expect(hits).toContainText('because of a different nationality');
  await picture(page, 'case', hits);

  await signInAs(page, 'Reviewer', new URL(file).pathname);
  await page.getByRole('radio', { name: 'Approve' }).check();
  await page.getByRole('button', { name: 'Decide' }).click();
  await page.getByRole('button', { name: 'Yes, approve it' }).click();
  await expect(page.getByText('You approved the file.')).toBeFocused();
  const history = sectionOf(page, 'History');
  await expect(history.getByRole('listitem')).toContainText([
    'Created by somebody else (Analyst)',
    'Submitted by somebody else (Analyst)',
    'Case opened by somebody else (Analyst)',
    'Case started by somebody else (Analyst)',
    'Case finished by somebody else (Analyst)',
    'Approved by you (Reviewer)',
  ]);
  await picture(page, 'decision', history);

  const files = main(page).getByRole('listitem');
  await page.getByRole('link', { name: 'Reviews', exact: true }).first().click();
  await page.getByRole('button', { name: 'Compare them now' }).click();
  await expect(
    page.getByText('The comparison is complete. 12 approved files compared with version 2, 2 with new hits.'),
  ).toBeVisible();
  await page.getByRole('link', { name: 'Show the files with new hits' }).click();
  await expect(files).toHaveCount(2);
  await expect(files.filter({ hasText: 'Blorihask Jaskihask' })).toContainText('New hits on list version 2');
  await expect(files.filter({ hasText: 'Grenumedran Zorurix' })).toContainText('New hits on list version 2');
  await picture(page, 'new-list', page.getByRole('region', { name: /^Comparison with/ }), files.last());

  await signInAs(page, 'Admin', '/audit');
  await page.getByRole('button', { name: 'Run the check' }).click();
  const clean = page.getByRole('status').filter({ hasText: 'Everything matches.' });
  await expect(clean).toBeVisible();
  const groups = page.locator('dl');
  await expect(groups).not.toContainText(/problem\b|not be checked/);
  await picture(page, 'audit', clean, groups);

  await wholeWindow(browser);
});
