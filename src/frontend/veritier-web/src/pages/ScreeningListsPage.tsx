import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router';
import { canPublishLists, useMyAccess } from '../access/MyAccess.tsx';
import type { ApiFailure } from '../api/client.ts';
import {
  getAvailableEdition,
  listScreeningLists,
  publishScreeningList,
  type AvailableEdition,
  type PublishFailure,
  type ScreeningList,
} from '../api/screeningLists.ts';
import { useLoad } from '../api/useLoad.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { MayBeYours } from '../components/MayBeYours.tsx';
import { Time } from '../components/Time.tsx';
import { TwoSteps } from '../components/TwoSteps.tsx';
import { Message } from '../components/ui/Message.tsx';
import { formatDate } from '../customerFiles/dates.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

export function ScreeningListsPage() {
  const [result, reload] = useLoad(listScreeningLists);
  const canPublish = canPublishLists(useMyAccess());
  const lists = result?.kind === 'ok' ? result.value : null;

  return (
    <>
      <PageHeading>Screening lists</PageHeading>
      <p>
        Each version is a copy of one edition of the sanctions and PEP list, and never changes. The newest version is
        the active one. Every name is invented.
      </p>
      {canPublish && <Available onChange={reload} />}
      <h2>Published versions</h2>
      <LoadStatus
        result={result}
        loading="Loading screening lists…"
        error="The screening lists could not be loaded."
        onRetry={reload}
      />
      {lists?.length === 0 && <p>No version has been published yet.</p>}
      {lists && lists.length > 0 && (
        <ul className="divide-y divide-line border-y border-line">
          {lists.map((list, index) => (
            <ListRow key={list.id} list={list} isActive={index === 0} />
          ))}
        </ul>
      )}
    </>
  );
}

function ListRow({ list, isActive }: { list: ScreeningList; isActive: boolean }) {
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[1fr_2fr_2fr]">
      <span>
        <Link to={`/screening-lists/${list.id}`}>Version {list.number}</Link>
        {isActive && <strong> Active</strong>}
      </span>
      <span>
        Edition {list.edition}, <time dateTime={list.editionDate}>{formatDate(list.editionDate)}</time>
      </span>
      <span>
        {list.entryCount} entries, threshold {list.threshold.toFixed(2)}
      </span>
      <span className="text-ink-muted sm:col-span-3">
        Published <Time value={list.publishedAt} />
      </span>
    </li>
  );
}

type Outcome = { kind: 'published'; list: ScreeningList } | PublishFailure | ApiFailure;

/** What the source offers. Publishing takes two steps, because it cannot be undone. */
function Available({ onChange }: { onChange: () => void }) {
  const { getAccessToken } = useAuthSession();
  const [result, reload] = useLoad(getAvailableEdition);
  const [isConfirming, setIsConfirming] = useState(false);
  const [isPublishing, setIsPublishing] = useState(false);
  const [outcome, setOutcome] = useState<Outcome | null>(null);
  const available = result?.kind === 'ok' ? result.value : null;

  const publish = async (edition: string) => {
    if (isPublishing) {
      return;
    }

    setIsPublishing(true);
    setOutcome(null);
    const answer = await publishScreeningList(edition, getAccessToken);
    setIsPublishing(false);
    setOutcome(answer.kind === 'ok' ? { kind: 'published', list: answer.value } : answer);
    if (answer.kind === 'ok' || answer.kind === 'alreadyPublished' || answer.kind === 'editionChanged') {
      setIsConfirming(false);
      reload();
      onChange();
    }
  };

  return (
    <section className="space-y-4">
      <h2>Available edition</h2>
      <LoadStatus
        result={result}
        loading="Loading the available edition…"
        error="The available edition could not be loaded."
        onRetry={reload}
      />
      {available && (
        <Publishing
          available={available}
          isConfirming={isConfirming}
          isPublishing={isPublishing}
          onConfirming={(confirming) => {
            setOutcome(null);
            setIsConfirming(confirming);
          }}
          onPublish={() => void publish(available.edition)}
        />
      )}
      {outcome && <PublishOutcome outcome={outcome} onRetry={() => available && void publish(available.edition)} />}
    </section>
  );
}

interface PublishingProps {
  available: AvailableEdition;
  isConfirming: boolean;
  isPublishing: boolean;
  onConfirming: (isConfirming: boolean) => void;
  onPublish: () => void;
}

function Publishing({ available, isConfirming, isPublishing, onConfirming, onPublish }: PublishingProps) {
  const { edition, date, entryCount, isPublished } = available;

  return (
    <>
      <p>
        Edition {edition}, <time dateTime={date}>{formatDate(date)}</time>, {entryCount} entries.
        {isPublished && ' It is published already.'}
      </p>
      {!isPublished && (
        <TwoSteps
          start={`Publish edition ${edition}`}
          question={`Publish edition ${edition}?`}
          confirm="Yes, publish it"
          busy="Publishing…"
          isConfirming={isConfirming}
          isBusy={isPublishing}
          onConfirming={onConfirming}
          onConfirm={onPublish}
        >
          <p>
            Publish edition {edition} with {entryCount} entries? It becomes the active version. This cannot be undone.
          </p>
        </TwoSteps>
      )}
    </>
  );
}

function PublishOutcome({ outcome, onRetry }: { outcome: Outcome; onRetry: () => void }) {
  const message = useRef<HTMLDivElement>(null);
  useEffect(() => {
    message.current?.focus();
  }, [outcome]);

  switch (outcome.kind) {
    case 'published':
      return (
        <Message ref={message} tabIndex={-1}>
          <p>
            Edition {outcome.list.edition} was published as version {outcome.list.number}.
          </p>
          {/* Nobody can be approved before the first version. */}
          {outcome.list.number > 1 && (
            <p>
              The approved files were not compared with it yet. An analyst or a reviewer does that in{' '}
              <Link to="/reviews">Reviews</Link>.
            </p>
          )}
        </Message>
      );
    case 'alreadyPublished':
      return (
        <Message ref={message} tabIndex={-1}>
          <p>This edition was already published. Nothing was changed.</p>
          <MayBeYours failure={outcome} />
        </Message>
      );
    case 'editionChanged':
      return (
        <Message ref={message} tabIndex={-1} tone="danger">
          The available edition changed, so nothing was published. Check the new one first.
        </Message>
      );
    default:
      return <LoadStatus result={outcome} loading="" error="The edition could not be published." onRetry={onRetry} />;
  }
}
