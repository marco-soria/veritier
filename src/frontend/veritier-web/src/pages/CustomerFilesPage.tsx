import { useCallback, useRef, type SubmitEvent } from 'react';
import { Link, useSearchParams } from 'react-router';
import { canPrepareFiles, useMyAccess } from '../access/MyAccess.tsx';
import type { GetAccessToken } from '../api/client.ts';
import { listCustomerFiles, type CustomerFileListItem } from '../api/customerFiles.ts';
import { useLoad } from '../api/useLoad.ts';
import { Button, buttonClass } from '../components/ui/Button.tsx';
import { Select } from '../components/ui/Select.tsx';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { PagedList } from '../components/PagedList.tsx';
import { Time } from '../components/Time.tsx';
import { labelFor, optionsFor, type ListName } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

/** A code from the address that the list does not have is no filter. */
const known = (list: ListName, code: FormDataEntryValue | null) =>
  optionsFor(list).find((option) => option.code === code)?.code;

const queryOf = (status?: string, tier?: string) =>
  new URLSearchParams({ ...(status && { status }), ...(tier && { tier }) }).toString();

export function CustomerFilesPage() {
  const [address, setAddress] = useSearchParams();
  const status = known('status', address.get('status'));
  const tier = known('dueDiligenceTier', address.get('tier'));
  const query = queryOf(status, tier);
  const apply = useRef<HTMLButtonElement>(null);

  const loadPage = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal, after?: string) =>
      listCustomerFiles(getAccessToken, signal, after, { status, tier }),
    [status, tier],
  );
  // The answer keeps its filters, so that it is never shown under others while the next one loads.
  const loadFirstPage = useCallback(
    async (getAccessToken: GetAccessToken, signal: AbortSignal) => ({
      query,
      result: await loadPage(getAccessToken, signal),
    }),
    [query, loadPage],
  );
  const [loaded, reload] = useLoad(loadFirstPage);
  const result = loaded?.query === query ? loaded.result : null;
  const page = result?.kind === 'ok' ? result.value : null;
  const canCreate = canPrepareFiles(useMyAccess());

  const applyFilters = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const chosen = queryOf(known('status', form.get('status')), known('dueDiligenceTier', form.get('tier')));
    if (chosen === query) {
      reload();
    } else {
      setAddress(chosen);
    }
  };

  return (
    <>
      <PageHeading>Customer files</PageHeading>
      {canCreate && (
        <p>
          <Link to="/customer-files/new" className={buttonClass()}>
            New file
          </Link>
        </p>
      )}
      <form
        method="post"
        aria-label="Filters"
        onSubmit={applyFilters}
        className="grid items-end gap-4 sm:grid-cols-[1fr_1fr_auto]"
      >
        {/* The keys bring the controls back to the address after Back. */}
        <Select
          key={`status ${query}`}
          name="status"
          label="Status"
          options={optionsFor('status')}
          defaultValue={status}
          emptyLabel="All"
        />
        <Select
          key={`tier ${query}`}
          name="tier"
          label="Tier"
          options={optionsFor('dueDiligenceTier')}
          defaultValue={tier}
          emptyLabel="All"
        />
        <div className="flex flex-wrap gap-3">
          <Button ref={apply} type="submit" variant="secondary">
            Apply
          </Button>
          {query && (
            <Button
              variant="secondary"
              onClick={() => {
                setAddress('');
                // This button goes away.
                apply.current?.focus();
              }}
            >
              Clear filters
            </Button>
          )}
        </div>
      </form>
      <p role="status">{page && summary(page.items.length, page.next !== null, query !== '')}</p>
      <LoadStatus
        result={result}
        loading="Loading customer files…"
        error="The customer files could not be loaded."
        onRetry={reload}
      />
      {page && page.items.length > 0 && (
        <PagedList
          key={query}
          firstPage={page}
          loadPage={loadPage}
          one="file"
          many="files"
          renderItem={(file) => <FileRow key={file.id} file={file} />}
        />
      )}
    </>
  );
}

function summary(count: number, hasMore: boolean, isFiltered: boolean): string {
  if (count === 0) {
    return isFiltered
      ? 'No customer files match these filters. Clear them to see every file.'
      : 'There are no customer files yet.';
  }

  return `${hasMore ? 'First ' : ''}${count.toString()} ${count === 1 ? 'file' : 'files'} shown.`;
}

function FileRow({ file }: { file: CustomerFileListItem }) {
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[2fr_1fr_2fr_2fr]">
      <Link to={`/customer-files/${file.id}`} className="min-w-0 wrap-break-word">
        {file.givenName} {file.familyName}
      </Link>
      <span>
        {labelFor('status', file.status)}
        {file.tier !== null && <strong className="block">{labelFor('dueDiligenceTier', file.tier)} tier</strong>}
      </span>
      <span className="text-ink-muted">
        Created <Time value={file.createdAt} />
      </span>
      <span className="text-ink-muted">
        Updated <Time value={file.updatedAt} />
      </span>
    </li>
  );
}
