import { describe, expect, it } from 'vitest';
import closedLists from './closedLists.json';
import { countryName, countryOptions, labelFor, labels, type ListName } from './labels.ts';

describe('labels', () => {
  it.each(Object.keys(labels) as ListName[])('cover %s, no more and no less', (list) => {
    expect(Object.keys(labels[list]).sort()).toEqual([...closedLists[list]].sort());
  });

  it('name every country, in alphabetical order', () => {
    expect(countryOptions).toHaveLength(closedLists.countries.length);
    for (const { code, label } of countryOptions) {
      expect(label, code).not.toBe(code);
      expect(label, code).not.toBe('Unknown');
    }
    expect(countryName('PE')).toBe('Peru');
    expect(countryName('XV')).toBe('Kelvaria (invented)');
    expect(countryName('XY')).toBe('Zefronia (invented)');
    expect(countryOptions[0]?.label).toBe('Afghanistan');
  });

  it.each(['Text from the server', 'toString', ''])('do not repeat the unknown code "%s"', (code) => {
    expect(labelFor('status', code)).toBe('Unknown');
    expect(countryName(code)).toBe('Unknown');
  });
});
