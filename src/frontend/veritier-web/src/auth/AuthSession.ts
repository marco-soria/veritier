import { createContext, use } from 'react';

export type AuthState = 'loading' | 'signedOut' | 'signedIn';

export interface AuthSession {
  state: AuthState;
  /** Opaque, and different for each signed-in user. Null when signed out. Never shown or logged. */
  userKey: string | null;
  /** The last sign-in attempt did not finish. */
  signInFailed: boolean;
  signIn: () => Promise<void>;
  signOut: () => Promise<void>;
  /** Rejects with SignInRequiredError when the user has to sign in again. */
  getAccessToken: () => Promise<string>;
}

export class SignInRequiredError extends Error {
  override name = 'SignInRequiredError';
}

export const AuthSessionContext = createContext<AuthSession | null>(null);

export function useAuthSession(): AuthSession {
  const session = use(AuthSessionContext);
  if (!session) {
    throw new Error('AuthSessionContext has no provider.');
  }

  return session;
}
