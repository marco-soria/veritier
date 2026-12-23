import { useMemo, useState, type ReactNode } from 'react';
import { Button } from '../components/ui/Button.tsx';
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
  const [identity, setIdentity] = useState<{ user: string; token: string } | null>(null);
  const [choosing, setChoosing] = useState(false);
  const [signInFailed, setSignInFailed] = useState(false);

  const session = useMemo<AuthSession>(
    () => ({
      state: identity ? 'signedIn' : 'signedOut',
      userKey: identity?.user ?? null,
      signInFailed,
      signIn: () => {
        setChoosing(true);
        return Promise.resolve();
      },
      signOut: () => {
        setIdentity(null);
        return Promise.resolve();
      },
      getAccessToken: () => (identity ? Promise.resolve(identity.token) : Promise.reject(new SignInRequiredError())),
    }),
    [identity, signInFailed],
  );

  const choose = async (user: string) => {
    try {
      setIdentity({ user, token: await requestToken(user) });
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
          <ul className="grid gap-3">
            {identities.map(({ user, label }) => (
              <li key={user} className="grid">
                <Button onClick={() => void choose(user)}>{label}</Button>
              </li>
            ))}
          </ul>
          <Button
            variant="secondary"
            onClick={() => {
              setChoosing(false);
            }}
          >
            Cancel
          </Button>
        </main>
      ) : (
        children
      )}
    </AuthSessionContext>
  );
}
