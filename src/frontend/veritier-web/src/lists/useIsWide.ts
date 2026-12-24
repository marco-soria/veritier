import { useSyncExternalStore } from 'react';

/** The `sm` width of Tailwind, where a form gets its second column. */
const wide = '(width >= 40rem)';

function subscribe(onChange: () => void) {
  const media = window.matchMedia(wide);
  media.addEventListener('change', onChange);
  return () => {
    media.removeEventListener('change', onChange);
  };
}

export const useIsWide = (): boolean => useSyncExternalStore(subscribe, () => window.matchMedia(wide).matches);
