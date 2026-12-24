import type { ReviewCaseHit } from '../api/cases.ts';
import type { ApiFailure } from '../api/client.ts';
import type { CustomerFile } from '../api/customerFiles.ts';
import type { DecisionOption, PastDecision } from '../api/decisions.ts';
import { Finding } from '../cases/Finding.tsx';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Time } from '../components/Time.tsx';
import { Message } from '../components/ui/Message.tsx';
import { formatDate } from './dates.ts';
import { DecideFile } from './DecideFile.tsx';
import { refusalInWords, stateAfter } from './decisionWords.ts';
import { labelFor } from './labels.ts';
import type { DecisionFacts } from './useDecisionFacts.ts';

interface DecisionProps {
  file: CustomerFile;
  /** Null while loading. */
  facts: DecisionFacts | ApiFailure | null;
  onRetry: () => void;
  onDecided: (file: CustomerFile) => void;
  onLoadCurrent: () => void;
}

/** What was found, what the user can decide or why not, and what was decided before. */
export function Decision({ file, facts, onRetry, onDecided, onLoadCurrent }: DecisionProps) {
  return (
    <section className="space-y-4">
      <h2>Decision</h2>
      <LoadStatus
        result={facts}
        loading="Loading the decision…"
        error="The decision could not be loaded."
        onRetry={onRetry}
      />
      {facts?.kind === 'ok' && (
        <>
          {file.status === 'Submitted' ? (
            <>
              {facts.hits && <Findings hits={facts.hits} />}
              {reasonsWhyNot(facts.options).map((reason) => (
                <p key={reason}>{reason}</p>
              ))}
              <DecideFile
                file={file}
                options={facts.options}
                unclear={(facts.hits ?? []).filter(({ finding }) => finding === 'Unclear').map((hit) => hit.reference)}
                onDecided={onDecided}
                onLoadCurrent={onLoadCurrent}
              />
            </>
          ) : (
            <StateInWords file={file} />
          )}
          {facts.decisions.length > 0 && <PastDecisions decisions={facts.decisions} />}
        </>
      )}
    </section>
  );
}

/** Each sentence once: most refusals are the same for every decision. */
const reasonsWhyNot = (options: DecisionOption[]) => [
  ...new Set(options.flatMap(({ refusal }) => (refusal === null ? [] : [refusalInWords(refusal)]))),
];

/** What needs the most attention first. A finding of a newer release comes before all. */
const attention = ['Unclear', 'ConfirmedMatch', 'FalsePositive'];

function Findings({ hits }: { hits: ReviewCaseHit[] }) {
  if (hits.length === 0) {
    return <p>The case is finished. It had no hits to say anything about.</p>;
  }

  const position = ({ finding }: ReviewCaseHit) => attention.indexOf(finding ?? '');
  return (
    <>
      <h3 className="font-semibold">What the case found</h3>
      <ul className="divide-y divide-line border-y border-line">
        {hits
          .toSorted((one, other) => position(one) - position(other))
          .map((hit) => (
            <li key={hit.reference} className="py-3">
              <p>
                {hit.reference}, {labelFor('screeningEntryKind', hit.kind).toLowerCase()}: <Finding hit={hit} />
              </p>
            </li>
          ))}
      </ul>
    </>
  );
}

/** Stands before "Edit" and "Submit again". The reason arrives with the decisions. */
export function InformationRequested({ facts }: Pick<DecisionProps, 'facts'>) {
  const reason = facts?.kind === 'ok' ? facts.decisions[0]?.reason : null;
  return (
    <Message>
      <p className="font-semibold">
        More information was requested{reason != null && `: ${labelFor('decisionReason', reason).toLowerCase()}`}.
      </p>
      <p>An analyst or a reviewer corrects the file and submits it again. Until then nobody can decide on it.</p>
    </Message>
  );
}

/** A request for information and a review are at the top of the page. */
function StateInWords({ file }: { file: CustomerFile }) {
  switch (file.status) {
    case 'Approved':
      return (
        <p>
          <strong>Approved.</strong>
        </p>
      );
    case 'Rejected':
      return (
        <p>
          <strong>Rejected.</strong> This is final.
        </p>
      );
    case 'Closed':
      return (
        <p>
          <strong>Closed.</strong> The relationship with the customer ended. This is final.
        </p>
      );
    default:
      return null;
  }
}

function PastDecisions({ decisions }: { decisions: PastDecision[] }) {
  return (
    <>
      <h3 className="font-semibold">Decisions on this file, the newest first</h3>
      <ul className="divide-y divide-line border-y border-line">
        {decisions.map(({ kind, reason, statement, decidedAt, byYou, nextReviewOn }) => (
          <li key={decidedAt} className="space-y-1 py-3">
            <p>
              <strong>{labelFor('status', stateAfter(kind))}</strong>
              {reason !== null && `: ${labelFor('decisionReason', reason).toLowerCase()}`}
            </p>
            {statement && <p>With the statement that the unclear hits are other people.</p>}
            {nextReviewOn !== null && <p>Next review on {formatDate(nextReviewOn)}.</p>}
            <p className="text-ink-muted">
              <Time value={decidedAt} /> {byYou ? 'by you' : 'by somebody else'}
            </p>
          </li>
        ))}
      </ul>
    </>
  );
}
