import { useCallback, type SubmitEvent } from 'react';
import { Link, useSearchParams } from 'react-router';
import type { GetAccessToken } from '../api/client.ts';
import { listWaitingFiles, type WaitingFile } from '../api/decisions.ts';
import { useLoad } from '../api/useLoad.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { PagedList } from '../components/PagedList.tsx';
import { Time } from '../components/Time.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Select } from '../components/ui/Select.tsx';
import { labelFor, optionsFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

const tiers = optionsFor('dueDiligenceTier');

/** A code that the list does not have is no filter. */
const known = (code: FormDataEntryValue | null) => tiers.find((option) => option.code === code)?.code ?? '';

export function DecisionsPage() {
  const [address, setAddress] = useSearchParams();
  const tier = known(address.get('tier'));

  const loadPage = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal, after?: string) =>
      listWaitingFiles(getAccessToken, signal, after, tier),
    [tier],
  );
  // The answer keeps its filter, so that it is never shown under another while the next one loads.
  const loadFirstPage = useCallback(
    async (getAccessToken: GetAccessToken, signal: AbortSignal) => ({
      tier,
      result: await loadPage(getAccessToken, signal),
    }),
    [tier, loadPage],
  );
  const [loaded, reload] = useLoad(loadFirstPage);
  const result = loaded?.tier === tier ? loaded.result : null;
  const page = result?.kind === 'ok' ? result.value : null;

  const applyFilter = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    const next = known(new FormData(event.currentTarget).get('tier'));
    if (next === tier) {
      reload();
    } else {
      setAddress(next && `tier=${next}`);
    }
  };

  return (
    <>
      <PageHeading>Decisions</PageHeading>
      <p>
        These files wait for a decision: they were submitted, and their case is finished if they needed one. Nobody
        decides on a file that they prepared or whose case they worked on.
      </p>
      <form
        method="post"
        aria-label="Filters"
        onSubmit={applyFilter}
        className="grid items-end gap-4 sm:grid-cols-[1fr_auto]"
      >
        {/* The key brings the control back to the address after Back. */}
        <Select key={tier} name="tier" label="Tier" options={tiers} defaultValue={tier} emptyLabel="All" />
        <div>
          <Button type="submit" variant="secondary">
            Apply
          </Button>
        </div>
      </form>
      <p role="status">{page && summary(page.items.length, page.next !== null, tier)}</p>
      <LoadStatus
        result={result}
        loading="Loading the files…"
        error="The files could not be loaded."
        onRetry={reload}
      />
      {page && page.items.length > 0 && (
        <PagedList
          key={tier}
          firstPage={page}
          loadPage={loadPage}
          one="file"
          many="files"
          renderItem={(file) => <WaitingRow key={file.id} file={file} />}
        />
      )}
    </>
  );
}

function summary(count: number, hasMore: boolean, tier: string): string {
  if (count === 0) {
    return tier
      ? `No file with the tier "${labelFor('dueDiligenceTier', tier)}" waits for a decision.`
      : 'No file waits for a decision.';
  }

  return `${hasMore ? 'First ' : ''}${count.toString()} ${count === 1 ? 'file' : 'files'} shown, the oldest submission first.`;
}

function WaitingRow({ file }: { file: WaitingFile }) {
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[2fr_1fr_2fr_2fr]">
      <Link to={`/customer-files/${file.id}`} className="min-w-0 wrap-break-word">
        {file.givenName} {file.familyName}
      </Link>
      <strong>{labelFor('dueDiligenceTier', file.tier)} tier</strong>
      <span>
        {file.caseOutcome === null
          ? 'No case'
          : `Case: ${labelFor('reviewCaseStatus', file.caseOutcome).toLowerCase()}`}
      </span>
      <span className="text-ink-muted">
        Submitted <Time value={file.submittedAt} />
      </span>
    </li>
  );
}
