import { expect, test } from '@playwright/test';

// Scalar is at the address of the api, not of the web app, and only in Development (ADR-0023).
const api = process.env.E2E_API_URL ?? '';

test('Scalar shows the api, asks no other host and keeps no token', async ({ page, request }) => {
  const others: string[] = [];
  page.on('request', (sent) => {
    const url = new URL(sent.url());
    if (url.protocol.startsWith('http') && url.origin !== api) {
      others.push(url.origin);
    }
  });
  const signIn = await request.post(`${api}/dev/token`, { data: { user: 'reviewer' } });
  const { accessToken } = (await signIn.json()) as { accessToken: string };

  await page.goto(`${api}/scalar/`);
  await expect(page.getByRole('heading', { name: 'VeriTier API' })).toBeVisible();
  const token = page.getByPlaceholder('Token');
  await token.fill(accessToken);
  await page.getByRole('link', { name: 'get /api/v1/me' }).click();
  await page.getByRole('button', { name: 'Test Request (get /api/v1/me)' }).click();
  const answer = page.waitForResponse(`${api}/api/v1/me`);
  await page.getByRole('button', { name: 'Send get request to /api/v1/me' }).click();
  expect((await answer).status()).toBe(200);

  await page.reload();
  await expect(token).toHaveValue('');
  expect(others).toEqual([]);
});
