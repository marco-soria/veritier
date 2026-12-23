import { Link } from 'react-router';
import { canPrepareFiles, useMyAccess } from '../access/MyAccess.tsx';
import { listCustomerFiles, type CustomerFileListItem } from '../api/customerFiles.ts';
import { useLoad } from '../api/useLoad.ts';
import { buttonClass } from '../components/ui/Button.tsx';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { PagedList } from '../components/PagedList.tsx';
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
      {result?.kind === 'ok' && !isEmpty && (
        <PagedList
          firstPage={result.value}
          loadPage={listCustomerFiles}
          one="file"
          many="files"
          renderItem={(file) => <FileRow key={file.id} file={file} />}
        />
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
