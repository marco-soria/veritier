import { useState } from 'react';
import { Link } from 'react-router';
import { listReviewFiles, type ReviewFile } from '../api/reviews.ts';
import { Time } from '../components/Time.tsx';
import { CompareWithList } from '../customerFiles/CompareWithList.tsx';
import { formatDate } from '../customerFiles/dates.ts';
import { labelFor, optionsFor } from '../customerFiles/labels.ts';
import { dueInWords } from '../customerFiles/reviewWords.ts';
import { PageHeading } from '../layout/PageHeading.tsx';
import { FindList, filterOf, newestFirst, oldestFirst } from '../lists/FindList.tsx';

const filters = [
  filterOf('status', 'Status', optionsFor('reviewStatus')),
  filterOf('tier', 'Tier', optionsFor('dueDiligenceTier')),
];

const orders = [
  { code: oldestFirst, label: 'Earliest first' },
  { code: newestFirst, label: 'Latest first' },
];

export function ReviewsPage() {
  // The list below was loaded before the comparison, so it is loaded again after it.
  const [comparisons, setComparisons] = useState(0);
  return (
    <>
      <PageHeading>Reviews</PageHeading>
      <p>
        Approved files with the date of their next review, and the files that are in review. After a review, a file that
        was submitted again is in <Link to="/decisions">Decisions</Link>, and one that was sent back for information is
        in <Link to="/customer-files?status=InformationRequested">Customer files</Link>.
      </p>
      <CompareWithList
        onCompared={() => {
          setComparisons((count) => count + 1);
        }}
      />
      <FindList
        key={comparisons}
        list="reviews"
        load={listReviewFiles}
        filtersFor={() => filters}
        orders={orders}
        orderFor={() => oldestFirst}
        one="file"
        many="files"
        nothing="There are no approved files and none in review."
        noteFor={({ nextDueOn }, isFiltered) =>
          nextDueOn
            ? `No review is due${isFiltered ? ' with this search' : ''}. The next one is due on ${formatDate(nextDueOn)}.`
            : null
        }
        renderItem={(file) => <ReviewRow key={file.id} file={file} />}
      />
    </>
  );
}

function ReviewRow({
  file: { id, givenName, familyName, tier, dueOn, daysUntilDue, startedAt, newHitsOnList },
}: {
  file: ReviewFile;
}) {
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[2fr_1fr_3fr]">
      <Link to={`/customer-files/${id}`} className="min-w-0 wrap-break-word">
        {givenName} {familyName}
      </Link>
      <strong>{labelFor('dueDiligenceTier', tier)} tier</strong>
      {startedAt === null ? (
        <span className={daysUntilDue <= 0 ? 'font-semibold' : 'text-ink-muted'}>
          {dueInWords(dueOn, daysUntilDue)}
          {newHitsOnList !== null && (
            <strong className="block text-ink">New hits on list version {newHitsOnList}</strong>
          )}
        </span>
      ) : (
        <span>
          In review since <Time value={startedAt} />
          <span className="block text-ink-muted">Its date was {formatDate(dueOn)}</span>
        </span>
      )}
    </li>
  );
}
