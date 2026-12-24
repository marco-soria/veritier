import type { ApiFailure } from '../api/client.ts';
import { useOutage } from '../api/outage.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { Button } from './ui/Button.tsx';

interface LoadStatusProps {
  /** Null while loading. */
  result: ApiFailure | { kind: 'ok' } | { kind: 'notFound' } | null;
  loading: string;
  /** What to say about a failure without a known reason. */
  error: string;
  onRetry: () => void;
  retry?: string;
}

/** The states of a request that has nothing to show yet, or failed. */
export function LoadStatus({ result, loading, error, onRetry, retry = 'Try again' }: LoadStatusProps) {
  const isOutage = useOutage() !== 'none';
  const { signIn } = useAuthSession();
  const failure = result && result.kind !== 'ok' && result.kind !== 'notFound' ? result : null;

  return (
    <>
      <div role="status">
        {!result && !isOutage && <p>{loading}</p>}
        {failure && <p>{messageFor(failure, error)}</p>}
      </div>
      {/* The page says once why. */}
      {!result && isOutage && <p>Not loaded yet.</p>}
      {failure?.kind === 'signInAgain' && <Button onClick={() => void signIn()}>Sign in again</Button>}
      {(failure?.kind === 'error' || failure?.kind === 'tooManyRequests') && <Button onClick={onRetry}>{retry}</Button>}
      {failure?.kind === 'unavailable' && <Button onClick={onRetry}>Send again</Button>}
    </>
  );
}

export function messageFor(failure: ApiFailure, error: string): string {
  switch (failure.kind) {
    case 'signInAgain':
      return 'Your session is no longer valid.';
    case 'notAllowed':
      return 'Your account is not allowed to use VeriTier.';
    case 'tooManyRequests':
      return failure.retryAfterSeconds === null
        ? 'Too many requests. Wait a minute and try again.'
        : `Too many requests. Try again in ${failure.retryAfterSeconds.toString()} s.`;
    // Only of a write.
    case 'unavailable':
      return 'VeriTier cannot be reached now. It may have been saved.';
    case 'error':
      return error;
  }
}
