import {
  BrowserAuthError,
  InteractionRequiredAuthError,
  Logger,
  LogLevel,
  type AccountInfo,
  type AuthenticationResult,
  type IPublicClientApplication,
} from '@azure/msal-browser';
import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';
import { App } from '../App.tsx';
import { SignInRequiredError } from './AuthSession.ts';
import { createMsalActions, msalConfiguration, MsalSession } from './msalSession.tsx';

const scope = 'api://00000000-0000-4000-8000-0000000000a1/access_as_user';
const syntheticName = 'Synthia Testperson';
const syntheticEmail = 'synthia@example.test';
const account = {
  homeAccountId: 'h',
  localAccountId: 'l',
  name: syntheticName,
  username: syntheticEmail,
} as AccountInfo;

function fakeClient(overrides: Partial<IPublicClientApplication> = {}) {
  const client = {
    initialize: vi.fn(() => Promise.resolve()),
    initializeWrapperLibrary: vi.fn(),
    getLogger: () => new Logger({}),
    addEventCallback: () => 'callback',
    removeEventCallback: vi.fn(),
    handleRedirectPromise: vi.fn(() => Promise.resolve(null)),
    getActiveAccount: () => account,
    getAllAccounts: () => [account],
    acquireTokenSilent: vi.fn(() => Promise.resolve({ accessToken: 'synthetic-token' } as AuthenticationResult)),
    acquireTokenRedirect: vi.fn(() => Promise.resolve()),
    loginRedirect: vi.fn(() => Promise.resolve()),
    logoutRedirect: vi.fn(() => Promise.resolve()),
    ...overrides,
  };
  return client as typeof client & IPublicClientApplication;
}

const interactionRequired = () => Promise.reject(new InteractionRequiredAuthError('interaction_required', ''));

describe('msalConfiguration', () => {
  it('uses the bridge page, session storage and quiet logging', () => {
    const configuration = msalConfiguration(
      { mode: 'entra', clientId: 'client', authority: 'https://example.ciamlogin.com/tenant', apiScope: scope },
      'https://app.example',
    );

    expect(configuration.auth).toMatchObject({
      redirectUri: 'https://app.example/redirect.html',
      postLogoutRedirectUri: 'https://app.example/',
      knownAuthorities: ['example.ciamlogin.com'],
    });
    expect(configuration.cache?.cacheLocation).toBe('sessionStorage');
    expect(configuration.system?.loggerOptions).toMatchObject({ logLevel: LogLevel.Error, piiLoggingEnabled: false });
  });
});

describe('createMsalActions', () => {
  it('returns the silent token for the api scope only', async () => {
    const client = fakeClient();

    expect(await createMsalActions(client, scope, 'none').getAccessToken()).toBe('synthetic-token');
    expect(client.acquireTokenSilent).toHaveBeenCalledWith({ scopes: [scope], account });
    expect(client.acquireTokenRedirect).not.toHaveBeenCalled();
  });

  it('starts one redirect when Entra needs the user', async () => {
    const client = fakeClient({
      acquireTokenSilent: interactionRequired,
      acquireTokenRedirect: vi.fn(() => new Promise<void>(() => undefined)),
    });
    const actions = createMsalActions(client, scope, 'none');

    void actions.getAccessToken();
    void actions.getAccessToken();

    await vi.waitFor(() => {
      expect(client.acquireTokenRedirect).toHaveBeenCalledOnce();
    });
  });

  it('never redirects for a save, and still may for the next read', async () => {
    const client = fakeClient({ acquireTokenSilent: interactionRequired });
    const actions = createMsalActions(client, scope, 'none');

    await expect(actions.getAccessToken({ redirect: false })).rejects.toThrow(SignInRequiredError);
    expect(client.acquireTokenRedirect).not.toHaveBeenCalled();

    void actions.getAccessToken();
    await vi.waitFor(() => {
      expect(client.acquireTokenRedirect).toHaveBeenCalledOnce();
    });
  });

  it.each(['succeeded', 'failed'] as const)('does not go back to Entra after a redirect that %s', async (redirect) => {
    const client = fakeClient({ acquireTokenSilent: interactionRequired });

    await expect(createMsalActions(client, scope, redirect).getAccessToken()).rejects.toThrow(SignInRequiredError);
    expect(client.acquireTokenRedirect).not.toHaveBeenCalled();
  });

  it('may redirect again once a token has arrived', async () => {
    const acquireTokenSilent = vi
      .fn<IPublicClientApplication['acquireTokenSilent']>(interactionRequired)
      .mockResolvedValueOnce({ accessToken: 'synthetic-token' } as AuthenticationResult);
    const client = fakeClient({ acquireTokenSilent });
    const actions = createMsalActions(client, scope, 'succeeded');

    await actions.getAccessToken();
    void actions.getAccessToken();

    await vi.waitFor(() => {
      expect(client.acquireTokenRedirect).toHaveBeenCalledOnce();
    });
  });

  it('passes other errors on without a redirect', async () => {
    const failure = new BrowserAuthError('timed_out', '');
    const client = fakeClient({ acquireTokenSilent: () => Promise.reject(failure) });

    await expect(createMsalActions(client, scope, 'none').getAccessToken()).rejects.toBe(failure);
    expect(client.acquireTokenRedirect).not.toHaveBeenCalled();
  });

  it('needs a sign-in when there is no account', async () => {
    const client = fakeClient({ getActiveAccount: () => null, getAllAccounts: () => [] });

    await expect(createMsalActions(client, scope, 'none').getAccessToken()).rejects.toThrow(SignInRequiredError);
  });
});

describe('MsalSession', () => {
  const renderApp = (client: IPublicClientApplication, redirect: 'none' | 'failed' = 'none', path = '/') =>
    render(
      <MemoryRouter initialEntries={[path]}>
        <MsalSession client={client} apiScope={scope} redirect={redirect}>
          <App />
        </MsalSession>
      </MemoryRouter>,
    );

  it('never shows or logs the name and email of the account', async () => {
    const consoleCalls = (['log', 'info', 'warn', 'error', 'debug'] as const).map((method) =>
      vi.spyOn(console, method).mockImplementation(() => undefined),
    );
    vi.stubGlobal('fetch', () => Promise.resolve(Response.json({ roles: ['Analyst'], isGuest: false })));

    renderApp(fakeClient(), 'none', '/access');

    expect(await screen.findByText('Analyst')).toBeVisible();
    const output = document.documentElement.outerHTML + JSON.stringify(consoleCalls.map((spy) => spy.mock.calls));
    expect(output).not.toContain(syntheticName);
    expect(output).not.toContain(syntheticEmail);
  });

  it('says that a sign-in did not finish', async () => {
    renderApp(fakeClient({ getActiveAccount: () => null, getAllAccounts: () => [] }), 'failed');

    expect(await screen.findByRole('alert')).toHaveTextContent('Sign-in did not finish');
    expect(screen.getByRole('button', { name: 'Sign in' })).toBeVisible();
  });
});
