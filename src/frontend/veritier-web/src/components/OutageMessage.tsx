import { useLayoutEffect, useRef } from 'react';
import { tryNow, useOutage } from '../api/outage.ts';
import { Button } from './ui/Button.tsx';
import { Message } from './ui/Message.tsx';

/**
 * Once for the whole page, whatever its parts were loading (ADR-0026). Its text stays the same from one try to the next, so a screen
 * reader hears it once, and again when it stops.
 */
export function OutageMessage() {
  const outage = useOutage();
  return (
    // Always in sight: the next page of a list can fail far down. Without a message it takes no room.
    <div className={outage === 'none' ? 'mb-0' : 'sticky top-2 z-10'}>
      <div role="status">
        {outage !== 'none' && (
          <Message tone="danger">
            <p>
              <strong>VeriTier cannot be reached.</strong>{' '}
              {outage === 'trying' ? 'Trying again…' : 'It did not answer several times, so nothing is tried any more.'}
            </p>
            <p>What you see can be out of date.</p>
          </Message>
        )}
      </div>
      {outage !== 'none' && <TryNow isStopped={outage === 'stopped'} />}
    </div>
  );
}

function TryNow({ isStopped }: { isStopped: boolean }) {
  const button = useRef<HTMLDivElement>(null);
  // It goes away when VeriTier is back. Who used it with the keyboard goes on at the top of the page.
  useLayoutEffect(() => {
    const element = button.current;
    return () => {
      if (element?.contains(document.activeElement)) {
        document.querySelector<HTMLElement>('main h1')?.focus();
      }
    };
  }, []);

  return (
    <div ref={button} className="border-l-4 border-danger bg-danger-surface px-4 pb-3">
      <Button onClick={tryNow}>{isStopped ? 'Try again' : 'Try now'}</Button>
    </div>
  );
}
