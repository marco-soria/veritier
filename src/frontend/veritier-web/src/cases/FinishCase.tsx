import { useState } from 'react';
import { finishCase, type Finding, type ReviewCase, type ReviewCaseHit } from '../api/cases.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { TwoSteps } from '../components/TwoSteps.tsx';
import { RadioGroup } from '../components/ui/RadioGroup.tsx';
import { Select } from '../components/ui/Select.tsx';
import { optionsFor } from '../customerFiles/labels.ts';
import { Comparison } from './Comparison.tsx';
import { findingErrors } from './findingMessages.ts';
import { WorkProblem, type Failure } from './WorkProblem.tsx';

interface FinishCaseProps {
  reviewCase: ReviewCase;
  onFinished: (status: string) => void;
  onLoadCurrent: () => void;
}

const falsePositive = 'FalsePositive';
const findingName = (position: number) => `finding-${position.toString()}`;
const reasonName = (position: number) => `reason-${position.toString()}`;
const textOf = (form: FormData, name: string) => {
  const value = form.get(name);
  return typeof value === 'string' ? value : '';
};

/**
 * Every hit with what it is. The controls keep their own values, so a failure leaves what was chosen as it is. They are
 * locked during the second step: what the user confirms is what they see.
 */
export function FinishCase({ reviewCase, onFinished, onLoadCurrent }: FinishCaseProps) {
  const { getAccessToken } = useAuthSession();
  const { hits, customer } = reviewCase;
  const [findings, setFindings] = useState<Finding[]>(() =>
    hits.map(({ reference }) => ({ reference, finding: '', reason: '' })),
  );
  const [isConfirming, setIsConfirming] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [failure, setFailure] = useState<Failure | null>(null);
  const errors = findingErrors(failure?.kind === 'invalidFields' ? failure.errors : []);

  const isComplete = findings.every(({ finding, reason }) => finding && (finding !== falsePositive || reason));
  // What the api will answer. It decides, and the page shows its answer.
  const willBeDismissed = reviewCase.tier !== 'Enhanced' && findings.every(({ finding }) => finding === falsePositive);

  const finish = async () => {
    if (isBusy) {
      return;
    }

    setIsBusy(true);
    setFailure(null);
    const answer = await finishCase(
      reviewCase.id,
      reviewCase.version,
      findings.map(({ reference, finding, reason }) =>
        finding === falsePositive && reason ? { reference, finding, reason } : { reference, finding },
      ),
      getAccessToken,
    );
    setIsBusy(false);
    if (answer.kind === 'ok') {
      onFinished(answer.value);
    } else {
      setIsConfirming(false);
      setFailure(answer);
    }
  };

  return (
    <form
      method="post"
      aria-label="Findings"
      className="space-y-4"
      onSubmit={(event) => {
        event.preventDefault();
      }}
      onChange={(event) => {
        const form = new FormData(event.currentTarget);
        setFindings(
          hits.map(({ reference }, position) => ({
            reference,
            finding: textOf(form, findingName(position)),
            reason: textOf(form, reasonName(position)),
          })),
        );
      }}
    >
      <fieldset disabled={isConfirming} className="min-w-0 space-y-6">
        <legend className="sr-only">What each hit is</legend>
        {hits.map((hit, position) => {
          const reasons = reasonsFor(hit);
          return (
            <div key={hit.reference} className="space-y-3">
              <Comparison customer={customer} hit={hit} />
              <RadioGroup
                name={findingName(position)}
                label={`What is ${hit.reference}?`}
                hint={reasons.length === 0 ? noReason(hit) : undefined}
                options={optionsFor('hitFinding').filter(({ code }) => reasons.length > 0 || code !== falsePositive)}
                error={errors.get(findingName(position))}
              />
              {findings[position]?.finding === falsePositive && (
                <Select
                  name={reasonName(position)}
                  label={`Why is ${hit.reference} another person?`}
                  hint={hintFor(hit)}
                  options={reasons}
                  error={errors.get(reasonName(position))}
                />
              )}
            </div>
          );
        })}
      </fieldset>
      <TwoSteps
        start="Finish the case"
        question="Finish this case?"
        confirm={willBeDismissed ? 'Yes, dismiss it' : 'Yes, send it to a reviewer'}
        busy="Finishing…"
        isConfirming={isConfirming}
        isBusy={isBusy}
        onConfirming={(confirming) => {
          setFailure(confirming && !isComplete ? { kind: 'incomplete' } : null);
          setIsConfirming(confirming && isComplete);
        }}
        onConfirm={() => void finish()}
      >
        <p>
          <strong>{willBeDismissed ? 'The case will be dismissed.' : 'The case will be sent to a reviewer.'}</strong>{' '}
          {willBeDismissed
            ? 'Every hit is another person, and the tier is not Enhanced.'
            : reviewCase.tier === 'Enhanced'
              ? 'The tier is Enhanced, so a reviewer has to decide whatever the hits are.'
              : 'At least one hit is not a false positive.'}
        </p>
        <p>This cannot be undone, and whoever finishes a case cannot decide on it later.</p>
      </TwoSteps>
      {failure && (
        <WorkProblem
          failure={failure}
          what="The case was not finished"
          signInNote="What you chose is still here. Signing in again clears it."
          onLoadCurrent={onLoadCurrent}
          onRetry={() => void finish()}
        />
      )}
    </form>
  );
}

/** A value that is the same, or that the list does not have, is no reason. The api refuses it too. */
const comparable = (hit: ReviewCaseHit) => [
  { reason: 'DifferentName', value: 'name', isOnTheList: true, isSame: hit.sameName },
  {
    reason: 'DifferentDateOfBirth',
    value: 'date of birth',
    isOnTheList: hit.dateOfBirth !== null,
    isSame: hit.sameDateOfBirth,
  },
  {
    reason: 'DifferentNationality',
    value: 'nationality',
    isOnTheList: hit.nationalities.length > 0,
    isSame: hit.sameNationality,
  },
];

const reasonsFor = (hit: ReviewCaseHit) => {
  const refused = comparable(hit).filter(({ isOnTheList, isSame }) => !isOnTheList || isSame);
  return optionsFor('falsePositiveReason').filter(({ code }) => refused.every(({ reason }) => reason !== code));
};

const notesOn = (hit: ReviewCaseHit) =>
  comparable(hit).flatMap(({ value, isOnTheList, isSame }) =>
    !isOnTheList
      ? [`The list has no ${value} for this entry, so it cannot be a reason.`]
      : isSame
        ? [`The ${value} is the same, so it cannot be a reason.`]
        : [],
  );

function hintFor(hit: ReviewCaseHit): string | undefined {
  const notes = notesOn(hit);
  return notes.length > 0 ? `${notes.join(' ')} When no reason fits, choose "Unclear".` : undefined;
}

const noReason = (hit: ReviewCaseHit) =>
  `${notesOn(hit).join(' ')} No reason is left to call this another person, so only two answers are possible.`;
