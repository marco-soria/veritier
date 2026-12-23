import { expect, test } from '@playwright/test';
import { expectNoViolations, signInAs, tabTo } from './support.ts';

for (const [identity, access] of [
  ['Analyst', 'Analyst'],
  ['Second analyst', 'Analyst'],
  ['Reviewer', 'Reviewer'],
  ['Admin', 'Admin'],
] as const) {
  test(`${identity} sees one role and signs out`, async ({ page }) => {
    await signInAs(page, identity);

    await expect(page.getByRole('main').getByRole('listitem')).toHaveText([access]);
    await page.getByRole('button', { name: 'Sign out' }).click();
    await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();
    await expect(page.getByRole('heading', { level: 1 })).toHaveText('Sign in to continue');
  });
}

test('Guest sees read-only access', async ({ page }) => {
  await signInAs(page, 'Guest');

  await expect(page.getByText('Guest: read-only access')).toBeVisible();
  await expect(page.getByRole('main').getByRole('listitem')).toHaveCount(0);
});

test('an unknown route shows the not found page with a way home', async ({ page }) => {
  await page.goto('/no/such/page');

  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Page not found');
  await page.getByRole('link', { name: 'Go to the start page' }).click();
  await expect(page).toHaveURL('/');
  await expect(page.getByRole('heading', { level: 1 })).toBeFocused();
});

test('a reload while signed out stays signed out', async ({ page }) => {
  await page.goto('/');
  await page.reload();

  await expect(page.getByRole('button', { name: 'Sign in' })).toBeVisible();
});

test('sign-in works with the keyboard only', async ({ page }) => {
  await page.goto('/');
  await tabTo(page.getByRole('button', { name: 'Sign in' }));
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { level: 1 })).toBeFocused();
  await tabTo(page.getByRole('button', { name: 'Reviewer' }));
  await page.keyboard.press('Enter');

  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Customer files');
  await expect(page).toHaveURL('/customer-files');
});

for (const colorScheme of ['light', 'dark'] as const) {
  test.describe(`axe, ${colorScheme}`, () => {
    test.use({ colorScheme });

    for (const path of ['/', '/privacy', '/no/such/page', '/redirect.html']) {
      test(`${path} has no violations`, async ({ page }) => {
        await page.goto(path);
        await expect(page.getByRole('heading', { level: 1 })).toBeVisible();
        await expectNoViolations(page);
      });
    }

    test('the prompt, the identity list and the access page have no violations', async ({ page }) => {
      await page.goto('/access');
      await expect(page.getByRole('heading', { level: 1 })).toHaveText('Sign in to continue');
      await expectNoViolations(page);
      await page.getByRole('button', { name: 'Sign in' }).click();
      await expect(page.getByRole('heading', { level: 1 })).toHaveText('Development sign-in');
      await expectNoViolations(page);
      await page.getByRole('button', { name: 'Admin' }).click();
      await expect(page.getByRole('main').getByRole('listitem')).toHaveText(['Admin']);
      await expectNoViolations(page);
    });
  });
}
