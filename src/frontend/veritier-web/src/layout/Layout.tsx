import { Link, Outlet } from 'react-router';
import { useAuthSession } from '../auth/AuthSession.ts';
import { Button } from '../components/Button.tsx';
import { ThemeButton } from './ThemeButton.tsx';

export function Layout() {
  const { state, signOut } = useAuthSession();

  return (
    <>
      <header className="mx-auto flex min-h-18 max-w-4xl flex-wrap items-center gap-x-6 gap-y-2 p-4">
        <Link to="/" className="text-xl font-bold no-underline">
          VeriTier
        </Link>
        <div className="ml-auto flex items-center gap-2">
          <ThemeButton />
          {state === 'signedIn' && (
            <Button variant="secondary" onClick={() => void signOut()}>
              Sign out
            </Button>
          )}
        </div>
      </header>
      <main>
        <Outlet />
      </main>
      <footer className="mx-auto mt-8 max-w-4xl space-y-2 border-t border-line p-4 text-ink-muted">
        <p>All data is synthetic. VeriTier is a portfolio project, not a compliance product.</p>
        <Link to="/privacy">Privacy notice</Link>
      </footer>
    </>
  );
}
