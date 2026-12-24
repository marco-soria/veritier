import { useCallback } from 'react';
import { listTimeline } from '../api/audit.ts';
import type { GetAccessToken } from '../api/client.ts';
import { useLoad } from '../api/useLoad.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { PagedList } from '../components/PagedList.tsx';
import { Entry } from './Entry.tsx';

/** What happened to a file and to its cases, from the audit trail. */
export function History({ fileId, isErased = false }: { fileId: string; isErased?: boolean }) {
  const load = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal, after?: string) =>
      listTimeline(fileId, getAccessToken, signal, after),
    [fileId],
  );
  const [result, reload] = useLoad(load);

  return (
    <section className="space-y-2">
      <h2>History</h2>
      <LoadStatus
        result={result?.kind === 'notFound' ? { kind: 'error' } : result}
        loading="Loading the history…"
        error="The history could not be loaded."
        onRetry={reload}
      />
      {result?.kind === 'ok' &&
        (result.value.items.length === 0 ? (
          <p>There are no entries.</p>
        ) : (
          <>
            <p>The oldest entry first.</p>
            <PagedList
              firstPage={result.value}
              loadPage={load}
              one="entry"
              many="entries"
              renderItem={(entry) => <Entry key={entry.sequence} entry={entry} hasCases={!isErased} />}
            />
          </>
        ))}
    </section>
  );
}
