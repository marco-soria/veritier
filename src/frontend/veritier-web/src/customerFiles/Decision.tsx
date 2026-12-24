import { useCallback } from 'react';
import type { GetAccessToken } from '../api/client.ts';
import type { CustomerFile } from '../api/customerFiles.ts';
import { getDecisionOptions, listDecisions, type DecisionOption, type PastDecision } from '../api/decisions.ts';
import { useLoad } from '../api/useLoad.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Time } from '../components/Time.tsx';
import { Message } from '../components/ui/Message.tsx';
import { formatDate } from './dates.ts';
import { DecideFile } from './DecideFile.tsx';
import { refusalInWords, stateAfter } from './decisionWords.ts';
import { labelFor } from './labels.ts';

interface DecisionProps {
  file: CustomerFile;
  onDecided: (file: CustomerFile) => void;
  onLoadCurrent: () => void;
}

/** What the user can decide, or why not, and what was decided before. Give it a key: it loads once for a version. */
export function Decision({ file, onDecided, onLoadCurrent }: DecisionProps) {
  const load = useCallback(
    async (getAccessToken: GetAccessToken, signal: AbortSignal) => {
      const [options, decisions] = await Promise.all([
        getDecisionOptions(file.id, getAccessToken, signal),
        listDecisions(file.id, getAccessToken, signal),
      ]);
      if (options.kind !== 'ok') {
        return options;
      }

      return decisions.kind === 'ok'
        ? { kind: 'ok' as const, options: options.value, decisions: decisions.value }
        : decisions;
    },
    [file.id],
  );
  const [result, reload] = useLoad(load);

  return (
    <section className="space-y-4">
      <h2>Decision</h2>
      <LoadStatus
        result={result?.kind === 'notFound' ? { kind: 'error' } : result}
        loading="Loading the decision…"
        error="The decision could not be loaded."
        onRetry={reload}
      />
      {result?.kind === 'ok' && (
        <>
          {file.status === 'Submitted' ? (
            <>
              {reasonsWhyNot(result.options).map((reason) => (
                <p key={reason}>{reason}</p>
              ))}
              <DecideFile file={file} options={result.options} onDecided={onDecided} onLoadCurrent={onLoadCurrent} />
            </>
          ) : (
            <StateInWords file={file} newest={result.decisions[0]} />
          )}
          {result.decisions.length > 0 && <PastDecisions decisions={result.decisions} />}
        </>
      )}
    </section>
  );
}

/** Each sentence once: most refusals are the same for every decision. */
const reasonsWhyNot = (options: DecisionOption[]) => [
  ...new Set(options.flatMap(({ refusal }) => (refusal === null ? [] : [refusalInWords(refusal)]))),
];

function StateInWords({ file, newest }: { file: CustomerFile; newest: PastDecision | undefined }) {
  switch (file.status) {
    case 'InformationRequested':
      return (
        <Message>
          <p className="font-semibold">
            More information was requested
            {newest?.reason != null && `: ${labelFor('decisionReason', newest.reason).toLowerCase()}`}.
          </p>
          <p>An analyst or a reviewer corrects the file and submits it again. Until then nobody can decide on it.</p>
        </Message>
      );
    case 'Approved':
      return (
        <p>
          <strong>Approved.</strong>
          {file.nextReviewOn !== null && ` The next review is on ${formatDate(file.nextReviewOn)}.`}
        </p>
      );
    case 'Rejected':
      return (
        <p>
          <strong>Rejected.</strong> This is final.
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
