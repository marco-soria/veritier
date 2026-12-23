import { useCallback, useEffect, useState } from 'react';
import { useAuthSession } from '../auth/AuthSession.ts';
import type { GetAccessToken } from './client.ts';

/**
 * Loads when the component appears and cancels when it goes away. Null while loading. Pass a stable function, and give
 * the component a key when what it loads can change.
 */
export function useLoad<T>(
  load: (getAccessToken: GetAccessToken, signal: AbortSignal) => Promise<T>,
): [result: T | null, reload: () => void] {
  const { getAccessToken } = useAuthSession();
  const [result, setResult] = useState<T | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    const request = new AbortController();
    void load(getAccessToken, request.signal).then((answer) => {
      if (!request.signal.aborted) {
        setResult(answer);
      }
    });
    return () => {
      request.abort();
    };
  }, [load, getAccessToken, attempt]);

  const reload = useCallback(() => {
    setResult(null);
    setAttempt((attempts) => attempts + 1);
  }, []);
  return [result, reload];
}
