import { describe, expect, it } from 'vitest';
import closedLists from './closedLists.json';
import { fieldMessages, messageForField, numberNeededAgain } from './fieldMessages.ts';

// What the use cases can answer, as Domain's parsers have it.
const name = ['required', 'invalid', 'too_long'];
const list = ['required', 'invalid'];
const possible: Record<string, string[]> = {
  givenName: name,
  familyName: name,
  dateOfBirth: ['required', 'invalid', 'under_age', 'over_age'],
  nationality: list,
  countryOfResidence: list,
  documentType: list,
  documentIssuingCountry: list,
  documentNumber: ['required', 'invalid', 'too_short', 'too_long'],
  occupation: list,
  expectedMonthlyVolumeUsd: list,
  sourceOfFunds: list,
  isPoliticallyExposed: ['required'],
};

describe('fieldMessages', () => {
  it('have their own wording for every code of every field', () => {
    const codes = Object.entries(fieldMessages).map(([field, messages]) => [field, Object.keys(messages)]);
    expect(Object.fromEntries(codes)).toEqual(possible);

    const texts = [...Object.values(fieldMessages).flatMap((messages) => Object.values(messages)), numberNeededAgain];
    expect(new Set(texts).size).toBe(texts.length);
  });

  it('use every code of the closed list, and no other', () => {
    expect(new Set(Object.values(possible).flat())).toEqual(new Set(closedLists.fieldCodes));
  });

  it('explain why an edit needs the number', () => {
    expect(messageForField('documentNumber', 'required', true)?.[1]).toBe(numberNeededAgain);
    expect(messageForField('documentNumber', 'required', false)?.[1]).toBe('Enter the document number.');
  });

  it.each([
    ['version', 'required'],
    ['toString', 'required'],
    ['givenName', 'under_age'],
    ['givenName', 'toString'],
  ])('do not know %s %s', (field, code) => {
    expect(messageForField(field, code, false)).toBeNull();
  });
});
