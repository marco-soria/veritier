import { useState } from 'react';
import { useMyAccess } from '../access/MyAccess.tsx';
import { startCase, type ReviewCase } from '../api/cases.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { TwoSteps } from '../components/TwoSteps.tsx';
import { WorkProblem, type Failure } from './WorkProblem.tsx';

interface StartCaseProps {
  reviewCase: ReviewCase;
  onStarted: () => void;
  onLoadCurrent: () => void;
}

/** Takes two steps, because whoever starts a case can never decide on it. */
export function StartCase({ reviewCase, onStarted, onLoadCurrent }: StartCaseProps) {
  const { getAccessToken } = useAuthSession();
  const isReviewer = useMyAccess().roles.includes('Reviewer');
  const [isConfirming, setIsConfirming] = useState(false);
  const [isBusy, setIsBusy] = useState(false);
  const [failure, setFailure] = useState<Failure | null>(null);

  const start = async () => {
    if (isBusy) {
      return;
    }

    setIsBusy(true);
    setFailure(null);
    const answer = await startCase(reviewCase.id, reviewCase.version, getAccessToken);
    setIsBusy(false);
    if (answer.kind === 'ok') {
      onStarted();
    } else {
      setIsConfirming(false);
      setFailure(answer);
    }
  };

  return (
    <>
      <TwoSteps
        start="Start the case"
        question="Start this case?"
        confirm="Yes, start it"
        busy="Starting…"
        isConfirming={isConfirming}
        isBusy={isBusy}
        onConfirming={(confirming) => {
          setFailure(null);
          setIsConfirming(confirming);
        }}
        onConfirm={() => void start()}
      >
        <p>
          Start this case? <strong>Whoever works on a case cannot decide on it later.</strong> This cannot be undone.
        </p>
        {isReviewer && <p>You are a reviewer: if the case is escalated, another reviewer has to decide.</p>}
      </TwoSteps>
      {failure && (
        <WorkProblem
          failure={failure}
          what="The case was not started"
          onLoadCurrent={onLoadCurrent}
          onRetry={() => void start()}
        />
      )}
    </>
  );
}
