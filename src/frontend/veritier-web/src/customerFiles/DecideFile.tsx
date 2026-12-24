import { useEffect, useRef, useState } from 'react';
import type { ApiFailure } from '../api/client.ts';
import type { CustomerFile } from '../api/customerFiles.ts';
import { decide, type DecideFailure, type DecisionOption } from '../api/decisions.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { MayBeYours } from '../components/MayBeYours.tsx';
import { TwoSteps } from '../components/TwoSteps.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';
import { RadioGroup } from '../components/ui/RadioGroup.tsx';
import { Select } from '../components/ui/Select.tsx';
import { formatDate } from './dates.ts';
import { refusalInWords } from './decisionWords.ts';
import { labelFor } from './labels.ts';

type Failure = ApiFailure | DecideFailure | { kind: 'incomplete'; missing: string };

interface DecideFileProps {
  file: CustomerFile;
  options: DecisionOption[];
  /** The references that the statement covers. */
  unclear: string[];
  onDecided: (file: CustomerFile) => void;
  onLoadCurrent: () => void;
}

/**
 * The decisions that the api says are possible, with the reasons and the statement that it asks for. The controls keep
 * their own values, so a failure leaves them as they are, and they are locked during the second step.
 */
export function DecideFile({ file, options, unclear, onDecided, onLoadCurrent }: DecideFileProps) {
  const { getAccessToken } = useAuthSession();
  const [kind, setKind] = useState('');
  const [reason, setReason] = useState('');
  const [statement, setStatement] = useState(false);
  const [isConfirming, setIsConfirming] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [failure, setFailure] = useState<Failure | null>(null);

  const possible = options.filter(({ refusal }) => refusal === null);
  if (possible.length === 0) {
    return null;
  }

  const chosen = possible.find((option) => option.kind === kind);
  const missing = !chosen
    ? 'Choose a decision first.'
    : chosen.reasons.length > 0 && !reason
      ? 'Choose a reason first.'
      : chosen.needsStatement && !statement
        ? 'Confirm the statement about the unclear hits first.'
        : null;

  const send = async () => {
    if (isBusy || !chosen) {
      return;
    }

    setIsBusy(true);
    setFailure(null);
    const answer = await decide(
      file.id,
      {
        version: file.version,
        kind: chosen.kind,
        ...(chosen.reasons.length > 0 && { reason }),
        ...(chosen.needsStatement && { statement }),
      },
      getAccessToken,
    );
    setIsBusy(false);
    if (answer.kind === 'ok') {
      onDecided(answer.value);
    } else {
      setIsConfirming(false);
      setFailure(answer);
    }
  };

  return (
    <form
      method="post"
      aria-label="Decision"
      className="space-y-4"
      onSubmit={(event) => {
        event.preventDefault();
      }}
      onChange={(event) => {
        const form = new FormData(event.currentTarget);
        const next = textOf(form, 'decision');
        setKind(next);
        // The reasons of another decision are other ones.
        setReason(next === kind ? textOf(form, 'decisionReason') : '');
        setStatement(form.has('decisionStatement'));
      }}
    >
      <fieldset disabled={isConfirming} className="min-w-0 space-y-4">
        <legend className="sr-only">What you decide</legend>
        <RadioGroup
          name="decision"
          label="What do you decide?"
          options={possible.map((option) => ({ code: option.kind, label: labelFor('decisionKind', option.kind) }))}
        />
        {chosen && chosen.reasons.length > 0 && (
          <Select
            key={chosen.kind}
            name="decisionReason"
            label={chosen.kind === 'RequestInformation' ? 'What has to be corrected?' : 'Reason'}
            options={chosen.reasons.map((code) => ({ code, label: labelFor('decisionReason', code) }))}
          />
        )}
        {chosen?.needsStatement && (
          <label className="flex min-h-11 items-center gap-2">
            <input
              type="checkbox"
              name="decisionStatement"
              autoComplete="off"
              className="size-5 shrink-0 accent-accent"
            />
            {statementAbout(unclear)}
          </label>
        )}
      </fieldset>
      <TwoSteps
        start="Decide"
        question={`${labelFor('decisionKind', kind)}?`}
        confirm={confirms.get(kind) ?? ''}
        isDanger={kind === 'Reject'}
        busy="Saving the decision…"
        isConfirming={isConfirming}
        isBusy={isBusy}
        onConfirming={(confirming) => {
          setFailure(confirming && missing !== null ? { kind: 'incomplete', missing } : null);
          setIsConfirming(confirming && missing === null);
        }}
        onConfirm={() => void send()}
      >
        {chosen && <Consequence option={chosen} reason={reason} />}
      </TwoSteps>
      {failure && <DecideProblem failure={failure} onLoadCurrent={onLoadCurrent} onRetry={() => void send()} />}
    </form>
  );
}

const textOf = (form: FormData, name: string) => {
  const value = form.get(name);
  return typeof value === 'string' ? value : '';
};

const listed = new Intl.ListFormat('en');

const statementAbout = (references: string[]) =>
  `I state that ${listed.format(references)}, marked as unclear, ${references.length === 1 ? 'is another person' : 'are other people'}.`;

const confirms = new Map([
  ['Approve', 'Yes, approve it'],
  ['Reject', 'Yes, reject it'],
  ['RequestInformation', 'Yes, send it back'],
]);

function Consequence({ option, reason }: { option: DecisionOption; reason: string }) {
  const why = reason && <p>Reason: {labelFor('decisionReason', reason).toLowerCase()}.</p>;
  switch (option.kind) {
    case 'Approve':
      return (
        <>
          <p>
            <strong>The file will be approved.</strong>
            {option.nextReviewOn !== null && ` Its next review is on ${formatDate(option.nextReviewOn)}.`} This cannot
            be undone.
          </p>
          {option.needsStatement && <p>Your statement about the unclear hits is saved with the decision.</p>}
        </>
      );
    case 'Reject':
      return (
        <>
          <p>
            <strong>The file will be rejected.</strong> This is final: nobody can edit it or decide on it again.
          </p>
          {why}
        </>
      );
    default:
      return (
        <>
          <p>
            <strong>The file goes back to be corrected.</strong> After that it has to be submitted and screened again,
            and somebody decides on it again.
          </p>
          {why}
        </>
      );
  }
}

interface DecideProblemProps {
  failure: Failure;
  onLoadCurrent: () => void;
  onRetry: () => void;
}

function DecideProblem(props: DecideProblemProps) {
  const message = useRef<HTMLDivElement>(null);
  useEffect(() => {
    message.current?.focus();
  }, [props.failure]);

  return (
    <Message ref={message} tabIndex={-1} tone="danger">
      <Reason {...props} />
      <MayBeYours failure={props.failure} />
    </Message>
  );
}

function Reason({ failure, onLoadCurrent, onRetry }: DecideProblemProps) {
  const loadCurrent = (
    <Button variant="secondary" onClick={onLoadCurrent}>
      Load the current version
    </Button>
  );
  switch (failure.kind) {
    case 'incomplete':
      return <p>{failure.missing}</p>;
    case 'staleVersion':
      return (
        <>
          <p>Nothing was saved now. The file is not as it was when you opened it.</p>
          {loadCurrent}
        </>
      );
    case 'refused':
      return (
        <>
          <p>The decision was not saved. {refusalInWords(failure.code)}</p>
          {loadCurrent}
        </>
      );
    case 'invalidFields':
      return (
        <>
          <p>The decision was not saved. The reason or the statement does not fit it.</p>
          {loadCurrent}
        </>
      );
    case 'notFound':
      return <p>The decision was not saved, because the file does not exist any more.</p>;
    case 'notAllowed':
      return <p>The decision was not saved. Your account is not allowed to decide.</p>;
    default:
      return (
        <LoadStatus
          result={failure}
          loading=""
          error="There was no usable answer, so the decision may not be saved."
          onRetry={onRetry}
        />
      );
  }
}
