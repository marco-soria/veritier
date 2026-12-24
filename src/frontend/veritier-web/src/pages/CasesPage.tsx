import { Link } from 'react-router';
import { listCases, type ReviewCaseListItem } from '../api/cases.ts';
import { hitsInWords } from '../cases/words.ts';
import { Time } from '../components/Time.tsx';
import { labelFor, optionsFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';
import { FindList, all, filterOf, oldestFirst } from '../lists/FindList.tsx';

const filters = [
  // The queue starts with the open cases, so an address without a known status shows those.
  {
    name: 'status',
    label: 'Status',
    options: [{ code: all, label: 'All' }, ...optionsFor('reviewCaseStatus')],
    start: 'Open',
  },
  filterOf('tier', 'Tier', optionsFor('dueDiligenceTier')),
  filterOf('hits', 'Hits', optionsFor('caseHits')),
];

export function CasesPage() {
  return (
    <>
      <PageHeading>Cases</PageHeading>
      <p>
        A submitted file has a case when a name on the screening list is close to the customer’s, or when its tier is
        Enhanced.
      </p>
      <FindList
        list="cases"
        load={listCases}
        filtersFor={() => filters}
        orderFor={() => oldestFirst}
        one="case"
        many="cases"
        nothing="There are no open cases."
        renderItem={(item) => <CaseRow key={item.id} item={item} />}
      />
    </>
  );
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
