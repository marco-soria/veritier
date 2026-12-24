import { Link, NavLink, Outlet } from 'react-router';
import { canReadAudit, canRunRetention, MyAccessProvider, useKnownAccess } from '../access/MyAccess.tsx';
import { useAuthSession } from '../auth/AuthSession.ts';
import { OutageMessage } from '../components/OutageMessage.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Monogram } from './Monogram.tsx';
import { ThemeButton } from './ThemeButton.tsx';

const navLinkClass =
  'inline-flex min-h-11 items-center border-b-2 border-transparent no-underline aria-[current=page]:border-accent aria-[current=page]:font-semibold';

export function Layout() {
  const { state, signOut } = useAuthSession();

  return (
    <MyAccessProvider>
      <header className="mx-auto flex min-h-18 max-w-6xl flex-wrap items-center gap-x-6 gap-y-2 p-4">
        <Link to="/" className="inline-flex min-h-11 items-center text-xl font-bold no-underline">
          <span className="inline-flex items-baseline gap-2">
            <Monogram />
            <span className="text-ink">VeriTier</span>
          </span>
        </Link>
        {/* The links wrap among themselves, so that they never push the buttons to another line. */}
        {state === 'signedIn' && (
          <nav
            aria-label="Main"
            className="order-last flex w-full flex-wrap gap-x-6 lg:order-none lg:w-auto lg:min-w-0 lg:flex-1"
          >
            <NavLink to="/customer-files" className={navLinkClass}>
              Customer files
            </NavLink>
            <NavLink to="/cases" className={navLinkClass}>
              Cases
            </NavLink>
            <NavLink to="/decisions" className={navLinkClass}>
              Decisions
            </NavLink>
            <NavLink to="/reviews" className={navLinkClass}>
              Reviews
            </NavLink>
            <NavLink to="/screening-lists" className={navLinkClass}>
              Screening lists
            </NavLink>
            <AdminLinks />
            <NavLink to="/access" className={navLinkClass}>
              Your access
            </NavLink>
          </nav>
        )}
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
        <OutageMessage />
        <Outlet />
      </main>
      <footer className="mx-auto mt-8 max-w-4xl space-y-2 border-t border-line p-4 text-ink-muted">
        <p>All data is synthetic. VeriTier is a portfolio project, not a compliance product.</p>
        <Link to="/privacy">Privacy notice</Link>
      </footer>
    </MyAccessProvider>
  );
}

function AdminLinks() {
  const access = useKnownAccess();
  return (
    access && (
      <>
        {canRunRetention(access) && (
          <NavLink to="/retention" className={navLinkClass}>
            Retention
          </NavLink>
        )}
        {canReadAudit(access) && (
          <NavLink to="/audit" className={navLinkClass}>
            Audit
          </NavLink>
        )}
      </>
    )
  );
}
