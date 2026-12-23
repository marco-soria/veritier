import { afterEach, describe, expect, it, vi } from 'vitest';
import { formatDate, formatTime } from './dates.ts';

afterEach(() => {
  vi.unstubAllEnvs();
});

describe.each([
  ['America/Los_Angeles', 480, '20 Dec 2026, 15:30'],
  ['Pacific/Auckland', -780, '21 Dec 2026, 12:30'],
])('in %s', (zone, offset, time) => {
  it('keeps a calendar date and moves a time', () => {
    vi.stubEnv('TZ', zone);
    expect(new Date('2026-12-20T23:30:00Z').getTimezoneOffset()).toBe(offset);

    expect(formatDate('1990-02-03')).toBe('3 February 1990');
    expect(formatDate('2000-01-01')).toBe('1 January 2000');
    expect(formatTime('2026-12-20T23:30:00+00:00')).toBe(time);
  });
});
