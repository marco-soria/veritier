import { Link } from 'react-router';
import { canPrepareFiles, useMyAccess } from '../access/MyAccess.tsx';
import {
  erasedName,
  isErased,
  listCustomerFiles,
  type CustomerFileListItem,
  type ErasedListItem,
} from '../api/customerFiles.ts';
import { Time } from '../components/Time.tsx';
import { buttonClass } from '../components/ui/Button.tsx';
import { labelFor, optionsFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';
import { FindList, filterOf, newestFirst } from '../lists/FindList.tsx';

/** No release writes these two yet. */
const notWritten = ['Closed', 'Erased'];

const filters = [
  filterOf(
    'status',
    'Status',
    optionsFor('status').filter(({ code }) => !notWritten.includes(code)),
  ),
  filterOf('tier', 'Tier', optionsFor('dueDiligenceTier')),
];

export function CustomerFilesPage() {
  const canCreate = canPrepareFiles(useMyAccess());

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
      <FindList
        list="customerFiles"
        load={listCustomerFiles}
        filtersFor={() => filters}
        orderFor={() => newestFirst}
        one="file"
        many="files"
        nothing="There are no customer files yet."
        renderItem={(file) => <FileRow key={file.id} file={file} />}
      />
    </>
  );
}

function FileRow({ file }: { file: CustomerFileListItem | ErasedListItem }) {
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[2fr_1fr_2fr_2fr]">
      <Link to={`/customer-files/${file.id}`} className="min-w-0 wrap-break-word">
        {isErased(file) ? erasedName(file) : `${file.givenName} ${file.familyName}`}
      </Link>
      <span>
        {labelFor('status', file.status)}
        {!isErased(file) && file.tier !== null && (
          <strong className="block">{labelFor('dueDiligenceTier', file.tier)} tier</strong>
        )}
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
