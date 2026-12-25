import { expect, test } from '@playwright/test';
import { check, secondAnalyst, signInAs, tabTo } from './support.ts';

test('the end of a draft: "Cancel" comes first, by keyboard and by mouse', async ({ page, request }) => {
  const id = await (await secondAnalyst(request)).create();
  await signInAs(page, 'Admin', `/customer-files/${id}`);
  const start = page.getByRole('button', { name: 'Erase at the customer’s request' });
  const question = page.getByRole('group', { name: 'Erase the data of this customer?' });
  const cancel = question.getByRole('button', { name: 'Cancel' });
  const final = question.getByRole('button', { name: 'Yes, erase it' });

  await tabTo(start);
  await page.keyboard.press('Enter');
  await expect(question).toBeFocused();
  // Somebody who presses twice does not erase.
  await page.keyboard.press('Enter');
  await expect(question).toBeVisible();
  await page.keyboard.press('Tab');
  await expect(cancel).toBeFocused();
  await check(page);
  for (const width of [1280, 320]) {
    await page.setViewportSize({ width, height: 800 });
    const [one, other] = [await cancel.boundingBox(), await final.boundingBox()];
    const [across, down] = [
      (other?.x ?? 0) - ((one?.x ?? 0) + (one?.width ?? 0)),
      (other?.y ?? 0) - ((one?.y ?? 0) + (one?.height ?? 0)),
    ];
    expect(Math.max(across, down)).toBeGreaterThanOrEqual(24);
  }
  await page.keyboard.press('Enter');
  await expect(start).toBeFocused();

  // A second click in the same place does not erase either.
  await start.dblclick();
  await expect(question).toBeVisible();
  await expect(page.getByText('This file was erased.')).toHaveCount(0);
  // The text on it can be read in both themes, also with the pointer over it.
  await final.hover();
  await check(page);
  await final.click();
  await expect(page.getByText('This file was erased.')).toBeVisible();
});
