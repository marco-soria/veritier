import type { ApiFailure } from '../api/client.ts';
import { LoadStatus } from './LoadStatus.tsx';
import { Button } from './ui/Button.tsx';

interface RunStopProps {
  end: ApiFailure;
  /** What a run does with a file, as "erased". */
  what: string;
  onContinue: () => void;
}

/** Why a run of many requests stopped. It never goes on by itself: the user continues it, with its sums. */
export function RunStop({ end, what, onContinue }: RunStopProps) {
  return end.kind === 'unavailable' ? (
    <>
      <p>There was no answer, so more files may be {what} already. None of them is done twice.</p>
      <Button onClick={onContinue}>Continue</Button>
    </>
  ) : (
    <LoadStatus result={end} loading="" error="There was no usable answer." retry="Continue" onRetry={onContinue} />
  );
}
