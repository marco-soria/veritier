import { Outlet } from 'react-router';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { PageHeading } from '../layout/PageHeading.tsx';
import { useAccessState } from './MyAccess.tsx';
import { SignIn } from './SignIn.tsx';

/** The routes for signed-in users. A visitor gets the sign-in prompt, and comes back to the same page (ADR-0007). */
export function SignedInRoutes() {
  switch (useAuthSession().state) {
    case 'loading':
      return <p role="status">Loading…</p>;
    case 'signedOut':
      return (
        <>
          <PageHeading>Sign in to continue</PageHeading>
          <p>This page is for signed-in users.</p>
          <SignIn />
        </>
      );
    case 'signedIn':
      return <WithAccess />;
  }
}

function WithAccess() {
  const { result, reload } = useAccessState();
  if (result?.kind === 'ok') {
    return <Outlet />;
  }

  return (
    <>
      {result && <PageHeading>Your access</PageHeading>}
      <LoadStatus
        result={result}
        loading="Loading your access…"
        error="Your access could not be loaded."
        onRetry={reload}
      />
    </>
  );
}
