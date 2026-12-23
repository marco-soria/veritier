import { Link, Outlet } from 'react-router';
import { PageHeading } from '../layout/PageHeading.tsx';
import { canPrepareFiles, useMyAccess } from './MyAccess.tsx';

/** The routes that write. The api decides; this only explains. */
export function PrepareRoutes() {
  if (canPrepareFiles(useMyAccess())) {
    return <Outlet />;
  }

  return (
    <>
      <PageHeading>Read-only access</PageHeading>
      <p>Only an analyst or a reviewer can create and edit customer files.</p>
      <p>
        <Link to="/customer-files">All customer files</Link>
      </p>
    </>
  );
}
