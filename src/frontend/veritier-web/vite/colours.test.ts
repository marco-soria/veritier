// @vitest-environment node
import { globSync, readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';

const files = ['index.html', 'redirect.html', ...globSync('src/**/*.tsx')].filter((file) => !file.includes('.test.'));

const utilities =
  '(?:bg|text|border(?:-[xytrblse])?|outline|ring|fill|stroke|accent|caret|decoration|divide|shadow|from|via|to|placeholder)';
const palette =
  'white|black|slate|gray|zinc|neutral|stone|red|orange|amber|yellow|lime|green|emerald|teal|cyan|sky|blue|indigo|violet|purple|fuchsia|pink|rose';
const forbidden = [
  // The default palette and arbitrary values: neither has a version per theme.
  new RegExp(`\\b${utilities}-(?:(?:${palette})\\b|[[(])`),
  /\bdark:[^\s]/,
  /\b(?:rgba?|hsla?|oklch|oklab|light-dark)\(/,
  /['"`:\s]#[0-9a-f]{3,8}\b/i,
  /\sstyle=/,
];

describe('colours outside the tokens (ADR-0011)', () => {
  it.each(files)('are not in %s', (file) => {
    // The browser's own bar cannot read a token.
    const text = readFileSync(file, 'utf8').replace(/<meta name="theme-color"[^>]*>/g, '');

    for (const pattern of forbidden) {
      expect(text).not.toMatch(pattern);
    }
  });

  it.each(['bg-red-500', 'text-white', 'bg-[#fff]', 'text-(--x)', 'dark:flex', '"#fff"', ' style="color:red"'])(
    'are recognised: %s',
    (sample) => {
      expect(forbidden.some((pattern) => pattern.test(sample))).toBe(true);
    },
  );
});

const styles = readFileSync('src/styles.css', 'utf8');
const button = readFileSync('src/components/ui/Button.tsx', 'utf8');

function colour(token: string, theme: 'light' | 'dark') {
  const match = new RegExp(`--color-${token}: light-dark\\((#[0-9a-f]{6}), (#[0-9a-f]{6})\\)`).exec(styles);
  const value = match?.[theme === 'light' ? 1 : 2];
  if (!value) {
    throw new Error(`No token ${token}.`);
  }
  return value;
}

/** WCAG 2.2, relative luminance. */
function luminance(hex: string) {
  const [red = 0, green = 0, blue = 0] = [1, 3, 5].map((start) => {
    const part = parseInt(hex.slice(start, start + 2), 16) / 255;
    return part <= 0.04045 ? part / 12.92 : ((part + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * red + 0.7152 * green + 0.0722 * blue;
}

function contrast(one: string, other: string) {
  const [dark = 0, light = 0] = [luminance(one), luminance(other)].sort((a, b) => a - b);
  return (light + 0.05) / (dark + 0.05);
}

describe('the text on a filled button (ADR-0011)', () => {
  it('is measured as WCAG does', () => {
    expect(contrast('#ffffff', '#000000')).toBeCloseTo(21);
    expect(contrast('#777777', '#ffffff')).toBeCloseTo(4.48, 2);
  });

  it.each(
    (['primary', 'danger'] as const).flatMap((variant) =>
      (['light', 'dark'] as const).flatMap((theme) =>
        ['', 'hover:'].map((pointer) => [variant, theme, pointer] as const),
      ),
    ),
  )('can be read: %s, %s %s', (variant, theme, pointer) => {
    const classes = (new RegExp(`${variant}: \`([^\`]+)\``).exec(button)?.[1] ?? '').split(' ');
    // Without a class of its own, the pointer changes nothing.
    const token = (kind: 'bg' | 'text') =>
      [`${pointer}${kind}-`, `${kind}-`]
        .map((start) => classes.find((name) => name.startsWith(start))?.slice(start.length))
        .find((name) => name !== undefined) ?? '';

    expect(contrast(colour(token('text'), theme), colour(token('bg'), theme))).toBeGreaterThanOrEqual(4.5);
  });
});
