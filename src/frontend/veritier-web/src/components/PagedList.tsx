import { useEffect, useRef, useState, type ReactNode } from 'react';
import type { ApiFailure, ApiResult, GetAccessToken, NotFound } from '../api/client.ts';
import { useOutage } from '../api/outage.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from './LoadStatus.tsx';
import { Button } from './ui/Button.tsx';

interface Page<T> {
  items: T[];
  /** The cursor of the next page; null on the last one. */
  next: string | null;
}

interface PagedListProps<T> {
  firstPage: Page<T>;
  loadPage: (
    getAccessToken: GetAccessToken,
    signal: AbortSignal,
    after: string,
  ) => Promise<ApiResult<Page<T>, NotFound>>;
  one: string;
  many: string;
  /** A list item with a key. */
  renderItem: (item: T) => ReactNode;
  /** For a list that says itself how many are shown. */
  onShown?: (count: number, hasMore: boolean) => void;
}

/** Shows the first page and adds the next ones on request. */
export function PagedList<T>({ firstPage, loadPage, one, many, renderItem, onShown }: PagedListProps<T>) {
  const { getAccessToken } = useAuthSession();
  const [{ items, next }, setLoaded] = useState(firstPage);
  const [isLoading, setIsLoading] = useState(false);
  const [failure, setFailure] = useState<ApiFailure | null>(null);
  const [added, setAdded] = useState(0);
  const isOutage = useOutage() !== 'none';
  const request = useRef<AbortController>(null);
  const end = useRef<HTMLParagraphElement>(null);
  const hasEnded = added > 0 && next === null;

  useEffect(
    () => () => {
      request.current?.abort();
    },
    [],
  );

  // The button that had the focus is gone after the last page. Its replacement is in the same place.
  useEffect(() => {
    if (hasEnded) {
      end.current?.focus({ preventScroll: true });
    }
  }, [hasEnded]);

  const showMore = async () => {
    if (isLoading || next === null) {
      return;
    }

    const { signal } = (request.current = new AbortController());
    setIsLoading(true);
    setFailure(null);
    setAdded(0);
    const result = await loadPage(getAccessToken, signal, next);
    if (signal.aborted) {
      return;
    }

    setIsLoading(false);
    if (result.kind === 'ok') {
      setLoaded({ items: [...items, ...result.value.items], next: result.value.next });
      setAdded(result.value.items.length);
      onShown?.(items.length + result.value.items.length, result.value.next !== null);
    } else {
      setFailure(result.kind === 'notFound' ? { kind: 'error' } : result);
    }
  };

  return (
    <>
      <ul className="divide-y divide-line border-y border-line">{items.map(renderItem)}</ul>
      <p role="status">{isLoading && !isOutage && `Loading more ${many}…`}</p>
      {/* Announced here only when nothing else says it. */}
      <p role={onShown ? undefined : 'status'}>
        {added > 0 && `${added.toString()} more ${added === 1 ? one : many} shown.`}
      </p>
      {failure && (
        <LoadStatus
          result={failure}
          loading=""
          error={`The next ${many} could not be loaded.`}
          onRetry={() => void showMore()}
        />
      )}
      {next !== null && !failure && (
        <Button variant="secondary" aria-disabled={isLoading} onClick={() => void showMore()}>
          Show more
        </Button>
      )}
      {hasEnded && (
        <p ref={end} tabIndex={-1}>
          These are all the {many}.
        </p>
      )}
    </>
  );
}
