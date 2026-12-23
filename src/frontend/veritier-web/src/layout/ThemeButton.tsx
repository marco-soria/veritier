import { useThemeSwitch } from '../theme.ts';

const icons = {
  light:
    'M12 7a5 5 0 1 0 0 10a5 5 0 1 0 0-10M12 1v3M12 20v3M1 12h3M20 12h3M4.2 4.2l2.1 2.1M17.7 17.7l2.1 2.1M4.2 19.8l2.1-2.1M17.7 6.3l2.1-2.1',
  dark: 'M20.5 14.5A9 9 0 1 1 9.5 3.5A7 7 0 0 0 20.5 14.5Z',
};

export function ThemeButton() {
  const { other, switchTheme } = useThemeSwitch();
  const name = `Switch to ${other} theme`;

  return (
    <button
      type="button"
      aria-label={name}
      title={name}
      onClick={switchTheme}
      className="inline-flex size-11 items-center justify-center rounded-md border border-control text-ink-muted hover:text-ink"
    >
      <svg
        aria-hidden="true"
        viewBox="0 0 24 24"
        className="size-5 fill-none stroke-current stroke-2"
        strokeLinecap="round"
        strokeLinejoin="round"
      >
        <path d={icons[other]} />
      </svg>
    </button>
  );
}
