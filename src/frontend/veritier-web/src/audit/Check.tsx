import { useEffect, useRef, useState, type SubmitEvent } from 'react';
import { checkAuditTrail, type AuditReport, type CheckFailure } from '../api/audit.ts';
import type { ApiResult } from '../api/client.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { messageFor } from '../components/LoadStatus.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';
import { TextField } from '../components/ui/TextField.tsx';
import { Report, ReportSummary } from './Report.tsx';

interface CheckProps {
  onChecked: () => void;
}

/** Runs the check when an Admin asks, with a kept head or without one. */
export function Check({ onChecked }: CheckProps) {
  const { getAccessToken, signIn } = useAuthSession();
  const [isRunning, setIsRunning] = useState(false);
  const [result, setResult] = useState<ApiResult<AuditReport, CheckFailure> | null>(null);
  const request = useRef<AbortController>(null);

  useEffect(
    () => () => {
      request.current?.abort();
    },
    [],
  );

  const run = async (keptHead: string | null) => {
    if (isRunning) {
      return;
    }

    const { signal } = (request.current = new AbortController());
    setIsRunning(true);
    setResult(null);
    const answer = await checkAuditTrail(keptHead, getAccessToken, signal);
    if (!signal.aborted) {
      setIsRunning(false);
      setResult(answer);
      if (answer.kind === 'ok') {
        onChecked();
      }
    }
  };

  const checkKeptHead = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    const typed = new FormData(event.currentTarget).get('keptHead');
    void run(typeof typed === 'string' ? typed : '');
  };

  return (
    <section className="space-y-4">
      <h2>Check the trail</h2>
      <p>
        The check compares every entry with the one before it, and the files, scores, cases and decisions with their
        entries. It changes nothing.
      </p>
      <Button aria-disabled={isRunning} onClick={() => void run(null)}>
        Run the check
      </Button>
      <form method="post" aria-label="Kept head" onSubmit={checkKeptHead} className="space-y-4">
        <TextField
          name="keptHead"
          label="Kept head"
          hint="The head of an earlier check, as it was copied. The check then also says whether that entry is still in place."
          error={
            result?.kind === 'invalidHead'
              ? 'This is not a head. It is a number, a space and a hash of 64 characters.'
              : undefined
          }
        />
        <Button type="submit" variant="secondary" aria-disabled={isRunning}>
          Check with the kept head
        </Button>
      </form>
      <div role="status">
        {isRunning && <p>Checking…</p>}
        {result?.kind === 'ok' && <ReportSummary report={result.value} />}
        {result && result.kind !== 'ok' && <Message tone="danger">{problem(result)}</Message>}
      </div>
      {result?.kind === 'signInAgain' && <Button onClick={() => void signIn()}>Sign in again</Button>}
      {result?.kind === 'ok' && <Report report={result.value} />}
      <Limits />
    </section>
  );
}

function problem(result: Exclude<ApiResult<AuditReport, CheckFailure>, { kind: 'ok' }>): string {
  switch (result.kind) {
    case 'alreadyRunning':
      return 'Another check is running. Wait a moment and try again.';
    case 'invalidHead':
      return 'The check did not run: the kept head is not valid.';
    case 'unavailable':
      return 'VeriTier cannot be reached now. The check changes nothing, so you can run it again.';
    default:
      return messageFor(result, 'The check gave no usable answer. Try again.');
  }
}

function Limits() {
  return (
    <>
      <h3 className="font-semibold">What the check does not prove</h3>
      <ul className="list-disc space-y-1 pl-6">
        <li>It does not see a change of the personal details or the declared data of a file.</li>
        <li>It does not see a change of the creation time or the version of a file.</li>
        <li>It does not see a change of the entries of a published screening list.</li>
        <li>Whoever removes the last entries together with their rows is only found with a kept head.</li>
        <li>
          Whoever controls the database can write the whole trail again. Only a head that is kept where they cannot
          change it shows that.
        </li>
      </ul>
    </>
  );
}
