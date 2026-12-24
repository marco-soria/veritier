import { useEffect, useRef } from 'react';
import type { WorkFailure } from '../api/cases.ts';
import type { ApiFailure } from '../api/client.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { MayBeYours } from '../components/MayBeYours.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';

export type Failure = ApiFailure | WorkFailure | { kind: 'incomplete' };

interface WorkProblemProps {
  failure: Failure;
  /** What did not happen, as "The case was not started". */
  what: string;
  /** What a new sign-in loses. It reloads the page. */
  signInNote?: string;
  onLoadCurrent: () => void;
  onRetry: () => void;
}

export function WorkProblem(props: WorkProblemProps) {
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

function Reason({ failure, what, signInNote, onLoadCurrent, onRetry }: WorkProblemProps) {
  switch (failure.kind) {
    case 'incomplete':
      return <p>Say what each hit is first, and give a reason for each false positive.</p>;
    case 'changed':
      return (
        <>
          <p>Nothing was saved now. The case is not as it was when you opened it.</p>
          <Button variant="secondary" onClick={onLoadCurrent}>
            Load the current case
          </Button>
        </>
      );
    case 'invalidFields':
      return <p>{what}. Some findings do not fit what the screening found. Check them.</p>;
    case 'notFound':
      return <p>{what}, because it does not exist any more.</p>;
    case 'notAllowed':
      return <p>{what}. Your account is not allowed to work on cases.</p>;
    default:
      return (
        <>
          {failure.kind === 'signInAgain' && signInNote && <p>{signInNote}</p>}
          <LoadStatus
            result={failure}
            loading=""
            error="There was no usable answer, so the case may be as it was."
            onRetry={onRetry}
          />
        </>
      );
  }
}
