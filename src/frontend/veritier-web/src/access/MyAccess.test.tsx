import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { accessOf, answers, renderApp, settled } from '../testSupport.tsx';

const emptyList = () => Response.json({ items: [], next: null, total: 0 });

describe('the shared access', () => {
  it('is loaded once for all pages', async () => {
    const fetchMock = answers(accessOf('Analyst'), emptyList(), emptyList());
    renderApp('/customer-files', { state: 'signedIn' });

    await screen.findByText('There are no customer files yet.');
    await userEvent.click(screen.getByRole('link', { name: 'Your access' }));
    expect(await screen.findByText('Analyst')).toBeVisible();
    await userEvent.click(screen.getByRole('link', { name: 'Privacy notice' }));
    await userEvent.click(screen.getByRole('link', { name: 'Customer files' }));
    await screen.findByText('There are no customer files yet.');

    await settled();
    expect(fetchMock.mock.calls.filter(([path]) => path === '/api/v1/me')).toHaveLength(1);
  });

  it('is dropped on sign-out and loaded again for the next user', async () => {
    answers(accessOf('Analyst'), emptyList(), accessOf(), emptyList());
    const { become } = renderApp('/customer-files', { state: 'signedIn' });
    expect(await screen.findByRole('link', { name: 'New file' })).toBeVisible();

    become({ state: 'signedOut', userKey: null });
    expect(screen.queryByRole('link', { name: 'New file' })).not.toBeInTheDocument();
    become({ state: 'signedIn', userKey: 'user-2' });

    expect(await screen.findByText('There are no customer files yet.')).toBeVisible();
    expect(screen.queryByRole('link', { name: 'New file' })).not.toBeInTheDocument();
  });

  it('ignores a late answer for the previous user', async () => {
    let answerLate: (response: Response) => void = () => undefined;
    const late = new Promise<Response>((resolve) => {
      answerLate = resolve;
    });
    const fetchMock = answers(late, accessOf());
    const { become } = renderApp('/access', { state: 'signedIn' });
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledOnce();
    });

    become({ userKey: 'user-2' });
    expect(await screen.findByText('Guest: read-only access')).toBeVisible();
    answerLate(accessOf('Analyst'));
    await late;
    await new Promise((resolve) => setTimeout(resolve, 20));

    expect(screen.queryByText('Analyst')).not.toBeInTheDocument();
    expect(fetchMock.mock.calls[0]?.[1]?.signal?.aborted).toBe(true);
  });
});
