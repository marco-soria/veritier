import { useCallback } from 'react';
import { Link, useParams } from 'react-router';
import type { GetAccessToken } from '../api/client.ts';
import { listScreeningEntries, type ScreeningEntry } from '../api/screeningLists.ts';
import { useLoad } from '../api/useLoad.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { PagedList } from '../components/PagedList.tsx';
import { formatDate } from '../customerFiles/dates.ts';
import { countryName, labelFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

export function ScreeningListPage() {
  const { id = '' } = useParams();
  return <Entries key={id} id={id} />;
}

function Entries({ id }: { id: string }) {
  const load = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal, after?: string) =>
      listScreeningEntries(id, getAccessToken, signal, after),
    [id],
  );
  const [result, reload] = useLoad(load);

  if (result?.kind === 'notFound') {
    return (
      <>
        <PageHeading>Screening list not found</PageHeading>
        <p>
          There is no screening list at this address. <Link to="/screening-lists">All screening lists</Link>
        </p>
      </>
    );
  }

  const page = result?.kind === 'ok' ? result.value : null;
  return (
    <>
      <PageHeading title="Screening list">
        {page ? `Screening list, version ${page.list.number.toString()}` : 'Screening list'}
      </PageHeading>
      {page && (
        <p>
          Edition {page.list.edition}, {page.list.entryCount} entries. Every name on this list is invented.
        </p>
      )}
      <LoadStatus
        result={result}
        loading="Loading the screening list…"
        error="The screening list could not be loaded."
        onRetry={reload}
      />
      {page && (
        <PagedList
          firstPage={page}
          loadPage={load}
          one="entry"
          many="entries"
          renderItem={(entry) => <EntryRow key={entry.reference} entry={entry} />}
        />
      )}
      <p>
        <Link to="/screening-lists">All screening lists</Link>
      </p>
    </>
  );
}

function EntryRow({ entry }: { entry: ScreeningEntry }) {
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[1fr_3fr_2fr]">
      <span className="text-ink-muted">{entry.reference}</span>
      <span className="min-w-0 wrap-break-word">
        <strong>{entry.name}</strong>
        {entry.otherNames.length > 0 && <span className="block">Also: {entry.otherNames.join('; ')}</span>}
      </span>
      <span>{labelFor('screeningEntryKind', entry.kind)}</span>
      <span className="text-ink-muted sm:col-span-2 sm:col-start-2">
        {entry.dateOfBirth ? (
          <>
            Born <time dateTime={entry.dateOfBirth}>{formatDate(entry.dateOfBirth)}</time>
          </>
        ) : (
          'Date of birth unknown'
        )}
        {', '}
        {entry.nationalities.length > 0 ? entry.nationalities.map(countryName).join(' and ') : 'nationality unknown'}
      </span>
    </li>
  );
}
