import { Link, Outlet } from 'react-router';
import { useAuthSession } from '../auth/AuthSession.ts';

export function Layout() {
  const { state, signOut } = useAuthSession();

  return (
    <>
      <header>
        <Link to="/" className="brand">
          VeriTier
        </Link>
        {state === 'signedIn' && (
          <button type="button" className="secondary" onClick={() => void signOut()}>
            Sign out
          </button>
        )}
      </header>
      <main>
        <Outlet />
      </main>
      <footer>
        <p>All data is synthetic. VeriTier is a portfolio project, not a compliance product.</p>
        <Link to="/privacy">Privacy notice</Link>
      </footer>
    </>
  );
}
