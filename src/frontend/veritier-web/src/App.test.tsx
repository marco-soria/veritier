import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { contactEmail } from './contact.ts';
import { answers, renderApp } from './testSupport.tsx';

describe('signed out', () => {
  it('explains the project, warns that data is synthetic and signs in', async () => {
    const { session } = renderApp('/');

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
    expect(screen.getByText(/your browser keeps that choice/)).toBeVisible();
  });

  it.each(['/customer-files', '/customer-files/x', '/access'])('asks for a sign-in at %s', async (path) => {
    const { session } = renderApp(path);

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Sign in to continue');
    expect(screen.queryByRole('navigation')).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Sign in' }));
    expect(session.signIn).toHaveBeenCalledOnce();
  });

  it('moves the focus to the heading after navigation', async () => {
    renderApp('/nowhere');

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Page not found');
    await userEvent.click(screen.getByRole('link', { name: 'Go to the start page' }));

    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
  });
});

describe('signed in', () => {
  it('starts at the customer files and marks the page in the navigation', async () => {
    answers(Response.json({ roles: ['Analyst'], isGuest: false }), Response.json({ items: [], next: null, total: 0 }));
    renderApp('/', { state: 'signedIn' });

    expect(await screen.findByRole('heading', { level: 1 })).toHaveTextContent('Customer files');
    const navigation = within(screen.getByRole('navigation', { name: 'Main' }));
    expect(navigation.getByRole('link', { name: 'Customer files' })).toHaveAttribute('aria-current', 'page');
    expect(navigation.getByRole('link', { name: 'Your access' })).not.toHaveAttribute('aria-current');
  });

  it.each([
    [{ roles: [], isGuest: true }, ['Guest: read-only access']],
    [{ roles: ['Reviewer'], isGuest: false }, ['Your role:', 'Reviewer']],
    [{ roles: ['Analyst', 'Admin'], isGuest: false }, ['Your roles:', 'Analyst', 'Admin']],
  ])('shows the access %o', async (access, texts) => {
    answers(Response.json(access));
    renderApp('/access', { state: 'signedIn' });

    for (const text of texts) {
      expect(await screen.findByText(text)).toBeVisible();
    }
  });

  it('retries after an error and never shows the text of the server', async () => {
    answers(
      Response.json({ title: 'Text from the server' }, { status: 500 }),
      Response.json({ roles: ['Admin'], isGuest: false }),
    );
    renderApp('/access', { state: 'signedIn' });

    expect(await screen.findByText('Your access could not be loaded.')).toBeVisible();
    expect(screen.queryByText(/Text from the server/)).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('Admin')).toBeVisible();
  });

  it('offers a new sign-in after a 401 and does not start it', async () => {
    answers(new Response(null, { status: 401 }));
    const { session } = renderApp('/access', { state: 'signedIn' });

    const button = await screen.findByRole('button', { name: 'Sign in again' });
    expect(session.signIn).not.toHaveBeenCalled();
    await userEvent.click(button);
    expect(session.signIn).toHaveBeenCalledOnce();
  });

  it('says how long to wait after a 429, and that a 403 is final', async () => {
    answers(new Response(null, { status: 429, headers: { 'Retry-After': '9' } }), new Response(null, { status: 403 }));
    renderApp('/access', { state: 'signedIn' });

    expect(await screen.findByText('Too many requests. Try again in 9 s.')).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('Your account is not allowed to use VeriTier.')).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Try again' })).not.toBeInTheDocument();
  });
});
