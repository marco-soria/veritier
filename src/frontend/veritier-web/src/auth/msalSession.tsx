import {
  InteractionRequiredAuthError,
  InteractionStatus,
  LogLevel,
  PublicClientApplication,
  type Configuration,
  type IPublicClientApplication,
} from '@azure/msal-browser';
import { MsalProvider, useMsal } from '@azure/msal-react';
import { useMemo, useState, type ReactNode } from 'react';
import type { EntraConfig } from '../runtimeConfig.ts';
import { AuthSessionContext, SignInRequiredError, type AuthSession } from './AuthSession.ts';

export type RedirectOutcome = 'none' | 'succeeded' | 'failed';

export function msalConfiguration(config: EntraConfig, origin: string): Configuration {
  return {
    auth: {
      clientId: config.clientId,
      authority: config.authority,
      knownAuthorities: [new URL(config.authority).host],
      // The bridge page (ADR-0007). It must match the registered URI exactly.
      redirectUri: `${origin}/redirect.html`,
      postLogoutRedirectUri: `${origin}/`,
    },
    cache: { cacheLocation: 'sessionStorage' },
    system: {
      loggerOptions: {
        logLevel: LogLevel.Error,
        piiLoggingEnabled: false,
        loggerCallback: (_level, message, containsPii) => {
          if (!containsPii) {
            console.error(message);
          }
        },
      },
    },
  };
}

type SessionActions = Pick<AuthSession, 'signIn' | 'signOut' | 'getAccessToken'>;

export function createMsalActions(
  client: IPublicClientApplication,
  apiScope: string,
  redirect: RedirectOutcome,
): SessionActions {
  const request = { scopes: [apiScope] };
  const currentAccount = () => client.getActiveAccount() ?? client.getAllAccounts()[0] ?? null;
  // Until a token arrives, a page that just came back from Entra must not go there again by itself: that is a loop.
  let mayRedirect = redirect === 'none';
  let leaving: Promise<void> | undefined;

  return {
    signIn: () => client.loginRedirect(request),
    signOut: () => client.logoutRedirect({ account: currentAccount() }),
    async getAccessToken(options) {
      const account = currentAccount();
      if (!account) {
        throw new SignInRequiredError();
      }

      try {
        const { accessToken } = await client.acquireTokenSilent({ ...request, account });
        mayRedirect = true;
        return accessToken;
      } catch (error) {
        if (!(error instanceof InteractionRequiredAuthError)) {
          throw error;
        }

        if (!mayRedirect || options?.redirect === false) {
          throw new SignInRequiredError();
        }
      }

      // Shared, because MSAL refuses a second redirect while the first one is starting.
      leaving ??= client.acquireTokenRedirect({ ...request, account }).finally(() => {
        leaving = undefined;
      });
      await leaving;
      // The browser is leaving this page, so the caller keeps waiting.
      return new Promise<never>(() => undefined);
    },
  };
}

interface MsalSessionProps {
  client: IPublicClientApplication;
  apiScope: string;
  redirect: RedirectOutcome;
  children: ReactNode;
}

export function MsalSession({ client, ...props }: MsalSessionProps) {
  return (
    <MsalProvider instance={client}>
      <Session client={client} {...props} />
    </MsalProvider>
  );
}

function Session({ client, apiScope, redirect, children }: MsalSessionProps) {
  const { accounts, inProgress } = useMsal();
  const [signInFailed, setSignInFailed] = useState(redirect === 'failed');
  const actions = useMemo(() => createMsalActions(client, apiScope, redirect), [client, apiScope, redirect]);
  const state = inProgress !== InteractionStatus.None ? 'loading' : accounts.length > 0 ? 'signedIn' : 'signedOut';

  // MSAL's id for the account: no name and no email.
  const userKey = (client.getActiveAccount() ?? accounts[0])?.homeAccountId ?? null;

  const session = useMemo<AuthSession>(
    () => ({
      ...actions,
      state,
      userKey,
      signInFailed,
      signIn: () =>
        actions.signIn().catch(() => {
          setSignInFailed(true);
        }),
    }),
    [actions, state, userKey, signInFailed],
  );

  return <AuthSessionContext value={session}>{children}</AuthSessionContext>;
}

/** Finishes a redirect that is under way, so the first render already knows who is signed in. */
export async function startMsal(config: EntraConfig): Promise<Omit<MsalSessionProps, 'children'>> {
  const client = new PublicClientApplication(msalConfiguration(config, window.location.origin));
  await client.initialize();

  let redirect: RedirectOutcome = 'none';
  try {
    const result = await client.handleRedirectPromise();
    if (result) {
      client.setActiveAccount(result.account);
      redirect = 'succeeded';
    }
  } catch {
    // MSAL has already logged the error code.
    redirect = 'failed';
  }

  return { client, apiScope: config.apiScope, redirect };
}
