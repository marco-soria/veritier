import { useState } from 'react';
import { Link } from 'react-router';
import { canReadAudit, useMyAccess } from '../access/MyAccess.tsx';
import { listAuditEntries } from '../api/audit.ts';
import { useLoad } from '../api/useLoad.ts';
import { Check } from '../audit/Check.tsx';
import { Entry } from '../audit/Entry.tsx';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { PagedList } from '../components/PagedList.tsx';
import { PageHeading } from '../layout/PageHeading.tsx';

/** The api decides; this only explains. */
export function AuditPage() {
  const isAllowed = canReadAudit(useMyAccess());
  const [checks, setChecks] = useState(0);
  return (
    <>
      <PageHeading>Audit</PageHeading>
      {isAllowed ? (
        <>
          <p>Every change writes an entry in the audit trail, which the application never changes or deletes.</p>
          <Check
            onChecked={() => {
              setChecks((number) => number + 1);
            }}
          />
          {/* The key loads the list again after a check, which counts what was written since. */}
          <Trail key={checks} />
        </>
      ) : (
        <>
          <p>Only an admin can read the whole audit trail. The history of a file is on its own page.</p>
          <p>
            <Link to="/customer-files">All customer files</Link>
          </p>
        </>
      )}
    </>
  );
}

function Trail() {
  const [result, reload] = useLoad(listAuditEntries);
  return (
    <section className="space-y-4">
      <h2>All entries</h2>
      <LoadStatus
        result={result}
        loading="Loading the entries…"
        error="The entries could not be loaded."
        onRetry={reload}
      />
      {result?.kind === 'ok' &&
        (result.value.items.length === 0 ? (
          <p>There are no entries yet.</p>
        ) : (
          <>
            <p>The newest entry first.</p>
            <PagedList
              firstPage={result.value}
              loadPage={listAuditEntries}
              one="entry"
              many="entries"
              renderItem={(entry) => <Entry key={entry.sequence} entry={entry} isFull />}
            />
          </>
        ))}
    </section>
  );
}
