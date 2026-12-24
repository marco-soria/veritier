import { useEffect, useRef, type ReactNode } from 'react';
import { Button } from './ui/Button.tsx';
import { Message } from './ui/Message.tsx';

interface TwoStepsProps {
  /** The button of the first step. */
  start: string;
  /** Names the second step. */
  question: string;
  /** What the user has to know before the second step. */
  children: ReactNode;
  confirm: string;
  /** The action ends or erases something. */
  isDanger?: boolean;
  busy: string;
  isConfirming: boolean;
  isBusy: boolean;
  onConfirming: (isConfirming: boolean) => void;
  onConfirm: () => void;
}

/** For an action that cannot be undone. "Cancel" comes first, and the final button stands apart from it (ADR-0011). */
export function TwoSteps(props: TwoStepsProps) {
  const { start, question, children, confirm, isDanger, busy, isConfirming, isBusy, onConfirming, onConfirm } = props;
  const group = useRef<HTMLDivElement>(null);
  const button = useRef<HTMLButtonElement>(null);
  const wasConfirming = useRef(false);

  // The button of the step before is gone, so the focus goes to what replaced it.
  useEffect(() => {
    if (isConfirming) {
      group.current?.focus();
    } else if (wasConfirming.current) {
      button.current?.focus();
    }
    wasConfirming.current = isConfirming;
  }, [isConfirming]);

  if (!isConfirming) {
    return (
      <Button
        ref={button}
        onClick={() => {
          onConfirming(true);
        }}
      >
        {start}
      </Button>
    );
  }

  return (
    <Message ref={group} tabIndex={-1} role="group" aria-label={question}>
      {children}
      <div className="flex flex-wrap gap-x-16 gap-y-6 pt-2">
        <Button
          variant="secondary"
          aria-disabled={isBusy}
          onClick={() => {
            if (!isBusy) {
              onConfirming(false);
            }
          }}
        >
          Cancel
        </Button>
        <Button variant={isDanger ? 'danger' : 'primary'} aria-disabled={isBusy} onClick={onConfirm}>
          {confirm}
        </Button>
      </div>
      <p role="status">{isBusy && busy}</p>
    </Message>
  );
}
