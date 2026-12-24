import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router';
import { canWorkCases, useMyAccess } from '../access/MyAccess.tsx';
import { getCase, type ReviewCase } from '../api/cases.ts';
import type { GetAccessToken } from '../api/client.ts';
import { useLoad } from '../api/useLoad.ts';
import { Comparison } from '../cases/Comparison.tsx';
import { Finding } from '../cases/Finding.tsx';
import { FinishCase } from '../cases/FinishCase.tsx';
import { StartCase } from '../cases/StartCase.tsx';
import { hitsInWords } from '../cases/words.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Time } from '../components/Time.tsx';
import { Message } from '../components/ui/Message.tsx';
import { Explanation } from '../customerFiles/Explanation.tsx';
import { labelFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

export function CasePage() {
  const { id = '' } = useParams();
  return <Detail key={id} id={id} />;
}

function Detail({ id }: { id: string }) {
  const load = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal) => getCase(id, getAccessToken, signal),
    [id],
  );
  const [result, reload] = useLoad(load);
  const canWork = canWorkCases(useMyAccess());
  /** The status that the user's own step gave the case. */
  const [reached, setReached] = useState<string | null>(null);

  if (result?.kind === 'notFound') {
    return (
      <>
        <PageHeading>Case not found</PageHeading>
        <p>
          There is no case at this address. <Link to="/cases">All cases</Link>
        </p>
      </>
    );
  }

  const reviewCase = result?.kind === 'ok' ? result.value : null;
  const reach = (status: string) => {
    setReached(status);
    reload();
  };

  return (
    <>
      <PageHeading title="Case">
        {reviewCase?.customer ? `Case of ${reviewCase.customer.givenName} ${reviewCase.customer.familyName}` : 'Case'}
      </PageHeading>
      {reached && <ReachedNotice key={reached} status={reached} />}
      <LoadStatus result={result} loading="Loading the case…" error="The case could not be loaded." onRetry={reload} />
      {reviewCase && (
        <>
          <Summary reviewCase={reviewCase} />
          {!reviewCase.customer && <NoCustomer reviewCase={reviewCase} />}
          {canWork && reviewCase.status === 'Open' && (
            <StartCase
              reviewCase={reviewCase}
              onStarted={() => {
                reach('InProgress');
              }}
              onLoadCurrent={reload}
            />
          )}
          <section className="space-y-4">
            <h2>Hits</h2>
            {reviewCase.hits.length === 0 && (
              <p>No hits. The case exists because the tier is Enhanced, and a reviewer has to decide.</p>
            )}
            {canWork && reviewCase.status === 'InProgress' ? (
              <FinishCase reviewCase={reviewCase} onFinished={reach} onLoadCurrent={reload} />
            ) : (
              reviewCase.hits.map((hit) => (
                <div key={hit.reference} className="space-y-2">
                  <Comparison customer={reviewCase.customer} hit={hit} />
                  {hit.finding !== null && (
                    <p>
                      Finding: <Finding hit={hit} />
                    </p>
                  )}
                </div>
              ))
            )}
          </section>
          <section className="space-y-4">
            <h2>Due-diligence tier</h2>
            <p className="text-xl font-bold">
              {labelFor('dueDiligenceTier', reviewCase.tier)}, {reviewCase.points} points
            </p>
            {/* The api explains the newest submission only. */}
            {!reviewCase.isEarlierSubmission && <Explanation fileId={reviewCase.customerFileId} hasHits={false} />}
          </section>
        </>
      )}
      <p>
        <Link to="/cases">All cases</Link>
      </p>
    </>
  );
}

function Summary({ reviewCase }: { reviewCase: ReviewCase }) {
  const {
    status,
    fileStatus,
    isEarlierSubmission,
    hits,
    tier,
    openedAt,
    startedAt,
    startedByYou,
    finishedAt,
    finishedByYou,
  } = reviewCase;
  const strong = hits.filter((hit) => hit.strength === 'Strong').length;
  return (
    <section className="space-y-2">
      <p className="text-xl font-bold">{labelFor('reviewCaseStatus', status)}</p>
      <h2>Why this case exists</h2>
      <ul className="list-disc space-y-1 pl-6">
        {hits.length > 0 && <li>{hitsInWords(strong, hits.length - strong)} on the screening list.</li>}
        {tier === 'Enhanced' && <li>The due-diligence tier is Enhanced.</li>}
      </ul>
      <ul className="text-ink-muted">
        <li>
          Opened <Time value={openedAt} />
        </li>
        {startedAt !== null && (
          <li>
            Started <Time value={startedAt} /> {startedByYou ? 'by you' : 'by somebody else'}
          </li>
        )}
        {finishedAt !== null && (
          <li>
            Finished <Time value={finishedAt} /> {finishedByYou ? 'by you' : 'by somebody else'}
          </li>
        )}
      </ul>
      <p>
        <Link to={`/customer-files/${reviewCase.customerFileId}`}>Customer file</Link>:{' '}
        {labelFor('status', fileStatus).toLowerCase()}
        {finishedAt !== null && !isEarlierSubmission && fileStatus === 'Submitted' && '. The decision is on its page'}.
      </p>
    </section>
  );
}

/** The results are of the values that were screened, so other values beside them would contradict them. */
function NoCustomer({ reviewCase }: { reviewCase: ReviewCase }) {
  return (
    <Message>
      <p className="font-semibold">
        {reviewCase.isEarlierSubmission
          ? 'This case belongs to an earlier submission of the file.'
          : reviewCase.fileStatus === 'InReview'
            ? 'The file is in review, so its values can change.'
            : reviewCase.fileStatus === 'Closed'
              ? 'The file is closed.'
              : 'More information was requested, so the file can be edited.'}
      </p>
      <p>
        The values of the customer are not shown here, because they may not be the ones that were compared. The results,
        the list entries and the findings are those of this case.{' '}
        <Link to={`/customer-files/${reviewCase.customerFileId}`}>Open the file with its current values</Link>
      </p>
    </Message>
  );
}

const notices = new Map([
  ['InProgress', 'You started the case. Say what each hit is, and then finish it.'],
  ['Dismissed', 'The case was dismissed.'],
  ['Escalated', 'The case was sent to a reviewer.'],
]);

/** The buttons that had the focus are gone. */
function ReachedNotice({ status }: { status: string }) {
  const message = useRef<HTMLDivElement>(null);
  useEffect(() => {
    message.current?.focus();
  }, []);

  return (
    <Message ref={message} tabIndex={-1}>
      {notices.get(status) ?? 'The case was changed.'}
    </Message>
  );
}
