import { useAuthSession } from '../auth/AuthSession.ts';
import { PageHeading } from '../layout/PageHeading.tsx';
import { AccessPage } from './AccessPage.tsx';

export function HomePage() {
  const { state, signIn, signInFailed } = useAuthSession();

  if (state === 'loading') {
    return <p role="status">Loading…</p>;
  }

  if (state === 'signedIn') {
    return <AccessPage />;
  }

  return (
    <>
      <PageHeading>Customer onboarding workbench</PageHeading>
      <p>
        VeriTier shows how a regulated team takes on an individual customer: screening, risk scoring that can be
        explained, approval by a second person and an audit trail that shows tampering.
      </p>
      <p className="notice">All data is synthetic. There are no real customers and no real sanctions lists.</p>
      {signInFailed && <p role="alert">Sign-in did not finish. Try again.</p>}
      <button type="button" onClick={() => void signIn()}>
        Sign in
      </button>
    </>
  );
}
