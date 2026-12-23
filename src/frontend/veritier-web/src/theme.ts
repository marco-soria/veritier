import { useState, useSyncExternalStore } from 'react';

type Theme = 'light' | 'dark';

/** public/theme.js reads the same key before the first paint. */
export const themeStorageKey = 'veritier.theme';

const systemDark = '(prefers-color-scheme: dark)';

function subscribe(onChange: () => void) {
  const media = window.matchMedia(systemDark);
  media.addEventListener('change', onChange);
  return () => {
    media.removeEventListener('change', onChange);
  };
}

/** The other theme, and a function that switches to it. Without a choice the system decides which one is on screen. */
export function useThemeSwitch(): { other: Theme; switchTheme: () => void } {
  const systemIsDark = useSyncExternalStore(subscribe, () => window.matchMedia(systemDark).matches);
  // The head script has already checked the stored value.
  const [chosen, setChosen] = useState(document.documentElement.dataset.theme);
  const other = (chosen ?? (systemIsDark ? 'dark' : 'light')) === 'dark' ? 'light' : 'dark';

  return {
    other,
    switchTheme: () => {
      document.documentElement.dataset.theme = other;
      setChosen(other);
      try {
        localStorage.setItem(themeStorageKey, other);
      } catch {
        // Storage is blocked: the choice lasts until the page is left.
      }
    },
  };
}
