import { expect, test, type Locator } from '@playwright/test';
import { signInAs } from './support.ts';

const middle = async (target: Locator) => {
  const box = await target.boundingBox();
  expect(box).not.toBeNull();
  return box ? box.y + box.height / 2 : NaN;
};

// An admin has the most links.
for (const [identity, links] of [
  ['Admin', 7],
  ['Reviewer', 6],
] as const) {
  test(`the header of the ${identity} keeps its buttons on the first line`, async ({ page }) => {
    await signInAs(page, identity);
    const header = page.getByRole('banner');
    const all = header.getByRole('navigation', { name: 'Main' }).getByRole('link');
    await expect(all).toHaveCount(links);

    for (const width of [1280, 1024, 768, 375, 320]) {
      await page.setViewportSize({ width, height: 800 });
      const first = await middle(header.getByRole('link', { name: 'VeriTier' }));
      const onFirstLine = [
        header.getByRole('button', { name: 'Sign out' }),
        header.getByRole('button', { name: /theme$/ }),
        ...(width === 1280 ? await all.all() : []),
      ];
      for (const target of onFirstLine) {
        expect(Math.abs((await middle(target)) - first), `${width.toString()} px`).toBeLessThan(10);
      }
      expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(width);
    }
  });
}
