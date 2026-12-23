import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach } from 'vitest';

// Without Vitest globals, Testing Library does not register its own cleanup.
afterEach(cleanup);

// jsdom has no matchMedia. Tests about the theme stub their own.
if (typeof window !== 'undefined') {
  window.matchMedia = () => Object.assign(new EventTarget(), { matches: false }) as MediaQueryList;
}
