import { useEffect, useRef, useState, type ReactNode } from 'react';
import { useMyAccess } from '../access/MyAccess.tsx';
import type { ApiFailure } from '../api/client.ts';
import type { CustomerFile } from '../api/customerFiles.ts';
import { startReview, type ReviewOptions, type StartReviewFailure } from '../api/reviews.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Time } from '../components/Time.tsx';
import { TwoSteps } from '../components/TwoSteps.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';
import { Select } from '../components/ui/Select.tsx';
import { formatDate } from './dates.ts';
import { labelFor } from './labels.ts';
import { dueInWords } from './reviewWords.ts';

interface ReviewProps {
  file: CustomerFile;
  /** Null while loading. */
  options: { kind: 'ok'; value: ReviewOptions } | ApiFailure | null;
  onRetry: () => void;
}

/** Stands before "Edit" and "Submit again" of a file in review. */
export function InReview({ options, onRetry }: Omit<ReviewProps, 'file'>) {
  const current = options?.kind === 'ok' ? options.value.current : null;
  return (
    <>
      <Message>
        <p className="font-semibold">
          This file is in review{current && `: ${lowerFirst(labelFor('reviewReason', current.reason))}`}.
        </p>
        {current && (
          <p>
            Started <Time value={current.startedAt} /> {current.byYou ? 'by you' : 'by somebody else'}. The date of the
            review was {formatDate(current.dueOn)}.
          </p>
        )}
        <p>
          An analyst or a reviewer checks the file, corrects what has changed and submits it again, also when nothing
          has changed. The tier and the date of the next review still belong to the earlier approval.
        </p>
      </Message>
      {options && options.kind !== 'ok' && <Unknown options={options} onRetry={onRetry} />}
    </>
  );
}

const lowerFirst = (text: string) => text.charAt(0).toLowerCase() + text.slice(1);

function Unknown({ options, onRetry }: Omit<ReviewProps, 'file'>) {
  return (
    <LoadStatus
      result={options}
      loading="Loading the review…"
      error="The review could not be loaded."
      onRetry={onRetry}
    />
  );
}

interface NextReviewProps extends ReviewProps {
  onStarted: (file: CustomerFile) => void;
  onLoadCurrent: () => void;
}

/** Of an approved file: when it is due, and the start of the review. */
export function NextReview({ file, options, onRetry, onStarted, onLoadCurrent }: NextReviewProps) {
  return (
    <section className="space-y-4">
      <h2>Next review</h2>
      <Unknown options={options} onRetry={onRetry} />
      {options?.kind === 'ok' && (
        <>
          {file.nextReviewOn !== null && options.value.daysUntilDue !== null && (
            <p>
              <strong>{dueInWords(file.nextReviewOn, options.value.daysUntilDue)}.</strong>
            </p>
          )}
          {options.value.refusal === null ? (
            <StartReview file={file} options={options.value} onStarted={onStarted} onLoadCurrent={onLoadCurrent} />
          ) : (
            options.value.refusal === 'read_only' && (
              <p>Your account can only read. An analyst or a reviewer starts the review.</p>
            )
          )}
        </>
      )}
    </section>
  );
}

type Failure = ApiFailure | StartReviewFailure | { kind: 'noReason' };

/** Takes two steps, because nobody can cancel a review, and whoever starts it can never decide on the file. */
function StartReview({
  file,
  options: { reasons, leavesItToAnotherReviewer },
  onStarted,
  onLoadCurrent,
}: { options: ReviewOptions } & Pick<NextReviewProps, 'file' | 'onStarted' | 'onLoadCurrent'>) {
  const { getAccessToken } = useAuthSession();
  const isReviewer = useMyAccess().roles.includes('Reviewer');
  const [chosen, setChosen] = useState('');
  const [isConfirming, setIsConfirming] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [failure, setFailure] = useState<Failure | null>(null);
  const reason = reasons.length === 1 ? (reasons[0] ?? '') : chosen;

  const start = async () => {
    if (isBusy) {
      return;
    }

    setIsBusy(true);
    setFailure(null);
    const answer = await startReview(file.id, { version: file.version, reason }, getAccessToken);
    setIsBusy(false);
    if (answer.kind === 'ok') {
      onStarted(answer.value);
    } else {
      setIsConfirming(false);
      setFailure(answer);
    }
  };

  return (
    <form
      method="post"
      aria-label="Review"
      className="space-y-4"
      onSubmit={(event) => {
        event.preventDefault();
      }}
      onChange={(event) => {
        const value = new FormData(event.currentTarget).get('reviewReason');
        setChosen(typeof value === 'string' ? value : '');
      }}
    >
      {reasons.length > 1 && (
        <fieldset disabled={isConfirming} className="min-w-0">
          <legend className="sr-only">Why the review starts before its date</legend>
          <Select
            name="reviewReason"
            label="Reason for a review before its date"
            options={reasons.map((code) => ({ code, label: labelFor('reviewReason', code) }))}
          />
        </fieldset>
      )}
      <TwoSteps
        start="Start the review"
        question="Start this review?"
        confirm="Yes, start it"
        busy="Starting…"
        isConfirming={isConfirming}
        isBusy={isBusy}
        onConfirming={(confirming) => {
          setFailure(confirming && !reason ? { kind: 'noReason' } : null);
          setIsConfirming(confirming && reason !== '');
        }}
        onConfirm={() => void start()}
      >
        <p>
          Start this review? The file goes back to be checked and submitted again.{' '}
          <strong>Whoever starts a review cannot decide on this file later.</strong> A review cannot be cancelled.
        </p>
        <p>Reason: {lowerFirst(labelFor('reviewReason', reason))}.</p>
        {isReviewer && (
          <p>
            {leavesItToAnotherReviewer
              ? 'You are a reviewer: the tier is Enhanced or a politically exposed person was confirmed, so another reviewer has to decide.'
              : 'You are a reviewer: if the new submission needs a reviewer, another reviewer has to decide.'}
          </p>
        )}
      </TwoSteps>
      {failure && <StartProblem failure={failure} onLoadCurrent={onLoadCurrent} onRetry={() => void start()} />}
    </form>
  );
}

interface StartProblemProps {
  failure: Failure;
  onLoadCurrent: () => void;
  onRetry: () => void;
}

function StartProblem(props: StartProblemProps) {
  const message = useRef<HTMLDivElement>(null);
  useEffect(() => {
    message.current?.focus();
  }, [props.failure]);

  return (
    <Message ref={message} tabIndex={-1} tone="danger">
      <Explanation {...props} />
    </Message>
  );
}

const nothingStarted = new Map<Failure['kind'], ReactNode>([
  ['staleVersion', 'The review was not started now. The file is not as it was when you opened it.'],
  ['notApproved', 'The review was not started now, because the file is not approved any more.'],
  ['invalidFields', 'The review was not started. The reason does not fit the date of today any more.'],
]);

function Explanation({ failure, onLoadCurrent, onRetry }: StartProblemProps) {
  switch (failure.kind) {
    case 'noReason':
      return <p>Choose a reason first.</p>;
    case 'staleVersion':
    case 'notApproved':
    case 'invalidFields':
      return (
        <>
          <p>{nothingStarted.get(failure.kind)}</p>
          <Button variant="secondary" onClick={onLoadCurrent}>
            Load the current version
          </Button>
        </>
      );
    case 'notFound':
      return <p>The review was not started, because the file does not exist any more.</p>;
    case 'notAllowed':
      return <p>The review was not started. Your account is not allowed to start one.</p>;
    default:
      return (
        <LoadStatus
          result={failure}
          loading=""
          error="There was no usable answer, so the review may not be started."
          onRetry={onRetry}
        />
      );
  }
}
