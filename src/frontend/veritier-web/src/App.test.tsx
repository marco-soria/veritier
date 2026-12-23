import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { App } from './App.tsx';
import { AuthSessionContext, type AuthSession } from './auth/AuthSession.ts';
import { contactEmail } from './contact.ts';

function renderApp(path: string, overrides: Partial<AuthSession> = {}) {
  const session: AuthSession = {
    state: 'signedOut',
    signInFailed: false,
    signIn: vi.fn(() => Promise.resolve()),
    signOut: vi.fn(() => Promise.resolve()),
    getAccessToken: () => Promise.resolve('synthetic-token'),
    ...overrides,
  };
  render(
    <MemoryRouter initialEntries={[path]}>
      <AuthSessionContext value={session}>
        <App />
      </AuthSessionContext>
    </MemoryRouter>,
  );
  return session;
}

const answers = (...responses: Response[]) => {
  const fetchMock = vi.fn<typeof fetch>();
  for (const response of responses) {
    fetchMock.mockResolvedValueOnce(response);
  }
  vi.stubGlobal('fetch', fetchMock);
};

describe('signed out', () => {
  it('explains the project, warns that data is synthetic and signs in', async () => {
    const session = renderApp('/');

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Customer onboarding workbench');
    expect(screen.getAllByText(/All data is synthetic/)[0]).toBeVisible();
    expect(screen.getByRole('link', { name: 'Privacy notice' })).toHaveAttribute('href', '/privacy');
    expect(screen.queryByRole('button', { name: 'Sign out' })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));
    expect(session.signIn).toHaveBeenCalledOnce();
  });

  it('has one link home, named by its text', () => {
    renderApp('/privacy');

    const link = within(screen.getByRole('banner')).getByRole('link', { name: 'VeriTier' });
    expect(link).toHaveAttribute('href', '/');
    expect(link.querySelector('svg')).toHaveAttribute('aria-hidden', 'true');
  });

  it('shows the privacy page with the deletion contact', () => {
    renderApp('/privacy');

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Privacy notice');
    expect(screen.getByRole('link', { name: contactEmail })).toHaveAttribute('href', `mailto:${contactEmail}`);
    expect(screen.getByText(/from the address you signed up with/)).toBeVisible();
  });

  it('moves the focus to the heading after navigation', async () => {
    renderApp('/nowhere');

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Page not found');
    await userEvent.click(screen.getByRole('link', { name: 'Go to the start page' }));

    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
  });
});

describe('signed in', () => {
  it.each([
    [{ roles: [], isGuest: true }, ['Guest: read-only access']],
    [{ roles: ['Reviewer'], isGuest: false }, ['Your role:', 'Reviewer']],
    [{ roles: ['Analyst', 'Admin'], isGuest: false }, ['Your roles:', 'Analyst', 'Admin']],
  ])('shows the access %o', async (access, texts) => {
    answers(Response.json(access));
    renderApp('/', { state: 'signedIn' });

    for (const text of texts) {
      expect(await screen.findByText(text)).toBeVisible();
    }
    expect(screen.getByText(/later phase/)).toBeVisible();
  });

  it('retries after an error and never shows the text of the server', async () => {
    answers(
      Response.json({ title: 'Text from the server' }, { status: 500 }),
      Response.json({ roles: ['Admin'], isGuest: false }),
    );
    renderApp('/', { state: 'signedIn' });

    expect(await screen.findByText('Your access could not be loaded.')).toBeVisible();
    expect(screen.queryByText(/Text from the server/)).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('Admin')).toBeVisible();
  });

  it('offers a new sign-in after a 401 and does not start it', async () => {
    answers(new Response(null, { status: 401 }));
    const session = renderApp('/', { state: 'signedIn' });

    const button = await screen.findByRole('button', { name: 'Sign in again' });
    expect(session.signIn).not.toHaveBeenCalled();
    await userEvent.click(button);
    expect(session.signIn).toHaveBeenCalledOnce();
  });

  it('says how long to wait after a 429, and that a 403 is final', async () => {
    answers(new Response(null, { status: 429, headers: { 'Retry-After': '9' } }), new Response(null, { status: 403 }));
    renderApp('/', { state: 'signedIn' });

    expect(await screen.findByText('Too many requests. Try again in 9 s.')).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('Your account is not allowed to use VeriTier.')).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Try again' })).not.toBeInTheDocument();
  });
});
