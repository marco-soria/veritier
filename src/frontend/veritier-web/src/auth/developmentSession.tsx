import { useMemo, useState, type ReactNode } from 'react';
import { PageHeading } from '../layout/PageHeading.tsx';
import { AuthSessionContext, SignInRequiredError, type AuthSession } from './AuthSession.ts';

const identities = [
  { user: 'analyst', label: 'Analyst' },
  { user: 'analyst2', label: 'Second analyst' },
  { user: 'reviewer', label: 'Reviewer' },
  { user: 'admin', label: 'Admin' },
  { user: 'guest', label: 'Guest' },
];

async function requestToken(user: string): Promise<string> {
  const response = await fetch('/dev/token', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ user }),
  });
  const body: unknown = response.ok ? await response.json() : null;
  if (typeof body === 'object' && body && 'accessToken' in body && typeof body.accessToken === 'string') {
    return body.accessToken;
  }

  throw new Error('The api issued no development token.');
}

/** Only in the development bundle. The token lives in memory, so a reload signs out. */
export function DevelopmentSession({ children }: { children: ReactNode }) {
  const [token, setToken] = useState<string | null>(null);
  const [choosing, setChoosing] = useState(false);
  const [signInFailed, setSignInFailed] = useState(false);

  const session = useMemo<AuthSession>(
    () => ({
      state: token ? 'signedIn' : 'signedOut',
      signInFailed,
      signIn: () => {
        setChoosing(true);
        return Promise.resolve();
      },
      signOut: () => {
        setToken(null);
        return Promise.resolve();
      },
      getAccessToken: () => (token ? Promise.resolve(token) : Promise.reject(new SignInRequiredError())),
    }),
    [token, signInFailed],
  );

  const choose = async (user: string) => {
    try {
      setToken(await requestToken(user));
      setSignInFailed(false);
    } catch {
      setSignInFailed(true);
    }
    setChoosing(false);
  };

  return (
    <AuthSessionContext value={session}>
      {choosing ? (
        <main>
          <PageHeading>Development sign-in</PageHeading>
          <p>Choose an identity. These exist only on a development machine.</p>
          <ul className="choices">
            {identities.map(({ user, label }) => (
              <li key={user}>
                <button type="button" onClick={() => void choose(user)}>
                  {label}
                </button>
              </li>
            ))}
          </ul>
          <button
            type="button"
            className="secondary"
            onClick={() => {
              setChoosing(false);
            }}
          >
            Cancel
          </button>
        </main>
      ) : (
        children
      )}
    </AuthSessionContext>
  );
}
