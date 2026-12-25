import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router';
import { canRunRetention, useMyAccess } from '../access/MyAccess.tsx';
import type { ApiFailure } from '../api/client.ts';
import { eraseDueFiles, getRetention, type RetentionPeriod, type RetentionStatus } from '../api/retention.ts';
import { useLoad } from '../api/useLoad.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { RunStop } from '../components/RunStop.tsx';
import { TwoSteps } from '../components/TwoSteps.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';
import { formatDate } from '../customerFiles/dates.ts';
import { labelFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

/** The api decides; this only explains. */
export function RetentionPage() {
  const isAllowed = canRunRetention(useMyAccess());
  return (
    <>
      <PageHeading>Retention</PageHeading>
      {isAllowed ? (
        <Retention />
      ) : (
        <>
          <p>Only an admin can erase the data of customers. The privacy notice says how long it is kept.</p>
          <p>
            <Link to="/privacy">Privacy notice</Link>
          </p>
        </>
      )}
    </>
  );
}

/** One run of the user: many short requests, and each file is erased by itself. */
interface Run {
  erased: number;
  refused: string[];
  left: number;
  isCleanupPending: boolean;
  /** Null while it runs. A run ends when the api has no next file, because refused ones stay due. */
  end: 'done' | ApiFailure | null;
  /** The cursor of the next files. */
  after: string | null;
  /** The files of an answer that was lost are not in the sums. */
  hasLostAnswer: boolean;
}

const newRun = (left: number): Run => ({
  erased: 0,
  refused: [],
  left,
  isCleanupPending: false,
  end: null,
  after: null,
  hasLostAnswer: false,
});

const files = (count: number) => `${count.toString()} ${count === 1 ? 'file' : 'files'}`;

/** What a file is called where its name is not needed. */
const shortId = (id: string) => id.slice(0, 13);

function Retention() {
  const { getAccessToken } = useAuthSession();
  const [result, reload] = useLoad(getRetention);
  const [run, setRun] = useState<Run | null>(null);
  const isGone = useRef(false);
  const status = result?.kind === 'ok' ? result.value : null;

  // Leaving the page ends the run after the request that is on its way.
  useEffect(() => {
    isGone.current = false;
    return () => {
      isGone.current = true;
    };
  }, []);

  /** From the start, or on from where a run stopped. */
  const go = async (from: Run) => {
    let current: Run = { ...from, end: null };
    setRun(current);
    while (current.end === null) {
      const answer = await eraseDueFiles(current.after, getAccessToken);
      if (isGone.current) {
        return;
      }

      if (answer.kind !== 'ok') {
        current = { ...current, end: answer, hasLostAnswer: current.hasLostAnswer || answer.kind === 'unavailable' };
      } else {
        const { erased, refused, next, left, isCleanupPending } = answer.value;
        current = {
          ...current,
          erased: current.erased + erased,
          refused: [...current.refused, ...refused],
          left,
          isCleanupPending,
          end: next === null ? 'done' : null,
          after: next,
        };
      }
      setRun(current);
    }

    reload();
  };

  const isRunning = run?.end === null;
  return (
    <>
      {run && <RunMessage run={run} onContinue={() => void go(run)} />}
      {!isRunning && (
        <LoadStatus
          result={result}
          loading="Loading the retention…"
          error="The retention could not be loaded."
          onRetry={reload}
        />
      )}
      {!isRunning && status && <Due status={status} onStart={() => void go(newRun(status.due))} />}
      {status && <Policy status={status} hasNumbers={!isRunning} />}
    </>
  );
}

function Due({
  status: { due, files: first, isCleanupPending },
  onStart,
}: {
  status: RetentionStatus;
  onStart: () => void;
}) {
  const [isConfirming, setIsConfirming] = useState(false);
  return (
    <section className="space-y-4">
      <h2>Due now</h2>
      {due === 0 ? (
        <p>No file is due.</p>
      ) : (
        <>
          <p>
            <strong>
              The period of {files(due)} is over.
              {due > first.length && ` The first ${first.length.toString()}:`}
            </strong>
          </p>
          <ul className="divide-y divide-line border-y border-line">
            {first.map(({ id, status, dueOn }) => (
              <li key={id} className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[2fr_1fr_2fr]">
                <Link to={`/customer-files/${id}`}>File {shortId(id)}</Link>
                <span>{labelFor('status', status)}</span>
                <span className="text-ink-muted">Due since {formatDate(dueOn)}</span>
              </li>
            ))}
          </ul>
          <TwoSteps
            start={due === 1 ? 'Erase the file that is due' : `Erase the ${files(due)} that are due`}
            question={`Erase ${files(due)}?`}
            confirm={due === 1 ? 'Yes, erase it' : 'Yes, erase them'}
            isDanger
            busy=""
            isConfirming={isConfirming}
            isBusy={false}
            onConfirming={setIsConfirming}
            onConfirm={onStart}
          >
            <p>
              Erase the customer data of {files(due)}? <strong>Nothing brings it back.</strong> The empty files and
              their history stay.
            </p>
          </TwoSteps>
        </>
      )}
      {due === 0 && isCleanupPending && (
        <>
          <p>
            The database has not finished cleaning up after an earlier erasure. The data is gone from every page, but
            the database can still hold traces of it.
          </p>
          <Button onClick={onStart}>Clean up now</Button>
        </>
      )}
    </section>
  );
}

const periods = new Map([
  ['RejectedPeriodOver', { name: 'Rejected files', from: 'after the rejection' }],
  ['ClosedPeriodOver', { name: 'Closed files', from: 'after the end of the relationship' }],
  ['DraftPeriodOver', { name: 'Drafts', from: 'after the last change' }],
]);

interface PolicyProps {
  status: RetentionStatus;
  /** Not during a run: they are from before it. */
  hasNumbers: boolean;
}

function Policy({ status: { policyVersion, periods: all }, hasNumbers }: PolicyProps) {
  return (
    <section className="space-y-4">
      <h2>How long data is kept</h2>
      <Message>
        <p>
          <strong>These periods are for this demo and are not legal advice.</strong> Real rules ask to keep the records
          of a customer for years.
        </p>
      </Message>
      <dl className="divide-y divide-line border-y border-line">
        {all.map((period) => (
          <Period key={period.basis} period={period} hasNumber={hasNumbers} />
        ))}
      </dl>
      <p>
        Version {policyVersion} of the policy. Days are counted in UTC. All other files are never due: somebody still
        works on them, or the relationship goes on.
      </p>
      <p>Nothing is erased by itself. An admin starts it here.</p>
    </section>
  );
}

function Period({ period: { basis, days, due }, hasNumber }: { period: RetentionPeriod; hasNumber: boolean }) {
  const words = periods.get(basis);
  return (
    <div className="gap-4 py-2 sm:grid sm:grid-cols-[1fr_2fr]">
      <dt className="text-ink-muted">{words?.name ?? 'Unknown'}</dt>
      <dd>
        {days} days {words?.from}
        {hasNumber && `, ${due.toString()} due now`}
      </dd>
    </div>
  );
}

/** How many refused files are named. */
const named = 10;

/** It has the focus when the run starts and when it ends. In between only the text changes, or a screen reader would never stop. */
function RunMessage({
  run: { erased, refused, left, isCleanupPending, end, hasLostAnswer },
  onContinue,
}: {
  run: Run;
  onContinue: () => void;
}) {
  const message = useRef<HTMLDivElement>(null);
  const isRunning = end === null;
  useEffect(() => {
    message.current?.focus();
  }, [isRunning]);

  const isFine = isRunning || (end === 'done' && refused.length === 0 && !isCleanupPending);
  return (
    <Message ref={message} tabIndex={-1} tone={isFine ? 'info' : 'danger'}>
      {end === null && (
        <>
          <p className="font-semibold">
            Erasing… {files(erased)} erased. {left} due.
          </p>
          <p>You can leave this page: what was erased is saved, and the rest can be erased later.</p>
        </>
      )}
      {end === 'done' && (
        <p className="font-semibold">
          The run is complete. {hasLostAnswer && 'At least '}
          {files(erased)} erased.
        </p>
      )}
      {end !== null && end !== 'done' && (
        <>
          <p>The run stopped. {files(erased)} erased.</p>
          <RunStop end={end} what="erased" onContinue={onContinue} />
        </>
      )}
      {!isRunning && refused.length > 0 && (
        <>
          <p>
            <strong>
              {files(refused.length)} {refused.length === 1 ? 'was' : 'were'} not erased,
            </strong>{' '}
            because {refused.length === 1 ? 'it does' : 'they do'} not agree with the audit trail. An erasure would
            remove the proof. <Link to="/audit">Check the trail in Audit</Link>
          </p>
          {refused.length > named && <p>The first {named}:</p>}
          <ul className="list-disc pl-5">
            {refused.slice(0, named).map((id) => (
              <li key={id}>
                <Link to={`/customer-files/${id}`}>File {shortId(id)}</Link>
              </li>
            ))}
          </ul>
        </>
      )}
      {!isRunning && isCleanupPending && <p>The database has not finished cleaning up. The next run does it again.</p>}
    </Message>
  );
}
