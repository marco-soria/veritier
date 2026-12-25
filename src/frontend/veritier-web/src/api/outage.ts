import { useSyncExternalStore } from 'react';

/** In seconds. Each one gets up to half as much again, by chance, so that the open pages do not all come back at once. */
const pauses = [2, 4, 8, 16, 30];

/** "trying" also while a pause goes on. "stopped" waits for the user. */
export type Outage = 'none' | 'trying' | 'stopped';

/** One for the whole page, whatever the number of its parts. */
let outage: Outage = 'none';
let tries = 0;
let pause: { over: Promise<void>; end: () => void } | null = null;
/** The reads that have no answer yet. The outage is over when the last one leaves. */
const unanswered = new Set<object>();
const listeners = new Set<() => void>();

function become(next: Outage) {
  if (outage !== next) {
    outage = next;
    listeners.forEach((listener) => {
      listener();
    });
  }
}

function startPause(atLeastSeconds: number) {
  const seconds = pauses[tries++];
  let timer: number | undefined;
  let resolve = () => {};
  const over = new Promise<void>((done) => {
    resolve = done;
  });
  const end = () => {
    window.clearTimeout(timer);
    document.removeEventListener('visibilitychange', end);
    pause = null;
    resolve();
  };
  if (seconds !== undefined) {
    timer = window.setTimeout(
      () => {
        // Nobody looks at the page. It goes on when somebody does.
        if (document.hidden) {
          document.addEventListener('visibilitychange', end);
        } else {
          end();
        }
      },
      Math.max(seconds, atLeastSeconds) * (1 + Math.random() / 2) * 1000,
    );
  }
  become(seconds === undefined ? 'stopped' : 'trying');
  return (pause = { over, end });
}

/** Ends the pause for every part of the page. After it stopped, it begins again with the first pause. */
export function tryNow() {
  if (outage === 'stopped') {
    tries = 0;
    become('trying');
  }
  pause?.end();
}

/**
 * Asks again while VeriTier cannot be reached (ADR-0026). Only for a read: it changes nothing, so it can be repeated. It never gives up
 * by itself: it waits for the user after the last pause, or until the signal says that nobody wants the answer any more.
 */
export async function askUntilAnswered<T extends { kind: string; retryAfterSeconds?: number | null }>(
  ask: () => Promise<T>,
  signal: AbortSignal | undefined,
): Promise<T> {
  let answer = await ask();
  const read = {};
  const left = new Promise<void>((resolve) => {
    signal?.addEventListener('abort', () => {
      resolve();
    });
  });
  try {
    while (answer.kind === 'unavailable' && !signal?.aborted) {
      unanswered.add(read);
      await Promise.race([(pause ?? startPause(answer.retryAfterSeconds ?? 0)).over, left]);
      if (!signal?.aborted) {
        answer = await ask();
      }
    }
    return answer;
  } finally {
    if (unanswered.delete(read) && unanswered.size === 0) {
      pause?.end();
      tries = 0;
      become('none');
    }
  }
}

const subscribe = (listener: () => void) => {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
};

export const useOutage = () => useSyncExternalStore(subscribe, () => outage);
