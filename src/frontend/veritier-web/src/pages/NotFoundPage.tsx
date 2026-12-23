import { Link } from 'react-router';
import { PageHeading } from '../layout/PageHeading.tsx';

export function NotFoundPage() {
  return (
    <>
      <PageHeading>Page not found</PageHeading>
      <p>
        There is nothing at this address. <Link to="/">Go to the start page</Link>
      </p>
    </>
  );
}
