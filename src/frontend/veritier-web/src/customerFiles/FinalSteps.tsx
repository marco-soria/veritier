import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Link } from 'react-router';
import type { ApiFailure, ApiResult, GetAccessToken } from '../api/client.ts';
import type { CustomerFile, ErasedFile } from '../api/customerFiles.ts';
import { endRelationship, eraseDraft, type FinalStepFailure } from '../api/retention.ts';
import type { ReviewOptions } from '../api/reviews.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { MayBeYours } from '../components/MayBeYours.tsx';
import { TwoSteps } from '../components/TwoSteps.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';
import { Select } from '../components/ui/Select.tsx';
import { formatDate } from './dates.ts';
import { labelFor, optionsFor } from './labels.ts';

interface StepProps<T> {
  file: CustomerFile;
  onDone: (file: T) => void;
  onLoadCurrent: () => void;
}

/** For an analyst or a reviewer. The api checks it too. */
export const canBeEnded = ({ status }: CustomerFile) =>
  ['Approved', 'InReview', 'InformationRequested'].includes(status);

/** Of a closed or rejected file, at the top of its page. */
export function Final({ file: { status, erasableOn, closing } }: { file: CustomerFile }) {
  return (
    <Message>
      <p className="font-semibold">This file is {status === 'Closed' ? 'closed' : 'rejected'}. This is final.</p>
      {closing && <p>The relationship with the customer ended. {labelFor('closureReason', closing.reason)}.</p>}
      {erasableOn !== null && (
        <p>
          The data of this customer can be erased from <strong>{formatDate(erasableOn)}</strong> (UTC). Until then it is
          kept, and nobody can change it.
        </p>
      )}
    </Message>
  );
}

interface EndRelationshipProps extends StepProps<CustomerFile> {
  /** What is known about its review and its new hits. Null while loading. */
  options: { kind: 'ok'; value: ReviewOptions } | ApiFailure | null;
}

export function EndRelationship({ file, options, onDone, onLoadCurrent }: EndRelationshipProps) {
  const [reason, setReason] = useState('');
  return (
    <section className="space-y-4">
      <h2>End of the relationship</h2>
      <form
        method="post"
        aria-label="End of the relationship"
        className="space-y-4"
        onSubmit={(event) => {
          event.preventDefault();
        }}
        onChange={(event) => {
          const value = new FormData(event.currentTarget).get('closureReason');
          setReason(typeof value === 'string' ? value : '');
        }}
      >
        <FinalStep
          start="End the relationship"
          question="End the relationship with this customer?"
          confirm="Yes, end it"
          busy="Ending…"
          nothingDone="The relationship was not ended"
          problem={reason === '' ? 'Choose a reason first.' : null}
          fields={
            <Select
              name="closureReason"
              label="Reason for ending the relationship"
              options={optionsFor('closureReason')}
            />
          }
          run={(getAccessToken) => endRelationship(file.id, { version: file.version, reason }, getAccessToken)}
          onDone={onDone}
          onLoadCurrent={onLoadCurrent}
        >
          <p>
            End the relationship with this customer? <strong>This is final:</strong> nobody can open the file again,
            change it or decide on it. After the retention period an admin erases its data.
          </p>
          <Unfinished file={file} options={options} />
          <p>Reason: {labelFor('closureReason', reason)}.</p>
        </FinalStep>
      </form>
    </section>
  );
}

/** What the end leaves without an answer. A warning and not a refusal: the relationship can end at any time. */
function Unfinished({ file: { status }, options }: Pick<EndRelationshipProps, 'file' | 'options'>) {
  if (status === 'InReview') {
    return (
      <p>
        <strong>This file is in review.</strong> The review ends without a decision.
      </p>
    );
  }

  if (status !== 'Approved') {
    return null;
  }

  if (options?.kind !== 'ok') {
    return <p>It is not known now whether this file has new hits.</p>;
  }

  const newest = options.value.comparison?.newest;
  return newest && newest.newHits.length > 0 ? (
    <p>
      <strong>This file has new hits on list version {newest.listNumber} that nobody reviewed.</strong> The alert ends
      without a review.
    </p>
  ) : null;
}

/** For the admin. Nothing was decided on a draft, so it does not have to wait for a period. */
export function EraseDraft({ file, onDone, onLoadCurrent }: StepProps<ErasedFile>) {
  return (
    <section className="space-y-4">
      <h2>Erase the data</h2>
      <p>
        Nothing was decided on this draft, so its data can be erased as soon as the customer asks for it.
        {file.erasableOn !== null && ` Without a change, it can be erased anyway from ${formatDate(file.erasableOn)}.`}
      </p>
      <FinalStep
        start="Erase at the customer’s request"
        question="Erase the data of this customer?"
        confirm="Yes, erase it"
        busy="Erasing…"
        nothingDone="Nothing was erased"
        problem={null}
        run={(getAccessToken) => eraseDraft(file.id, file.version, getAccessToken)}
        onDone={onDone}
        onLoadCurrent={onLoadCurrent}
      >
        <p>
          Erase the data of this customer? <strong>Nothing brings it back.</strong> The empty file and its history stay.
        </p>
      </FinalStep>
    </section>
  );
}

type Failure = ApiFailure | FinalStepFailure | { kind: 'problem'; text: string };

interface FinalStepProps<T> {
  start: string;
  question: string;
  confirm: string;
  busy: string;
  /** Begins the sentence of a failure. */
  nothingDone: string;
  /** What is missing before the second step. */
  problem: string | null;
  /** Fixed during the second step. */
  fields?: ReactNode;
  children: ReactNode;
  run: (getAccessToken: GetAccessToken) => Promise<ApiResult<T, FinalStepFailure>>;
  onDone: (file: T) => void;
  onLoadCurrent: () => void;
}

function FinalStep<T>({
  nothingDone,
  problem,
  fields,
  children,
  run,
  onDone,
  onLoadCurrent,
  ...words
}: FinalStepProps<T>) {
  const { getAccessToken } = useAuthSession();
  const [isConfirming, setIsConfirming] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [failure, setFailure] = useState<Failure | null>(null);

  const confirm = async () => {
    if (isBusy) {
      return;
    }

    setIsBusy(true);
    setFailure(null);
    const answer = await run(getAccessToken);
    setIsBusy(false);
    if (answer.kind === 'ok') {
      onDone(answer.value);
    } else {
      setIsConfirming(false);
      setFailure(answer);
    }
  };

  return (
    <>
      {fields && (
        <fieldset disabled={isConfirming} className="min-w-0">
          <legend className="sr-only">{words.start}</legend>
          {fields}
        </fieldset>
      )}
      <TwoSteps
        {...words}
        isDanger
        isConfirming={isConfirming}
        isBusy={isBusy}
        onConfirming={(confirming) => {
          setFailure(confirming && problem !== null ? { kind: 'problem', text: problem } : null);
          setIsConfirming(confirming && problem === null);
        }}
        onConfirm={() => void confirm()}
      >
        {children}
      </TwoSteps>
      {failure && (
        <Problem
          failure={failure}
          nothingDone={nothingDone}
          onLoadCurrent={onLoadCurrent}
          onRetry={() => void confirm()}
        />
      )}
    </>
  );
}

interface ProblemProps {
  failure: Failure;
  nothingDone: string;
  onLoadCurrent: () => void;
  onRetry: () => void;
}

function Problem(props: ProblemProps) {
  const message = useRef<HTMLDivElement>(null);
  useEffect(() => {
    message.current?.focus();
  }, [props.failure]);

  return (
    <Message ref={message} tabIndex={-1} tone="danger">
      <InWords {...props} />
      <MayBeYours failure={props.failure} />
    </Message>
  );
}

function InWords({ failure, nothingDone, onLoadCurrent, onRetry }: ProblemProps) {
  switch (failure.kind) {
    case 'problem':
      return <p>{failure.text}</p>;
    case 'staleVersion':
    case 'notPossible':
      return (
        <>
          <p>{nothingDone}. The file is not as it was when you opened it.</p>
          <Button variant="secondary" onClick={onLoadCurrent}>
            Load the current version
          </Button>
        </>
      );
    case 'trailMismatch':
      return (
        <p>
          {nothingDone}, because this file does not agree with the audit trail. An erasure would remove the proof.{' '}
          <Link to="/audit">Check the trail in Audit</Link>
        </p>
      );
    case 'notFound':
      return <p>{nothingDone}, because the file does not exist any more.</p>;
    case 'notAllowed':
      return <p>{nothingDone}. Your account is not allowed to do it.</p>;
    default:
      return (
        <LoadStatus
          result={failure}
          loading=""
          error="There was no usable answer, so it may not have been done."
          onRetry={onRetry}
        />
      );
  }
}
