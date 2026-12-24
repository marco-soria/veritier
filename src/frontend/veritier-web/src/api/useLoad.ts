import { useCallback, useEffect, useState } from 'react';
import { useAuthSession } from '../auth/AuthSession.ts';
import type { GetAccessToken } from './client.ts';
import { useOutage } from './outage.ts';

/**
 * Loads when the component appears and cancels when it goes away. Null while loading. Pass a stable function, and give
 * the component a key when what it loads can change. `refresh` is a reload that nothing was changed before: while VeriTier cannot be
 * reached it gives the result of before.
 */
export function useLoad<T>(
  load: (getAccessToken: GetAccessToken, signal: AbortSignal) => Promise<T>,
): [result: T | null, reload: () => void, refresh: () => void] {
  const { getAccessToken } = useAuthSession();
  const isOutage = useOutage() !== 'none';
  const [{ result, before }, setLoaded] = useState<{ result: T | null; before: T | null }>({
    result: null,
    before: null,
  });
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    const request = new AbortController();
    void load(getAccessToken, request.signal).then((answer) => {
      if (!request.signal.aborted) {
        setLoaded({ result: answer, before: null });
      }
    });
    return () => {
      request.abort();
    };
  }, [load, getAccessToken, attempt]);

  const reload = useCallback(() => {
    setLoaded({ result: null, before: null });
    setAttempt((attempts) => attempts + 1);
  }, []);
  const refresh = useCallback(() => {
    setLoaded((loaded) => ({ result: null, before: loaded.result ?? loaded.before }));
    setAttempt((attempts) => attempts + 1);
  }, []);
  return [result ?? (isOutage ? before : null), reload, refresh];
}
