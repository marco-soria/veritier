/** The wording for each code that the api can give for each field. The rules themselves are only in Domain. */
export const fieldMessages = {
  givenName: {
    required: 'Enter the given name.',
    invalid:
      'The given name can have only letters, spaces, apostrophes, hyphens and periods, and needs a letter to compare.',
    too_long: 'The given name is too long. Shorten it.',
  },
  familyName: {
    required: 'Enter the family name.',
    invalid:
      'The family name can have only letters, spaces, apostrophes, hyphens and periods, and needs a letter to compare.',
    too_long: 'The family name is too long. Shorten it.',
  },
  dateOfBirth: {
    // A date control reports a half-typed date as an empty one.
    required: 'Enter the full date of birth: day, month and year.',
    invalid: 'The date of birth is not a date. Check the day, the month and the year.',
    under_age: 'The customer is too young. Only an adult can have a file.',
    over_age: 'The date of birth is too long ago. Check the year.',
  },
  nationality: {
    required: 'Choose the nationality.',
    invalid: 'This nationality is not in the list. Choose another one.',
  },
  countryOfResidence: {
    required: 'Choose the country of residence.',
    invalid: 'This country of residence is not in the list. Choose another one.',
  },
  documentType: {
    required: 'Choose the document type.',
    invalid: 'This document type is not in the list. Choose another one.',
  },
  documentIssuingCountry: {
    required: 'Choose the country that issued the document.',
    invalid: 'This issuing country is not in the list. Choose another one.',
  },
  documentNumber: {
    required: 'Enter the document number.',
    invalid: 'The document number can have only the letters A to Z, digits, spaces, hyphens and periods.',
    too_short: 'The document number is too short. Check that it is complete.',
    too_long: 'The document number is too long. Check it for extra characters.',
  },
  occupation: {
    required: 'Choose the occupation.',
    invalid: 'This occupation is not in the list. Choose another one.',
  },
  expectedMonthlyVolumeUsd: {
    required: 'Choose the expected monthly volume.',
    invalid: 'This monthly volume is not in the list. Choose another one.',
  },
  sourceOfFunds: {
    required: 'Choose the source of funds.',
    invalid: 'This source of funds is not in the list. Choose another one.',
  },
  isPoliticallyExposed: {
    required: 'Say whether the customer is a politically exposed person.',
  },
} satisfies Record<string, Record<string, string>>;

export type FieldName = keyof typeof fieldMessages;

/** In an edit the api asks for the number only when the document changed: it cannot be kept then (ADR-0009). */
export const numberNeededAgain =
  'Enter the document number again. It is needed because the document type or the issuing country changed.';

export type FieldErrors = Partial<Record<FieldName, string>>;

/** Null for a field or a code that the SPA does not know. */
export function messageForField(field: string, code: string, isEdit: boolean): [FieldName, string] | null {
  if (!Object.hasOwn(fieldMessages, field)) {
    return null;
  }

  const name = field as FieldName;
  if (isEdit && name === 'documentNumber' && code === 'required') {
    return [name, numberNeededAgain];
  }

  const messages: Record<string, string> = fieldMessages[name];
  const message = Object.hasOwn(messages, code) ? messages[code] : undefined;
  return message ? [name, message] : null;
}
