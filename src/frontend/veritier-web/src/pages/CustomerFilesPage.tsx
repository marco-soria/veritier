import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router';
import { canPrepareFiles, useMyAccess } from '../access/MyAccess.tsx';
import type { ApiFailure } from '../api/client.ts';
import { listCustomerFiles, type CustomerFileListItem, type CustomerFilePage } from '../api/customerFiles.ts';
import { useLoad } from '../api/useLoad.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { Button, buttonClass } from '../components/ui/Button.tsx';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Time } from '../components/Time.tsx';
import { labelFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

const loadFirstPage = (...[getAccessToken, signal]: Parameters<typeof listCustomerFiles>) =>
  listCustomerFiles(getAccessToken, signal);

export function CustomerFilesPage() {
  const [result, reload] = useLoad(loadFirstPage);
  const canCreate = canPrepareFiles(useMyAccess());
  const isEmpty = result?.kind === 'ok' && result.value.items.length === 0;

  return (
    <>
      <PageHeading>Customer files</PageHeading>
      {isEmpty && <p>There are no customer files yet.</p>}
      {canCreate && (
        <p>
          <Link to="/customer-files/new" className={buttonClass()}>
            New file
          </Link>
        </p>
      )}
      <LoadStatus
        result={result}
        loading="Loading customer files…"
        error="The customer files could not be loaded."
        onRetry={reload}
      />
      {result?.kind === 'ok' && !isEmpty && <FileList firstPage={result.value} />}
    </>
  );
}

function FileList({ firstPage }: { firstPage: CustomerFilePage }) {
  const { getAccessToken } = useAuthSession();
  const [{ items, next }, setLoaded] = useState(firstPage);
  const [isLoading, setIsLoading] = useState(false);
  const [failure, setFailure] = useState<ApiFailure | null>(null);
  const [added, setAdded] = useState(0);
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
    const result = await listCustomerFiles(getAccessToken, signal, next);
    if (signal.aborted) {
      return;
    }

    setIsLoading(false);
    if (result.kind === 'ok') {
      setLoaded({ items: [...items, ...result.value.items], next: result.value.next });
      setAdded(result.value.items.length);
    } else {
      setFailure(result);
    }
  };

  return (
    <>
      <ul className="divide-y divide-line border-y border-line">
        {items.map((file) => (
          <FileRow key={file.id} file={file} />
        ))}
      </ul>
      <p role="status">
        {isLoading && 'Loading more files…'}
        {added > 0 && `${added.toString()} more ${added === 1 ? 'file' : 'files'} shown.`}
      </p>
      {failure && (
        <LoadStatus
          result={failure}
          loading=""
          error="The next files could not be loaded."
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
          These are all the files.
        </p>
      )}
    </>
  );
}

function FileRow({ file }: { file: CustomerFileListItem }) {
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[2fr_1fr_2fr_2fr]">
      <Link to={`/customer-files/${file.id}`} className="min-w-0 wrap-break-word">
        {file.givenName} {file.familyName}
      </Link>
      <span>{labelFor('status', file.status)}</span>
      <span className="text-ink-muted">
        Created <Time value={file.createdAt} />
      </span>
      <span className="text-ink-muted">
        Updated <Time value={file.updatedAt} />
      </span>
    </li>
  );
}
