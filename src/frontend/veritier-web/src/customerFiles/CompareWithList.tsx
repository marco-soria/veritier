import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router';
import { canPrepareFiles, useMyAccess } from '../access/MyAccess.tsx';
import type { ApiFailure } from '../api/client.ts';
import { compareApprovedFiles, getComparisonStatus, type ComparisonStatus, type ListChanged } from '../api/reviews.ts';
import { useLoad } from '../api/useLoad.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { RunStop } from '../components/RunStop.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';

/** One run of the user: many short requests, and each file is saved by itself. */
interface Run {
  listNumber: number;
  compared: number;
  withNewHits: number;
  left: number;
  /** Null while it runs. */
  end: 'done' | 'noProgress' | ApiFailure | ListChanged | null;
  /** The files of an answer that was lost are not in the sums. */
  hasLostAnswer: boolean;
}

const files = (count: number) => `${count.toString()} approved ${count === 1 ? 'file' : 'files'}`;

/**
 * How many approved files were not compared with the active list, and how many have new hits. Nothing runs in the background:
 * whoever can start a review compares them from here (ADR-0021).
 */
export function CompareWithList({ onCompared }: { onCompared: () => void }) {
  const { getAccessToken } = useAuthSession();
  const [result, reload] = useLoad(getComparisonStatus);
  const [run, setRun] = useState<Run | null>(null);
  const isGone = useRef(false);
  const status = result?.kind === 'ok' ? result.value : null;

  // Leaving the page ends the run after the request that is on its way.
  useEffect(() => {
    isGone.current = false;
    return () => {
      isGone.current = true;
    };
  }, []);

  /** From the start, or on from where a run stopped. */
  const go = async (from: Run) => {
    let current: Run = { ...from, end: null };
    setRun(current);
    while (current.end === null) {
      const answer = await compareApprovedFiles(current.listNumber, getAccessToken);
      if (isGone.current) {
        return;
      }

      if (answer.kind !== 'ok') {
        current = { ...current, end: answer, hasLostAnswer: current.hasLostAnswer || answer.kind === 'unavailable' };
      } else {
        const { compared, withNewHits, left } = answer.value;
        // Without this, a file that cannot be saved would repeat the request for ever.
        const hasProgress = compared > 0 || left < current.left;
        current = {
          ...current,
          compared: current.compared + compared,
          withNewHits: current.withNewHits + withNewHits,
          left,
          end: left === 0 ? 'done' : hasProgress ? null : 'noProgress',
        };
      }
      setRun(current);
    }

    reload();
    if (current.compared > 0) {
      onCompared();
    }
  };

  const isRunning = run?.end === null;
  return (
    <section aria-label="Comparison with the active screening list" className="space-y-4">
      {run && <RunMessage run={run} onContinue={() => void go(run)} />}
      {!isRunning && (
        <>
          <LoadStatus
            result={result}
            loading="Loading the comparison with the active list…"
            error="The comparison with the active list could not be loaded."
            onRetry={reload}
          />
          {status && status.listNumber !== null && (
            <Status
              status={status}
              listNumber={status.listNumber}
              onStart={(listNumber) =>
                void go({
                  listNumber,
                  compared: 0,
                  withNewHits: 0,
                  left: status.notCompared,
                  end: null,
                  hasLostAnswer: false,
                })
              }
            />
          )}
        </>
      )}
    </section>
  );
}

interface StatusProps {
  status: ComparisonStatus;
  listNumber: number;
  onStart: (listNumber: number) => void;
}

function Status({ status: { notCompared, withNewHits }, listNumber, onStart }: StatusProps) {
  const canCompare = canPrepareFiles(useMyAccess());
  return (
    <>
      {notCompared === 0 ? (
        <p>No approved file waits to be compared with the active screening list, version {listNumber}.</p>
      ) : (
        <>
          <p>
            <strong>
              {files(notCompared)} {notCompared === 1 ? 'was' : 'were'} not compared with the active screening list,
              version {listNumber}.
            </strong>
            {!canCompare && ' An analyst or a reviewer compares them.'}
          </p>
          {canCompare && (
            <Button
              onClick={() => {
                onStart(listNumber);
              }}
            >
              Compare them now
            </Button>
          )}
        </>
      )}
      {withNewHits > 0 && (
        <p>
          <strong>
            {files(withNewHits)} {withNewHits === 1 ? 'has' : 'have'} new hits and{' '}
            {withNewHits === 1 ? 'needs' : 'need'} a review.
          </strong>{' '}
          <Link to="/reviews?status=NewHits">Show the files with new hits</Link>
          {notCompared > 0 && '. They come from the last comparison of each file, so a file can be in both numbers.'}
        </p>
      )}
    </>
  );
}

/** It has the focus when the run starts and when it ends. In between only the text changes, or a screen reader would never stop. */
function RunMessage({ run, onContinue }: { run: Run; onContinue: () => void }) {
  const message = useRef<HTMLDivElement>(null);
  const isRunning = run.end === null;
  useEffect(() => {
    message.current?.focus();
  }, [isRunning]);

  const { listNumber, compared, withNewHits, left, end, hasLostAnswer } = run;
  const sum = `${files(compared)} compared with version ${listNumber.toString()}, ${withNewHits.toString()} with new hits.`;
  return (
    <Message ref={message} tabIndex={-1} tone={isRunning || end === 'done' ? 'info' : 'danger'}>
      {end === null && (
        <>
          <p className="font-semibold">
            Comparing… {sum} {left} left.
          </p>
          <p>You can leave this page: what was compared is saved, and the rest can be compared later.</p>
        </>
      )}
      {end === 'done' && (
        <p>
          The comparison is complete. {hasLostAnswer && 'At least '}
          {sum}
        </p>
      )}
      {end !== null && end !== 'done' && (
        <>
          <p>The comparison stopped. {sum}</p>
          {end === 'noProgress' ? (
            <p>{files(left)} could not be compared now. Try again later.</p>
          ) : end.kind === 'listChanged' ? (
            <p>Another list version is active now, so the files have to be compared with that one.</p>
          ) : (
            <RunStop end={end} what="compared" onContinue={onContinue} />
          )}
        </>
      )}
    </Message>
  );
}
