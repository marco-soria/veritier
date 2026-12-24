import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router';
import type { ApiFailure } from '../api/client.ts';
import { submitCustomerFile, type CustomerFile, type SubmitFailure } from '../api/customerFiles.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { MayBeYours } from '../components/MayBeYours.tsx';
import { TwoSteps } from '../components/TwoSteps.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';

type Failure = ApiFailure | SubmitFailure;

interface SubmitFileProps {
  file: CustomerFile;
  onSubmitted: (file: CustomerFile) => void;
  onLoadCurrent: () => void;
}

/** Submitting takes two steps, because nobody can take it back. */
export function SubmitFile({ file, onSubmitted, onLoadCurrent }: SubmitFileProps) {
  const { getAccessToken } = useAuthSession();
  const [isConfirming, setIsConfirming] = useState(false);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [failure, setFailure] = useState<Failure | null>(null);

  const submit = async () => {
    if (isSubmitting) {
      return;
    }

    setIsSubmitting(true);
    setFailure(null);
    const answer = await submitCustomerFile(file.id, file.version, getAccessToken);
    setIsSubmitting(false);
    if (answer.kind === 'ok') {
      onSubmitted(answer.value);
    } else {
      setIsConfirming(false);
      setFailure(answer);
    }
  };

  return (
    <>
      <TwoSteps
        start={file.status === 'Draft' ? 'Submit' : 'Submit again'}
        question="Submit this file?"
        confirm="Yes, submit it"
        busy="Submitting…"
        isConfirming={isConfirming}
        isBusy={isSubmitting}
        onConfirming={(confirming) => {
          setFailure(null);
          setIsConfirming(confirming);
        }}
        onConfirm={() => void submit()}
      >
        <p>
          Submit this file? It is compared with the active screening list and gets a due-diligence tier. Afterwards
          nobody can edit it or withdraw it, unless the decision is to request information.
        </p>
        <p>Whoever submits a file cannot decide on it later.</p>
      </TwoSteps>
      {failure && <SubmitProblem failure={failure} onLoadCurrent={onLoadCurrent} onRetry={() => void submit()} />}
    </>
  );
}

interface SubmitProblemProps {
  failure: Failure;
  onLoadCurrent: () => void;
  onRetry: () => void;
}

function SubmitProblem({ failure, onLoadCurrent, onRetry }: SubmitProblemProps) {
  const message = useRef<HTMLDivElement>(null);
  useEffect(() => {
    message.current?.focus();
  }, [failure]);

  return (
    <Message ref={message} tabIndex={-1} tone="danger">
      <Explanation failure={failure} onLoadCurrent={onLoadCurrent} onRetry={onRetry} />
      <MayBeYours failure={failure} />
    </Message>
  );
}

function Explanation({ failure, onLoadCurrent, onRetry }: SubmitProblemProps) {
  const loadCurrent = (
    <Button variant="secondary" onClick={onLoadCurrent}>
      Load the current version
    </Button>
  );

  switch (failure.kind) {
    case 'staleVersion':
      return (
        <>
          <p>The file was not submitted. Somebody changed it after you opened it, so check it again first.</p>
          {loadCurrent}
        </>
      );
    case 'notADraft':
      return (
        <>
          <p>Nothing was changed. The file was already submitted or decided.</p>
          {loadCurrent}
        </>
      );
    case 'noScreeningList':
      return (
        <p>
          The file was not submitted, because there is no screening list to compare it with. An admin has to publish one
          in <Link to="/screening-lists">Screening lists</Link>.
        </p>
      );
    case 'invalidFields':
      return <p>The file was not submitted. Its names have no letter that can be compared. Edit them first.</p>;
    case 'notFound':
      return <p>The file was not submitted, because it does not exist any more.</p>;
    default:
      return (
        <LoadStatus
          result={failure}
          loading=""
          error="There was no usable answer, so the file may not be submitted."
          onRetry={onRetry}
        />
      );
  }
}
