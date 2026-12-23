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
