import { expect, test } from '@playwright/test';
import { mockEntra, syntheticEmail, syntheticName } from './mockEntra.ts';

test('sign-in through the bridge, reload, sign-out and Back work under the production headers', async ({
  page,
  context,
  baseURL,
}) => {
  // Everything the console gets: a CSP violation is an error there.
  const consoleOutput: string[] = [];
  page.on('console', (message) => consoleOutput.push(message.text()));
  page.on('pageerror', (error) => consoleOutput.push(error.message));
  const origin = baseURL ?? '';
  const entra = await mockEntra(context, origin);
  const tokens: (string | undefined)[] = [];
  await page.route('/api/v1/me', async (route) => {
    tokens.push(route.request().headers().authorization);
    await route.fulfill({ json: { userId: 'synthetic', roles: ['Analyst'], isGuest: false } });
  });
  await page.route(/\/api\/v1\/customer-files\?/, (route) =>
    route.fulfill({ json: { items: [], next: null, total: 0 } }),
  );
  const role = page.getByRole('main').getByRole('listitem');
  const signIn = page.getByRole('button', { name: 'Sign in' });
  const expectNoPersonalData = async () => {
    const content = await page.content();
    expect(content).not.toContain(syntheticName);
    expect(content).not.toContain(syntheticEmail);
  };

  // Sign-in comes back to the page it started from.
  await page.goto('/access');
  await signIn.click();
  await expect(role).toHaveText(['Analyst']);
  await expect(page).toHaveURL('/access');
  expect(entra.authorize?.searchParams.get('redirect_uri')).toBe(`${origin}/redirect.html`);
  expect(new Set(tokens)).toEqual(new Set(['Bearer synthetic-access-token']));
  await expectNoPersonalData();
  expect(await page.evaluate(() => localStorage.length)).toBe(0);

  await page.reload();
  await expect(role).toHaveText(['Analyst']);
  await expectNoPersonalData();

  await page.goto('/');
  await expect(page).toHaveURL('/customer-files');
  await expect(page.getByText('There are no customer files yet.')).toBeVisible();

  await page.getByRole('button', { name: 'Sign out' }).click();
  await expect(signIn).toBeVisible();
  expect(entra.logout?.searchParams.get('post_logout_redirect_uri')).toBe(`${origin}/`);

  await page.goBack();
  await expect(signIn).toBeVisible();
  await expect(page.getByRole('navigation')).toHaveCount(0);

  expect(consoleOutput).toEqual([]);
});

test('the bridge page without a sign-in response shows a fixed message', async ({ page }) => {
  await page.goto('/redirect.html');

  await expect(page.getByRole('alert')).toContainText('Sign-in could not be completed.');
  await expect(page.getByRole('link', { name: 'Go to VeriTier' })).toHaveAttribute('href', '/');
});
