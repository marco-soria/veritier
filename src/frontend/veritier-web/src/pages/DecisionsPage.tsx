import { Link } from 'react-router';
import { listDecisionFiles, type DecisionFile } from '../api/decisions.ts';
import { Time } from '../components/Time.tsx';
import { formatDate } from '../customerFiles/dates.ts';
import { stateAfter } from '../customerFiles/decisionWords.ts';
import { labelFor, optionsFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';
import { FindList, filterOf, newestFirst, oldestFirst } from '../lists/FindList.tsx';

const waiting = 'Waiting';
const state = { name: 'state', label: 'Status', options: optionsFor('decisionState'), start: waiting };
const tier = filterOf('tier', 'Tier', optionsFor('dueDiligenceTier'));
const ending = filterOf('ending', 'Case', optionsFor('caseEnding'));

const isWaiting = (chosen: Record<string, string>) => (chosen.state ?? waiting) === waiting;

export function DecisionsPage() {
  return (
    <>
      <PageHeading>Decisions</PageHeading>
      <p>
        A file waits for a decision when it was submitted and its case is finished, if it needed one. Nobody decides on
        a file that they prepared or whose case they worked on.
      </p>
      <FindList
        list="decisions"
        load={listDecisionFiles}
        filtersFor={(chosen) => (isWaiting(chosen) ? [state, tier, ending] : [state, tier])}
        orderFor={(chosen) => (isWaiting(chosen) ? oldestFirst : newestFirst)}
        one="file"
        many="files"
        nothing="No file waits for a decision."
        renderItem={(file) => <DecisionRow key={file.id} file={file} />}
      />
    </>
  );
}

function DecisionRow({
  file: { id, givenName, familyName, tier, caseOutcome, submittedAt, decision },
}: {
  file: DecisionFile;
}) {
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[2fr_1fr_2fr_2fr]">
      <Link to={`/customer-files/${id}`} className="min-w-0 wrap-break-word">
        {givenName} {familyName}
      </Link>
      <strong>{labelFor('dueDiligenceTier', tier)} tier</strong>
      {decision ? (
        <>
          <span>
            {labelFor('status', stateAfter(decision.kind))}
            {decision.reason !== null && `: ${labelFor('decisionReason', decision.reason).toLowerCase()}`}
            {decision.nextReviewOn !== null && (
              <span className="block text-ink-muted">Next review on {formatDate(decision.nextReviewOn)}</span>
            )}
          </span>
          <span className="text-ink-muted">
            Decided <Time value={decision.decidedAt} /> {decision.byYou ? 'by you' : 'by somebody else'}
          </span>
        </>
      ) : (
        <>
          <span>
            {caseOutcome === null ? 'No case' : `Case: ${labelFor('reviewCaseStatus', caseOutcome).toLowerCase()}`}
          </span>
          <span className="text-ink-muted">
            Submitted <Time value={submittedAt} />
          </span>
        </>
      )}
    </li>
  );
}
