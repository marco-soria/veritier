import { Navigate } from 'react-router';
import { SignIn } from '../access/SignIn.tsx';
import { useAuthSession } from '../auth/AuthSession.ts';
import { Message } from '../components/ui/Message.tsx';
import { PageHeading } from '../layout/PageHeading.tsx';

export function HomePage() {
  const { state } = useAuthSession();

  if (state === 'loading') {
    return <p role="status">Loading…</p>;
  }

  if (state === 'signedIn') {
    return <Navigate to="/customer-files" replace />;
  }

  return (
    <>
      <PageHeading>Customer onboarding workbench</PageHeading>
      <p>
        VeriTier shows how a regulated team takes on an individual customer: screening, risk scoring that can be
        explained, approval by a second person and an audit trail that shows tampering.
      </p>
      <Message>All data is synthetic. There are no real customers and no real sanctions lists.</Message>
      <SignIn />
    </>
  );
}
