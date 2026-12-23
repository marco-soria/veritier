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
import { Time } from '../components/Time.tsx';
import { Button } from '../components/ui/Button.tsx';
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
  const question = useRef<HTMLDivElement>(null);
  const start = useRef<HTMLButtonElement>(null);
  const wasConfirming = useRef(false);

  // The button of the step before is gone, so the focus goes to what replaced it.
  useEffect(() => {
    if (isConfirming) {
      question.current?.focus();
    } else if (wasConfirming.current) {
      start.current?.focus();
    }
    wasConfirming.current = isConfirming;
  }, [isConfirming]);

  return (
    <>
      <p>
        Edition {edition}, <time dateTime={date}>{formatDate(date)}</time>, {entryCount} entries.
        {isPublished && ' It is published already.'}
      </p>
      {!isPublished && !isConfirming && (
        <Button
          ref={start}
          onClick={() => {
            onConfirming(true);
          }}
        >
          Publish edition {edition}
        </Button>
      )}
      {!isPublished && isConfirming && (
        <Message ref={question} tabIndex={-1} role="group" aria-label={`Publish edition ${edition}?`}>
          <p>
            Publish edition {edition} with {entryCount} entries? It becomes the active version. This cannot be undone.
          </p>
          <div className="flex flex-wrap gap-2">
            <Button aria-disabled={isPublishing} onClick={onPublish}>
              Yes, publish it
            </Button>
            <Button
              variant="secondary"
              aria-disabled={isPublishing}
              onClick={() => {
                if (!isPublishing) {
                  onConfirming(false);
                }
              }}
            >
              Cancel
            </Button>
          </div>
          <p role="status">{isPublishing && 'Publishing…'}</p>
        </Message>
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
          Edition {outcome.list.edition} was published as version {outcome.list.number}.
        </Message>
      );
    case 'alreadyPublished':
      return (
        <Message ref={message} tabIndex={-1}>
          This edition was already published. Nothing was changed.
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
