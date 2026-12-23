import { expect, test, type Page } from '@playwright/test';

const pageColours = { light: 'rgb(255, 255, 255)', dark: 'rgb(9, 9, 11)' };

const expectTheme = (page: Page, theme: keyof typeof pageColours) =>
  expect(page.locator('body')).toHaveCSS('background-color', pageColours[theme]);

test.describe('under the production CSP', () => {
  for (const path of ['/', '/redirect.html']) {
    test(`${path} has styles and follows the system, with a silent console`, async ({ page }) => {
      const consoleOutput: string[] = [];
      page.on('console', (message) => consoleOutput.push(message.text()));
      page.on('pageerror', (error) => consoleOutput.push(error.message));

      await page.emulateMedia({ colorScheme: 'light' });
      await page.goto(path);
      await expect(page.getByRole('heading', { level: 1 })).toHaveCSS('font-weight', '700');
      await expectTheme(page, 'light');
      await page.emulateMedia({ colorScheme: 'dark' });
      await expectTheme(page, 'dark');

      expect(consoleOutput).toEqual([]);
    });

    test(`${path} has the stored theme before the app runs`, async ({ page }) => {
      await page.emulateMedia({ colorScheme: 'light' });
      await page.goto(path);
      await page.evaluate(() => {
        localStorage.setItem('veritier.theme', 'dark');
      });
      // Without the modules, only the head script and the CSS are left.
      await page.route('/assets/*.js', (route) => route.abort());
      await page.reload();

      await expectTheme(page, 'dark');
    });
  }

  test('the header button switches the theme, and a reload keeps it', async ({ page }) => {
    await page.emulateMedia({ colorScheme: 'light' });
    await page.goto('/');
    await page.getByRole('button', { name: 'Switch to dark theme' }).click();
    await expectTheme(page, 'dark');
    await page.reload();

    await expectTheme(page, 'dark');
    await expect(page.getByRole('button', { name: 'Switch to light theme' })).toBeVisible();
  });
});
