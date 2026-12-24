import { useCallback, type SubmitEvent } from 'react';
import { Link, useSearchParams } from 'react-router';
import { listCases, type ReviewCaseListItem } from '../api/cases.ts';
import type { GetAccessToken } from '../api/client.ts';
import { useLoad } from '../api/useLoad.ts';
import { hitsInWords } from '../cases/words.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { PagedList } from '../components/PagedList.tsx';
import { Time } from '../components/Time.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Select } from '../components/ui/Select.tsx';
import { labelFor, optionsFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

const all = 'All';
const open = 'Open';
const statuses = optionsFor('reviewCaseStatus');

/** The queue starts with the open cases, so an address without a known status shows those. */
const statusFrom = (code: string | null) =>
  code === all ? all : (statuses.find((option) => option.code === code)?.code ?? open);

export function CasesPage() {
  const [address, setAddress] = useSearchParams();
  const status = statusFrom(address.get('status'));

  const loadPage = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal, after?: string) =>
      listCases(getAccessToken, signal, after, status === all ? undefined : status),
    [status],
  );
  // The answer keeps its filter, so that it is never shown under another while the next one loads.
  const loadFirstPage = useCallback(
    async (getAccessToken: GetAccessToken, signal: AbortSignal) => ({
      status,
      result: await loadPage(getAccessToken, signal),
    }),
    [status, loadPage],
  );
  const [loaded, reload] = useLoad(loadFirstPage);
  const result = loaded?.status === status ? loaded.result : null;
  const page = result?.kind === 'ok' ? result.value : null;

  const applyFilter = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    const chosen = new FormData(event.currentTarget).get('status');
    const next = chosen === '' ? all : statusFrom(typeof chosen === 'string' ? chosen : null);
    if (next === status) {
      reload();
    } else {
      setAddress(next === open ? '' : `status=${next}`);
    }
  };

  return (
    <>
      <PageHeading>Cases</PageHeading>
      <p>
        A submitted file has a case when a name on the screening list is close to the customer’s, or when its tier is
        Enhanced.
      </p>
      <form
        method="post"
        aria-label="Filters"
        onSubmit={applyFilter}
        className="grid items-end gap-4 sm:grid-cols-[1fr_auto]"
      >
        {/* The key brings the control back to the address after Back. */}
        <Select
          key={status}
          name="status"
          label="Status"
          options={statuses}
          defaultValue={status === all ? '' : status}
          emptyLabel="All"
        />
        <div>
          <Button type="submit" variant="secondary">
            Apply
          </Button>
        </div>
      </form>
      <p role="status">{page && summary(page.items.length, page.next !== null, status)}</p>
      <LoadStatus result={result} loading="Loading cases…" error="The cases could not be loaded." onRetry={reload} />
      {page && page.items.length > 0 && (
        <PagedList
          key={status}
          firstPage={page}
          loadPage={loadPage}
          one="case"
          many="cases"
          renderItem={(item) => <CaseRow key={item.id} item={item} />}
        />
      )}
    </>
  );
}

function summary(count: number, hasMore: boolean, status: string): string {
  if (count === 0) {
    return status === all
      ? 'There are no cases yet.'
      : `There are no cases with the status "${labelFor('reviewCaseStatus', status)}".`;
  }

  return `${hasMore ? 'First ' : ''}${count.toString()} ${count === 1 ? 'case' : 'cases'} shown, the oldest first.`;
}

function CaseRow({ item }: { item: ReviewCaseListItem }) {
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[2fr_1fr_2fr_2fr]">
      <Link to={`/cases/${item.id}`} className="min-w-0 wrap-break-word">
        {item.givenName} {item.familyName}
      </Link>
      <span>
        {labelFor('reviewCaseStatus', item.status)}
        <span className="block text-ink-muted">File: {labelFor('status', item.fileStatus).toLowerCase()}</span>
      </span>
      <span>
        {hitsInWords(item.strongHits, item.weakHits)}
        <strong className="block">{labelFor('dueDiligenceTier', item.tier)} tier</strong>
      </span>
      <span className="text-ink-muted">
        Opened <Time value={item.openedAt} />
      </span>
    </li>
  );
}
