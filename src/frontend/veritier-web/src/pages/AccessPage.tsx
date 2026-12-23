import { useEffect, useState } from 'react';
import { getMyAccess, type ApiFailure, type ApiResult, type MyAccess } from '../api/client.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

export function AccessPage() {
  const { getAccessToken, signIn } = useAuthSession();
  const [result, setResult] = useState<ApiResult<MyAccess> | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let current = true;
    void getMyAccess(getAccessToken).then((answer) => {
      if (current) {
        setResult(answer);
      }
    });
    return () => {
      current = false;
    };
  }, [getAccessToken, attempt]);

  const retry = () => {
    setResult(null);
    setAttempt(attempt + 1);
  };

  return (
    <>
      <PageHeading>Your access</PageHeading>
      <div role="status">
        {!result && <p>Loading your access…</p>}
        {result?.kind === 'ok' && <Access access={result.value} />}
        {result && result.kind !== 'ok' && <p>{messageFor(result)}</p>}
      </div>
      {result?.kind === 'signInAgain' && (
        <button type="button" onClick={() => void signIn()}>
          Sign in again
        </button>
      )}
      {(result?.kind === 'error' || result?.kind === 'tooManyRequests') && (
        <button type="button" onClick={retry}>
          Try again
        </button>
      )}
    </>
  );
}

function Access({ access }: { access: MyAccess }) {
  return (
    <>
      {access.isGuest ? (
        <p>Guest: read-only access</p>
      ) : (
        <>
          <p>{access.roles.length === 1 ? 'Your role:' : 'Your roles:'}</p>
          <ul>
            {access.roles.map((role) => (
              <li key={role}>{role}</li>
            ))}
          </ul>
        </>
      )}
      <p>The onboarding workbench comes in a later phase.</p>
    </>
  );
}

function messageFor(failure: ApiFailure): string {
  switch (failure.kind) {
    case 'signInAgain':
      return 'Your session is no longer valid.';
    case 'notAllowed':
      return 'Your account is not allowed to use VeriTier.';
    case 'tooManyRequests':
      return failure.retryAfterSeconds === null
        ? 'Too many requests. Wait a minute and try again.'
        : `Too many requests. Try again in ${failure.retryAfterSeconds.toString()} s.`;
    case 'error':
      return 'Your access could not be loaded.';
  }
}
