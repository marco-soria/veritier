import { act, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import headScript from '../public/theme.js?raw';
import { ThemeButton } from './layout/ThemeButton.tsx';
import { themeStorageKey } from './theme.ts';

const shownTheme = () => document.documentElement.dataset.theme;
// Vitest does not load the page, so the test runs the file as the page would.
const runHeadScript = () => {
  // eslint-disable-next-line @typescript-eslint/no-implied-eval, @typescript-eslint/no-unsafe-call
  new Function(headScript)();
};

function systemTheme(dark: boolean) {
  const media = Object.assign(new EventTarget(), { matches: dark });
  vi.stubGlobal('matchMedia', () => media);
  return (nowDark: boolean) => {
    act(() => {
      media.matches = nowDark;
      media.dispatchEvent(new Event('change'));
    });
  };
}

function blockStorage() {
  const refuse = () => {
    throw new DOMException('blocked', 'SecurityError');
  };
  vi.spyOn(Storage.prototype, 'getItem').mockImplementation(refuse);
  vi.spyOn(Storage.prototype, 'setItem').mockImplementation(refuse);
}

beforeEach(() => {
  localStorage.clear();
  delete document.documentElement.dataset.theme;
});

describe('the theme', () => {
  it('follows the system live without a choice', () => {
    const change = systemTheme(false);
    runHeadScript();
    render(<ThemeButton />);

    expect(shownTheme()).toBeUndefined();
    expect(screen.getByRole('button', { name: 'Switch to dark theme' })).toBeVisible();
    change(true);
    expect(screen.getByRole('button', { name: 'Switch to light theme' })).toBeVisible();
    expect(shownTheme()).toBeUndefined();
  });

  it('keeps a choice for the next visit, where the head script applies it', async () => {
    systemTheme(false);
    const { unmount } = render(<ThemeButton />);
    await userEvent.click(screen.getByRole('button', { name: 'Switch to dark theme' }));
    expect(shownTheme()).toBe('dark');
    expect(localStorage.getItem(themeStorageKey)).toBe('dark');

    unmount();
    delete document.documentElement.dataset.theme;
    runHeadScript();
    render(<ThemeButton />);

    expect(shownTheme()).toBe('dark');
    expect(screen.getByRole('button', { name: 'Switch to light theme' })).toBeVisible();
  });

  it.each(['', 'system', 'DARK'])('treats the stored value "%s" as no choice', (value) => {
    localStorage.setItem(themeStorageKey, value);
    runHeadScript();

    expect(shownTheme()).toBeUndefined();
  });

  it('still switches when storage is blocked', async () => {
    systemTheme(true);
    blockStorage();
    runHeadScript();
    render(<ThemeButton />);

    await userEvent.click(screen.getByRole('button', { name: 'Switch to light theme' }));

    expect(shownTheme()).toBe('light');
    expect(screen.getByRole('button', { name: 'Switch to dark theme' })).toBeVisible();
  });
});
