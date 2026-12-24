/** The wording for each code that the api can give for the text of a search. The rules themselves are only in Application. */
export const searchMessages = {
  invalid: 'Use letters. A name is found by the start of its words.',
  too_short: 'Type at least 2 letters of the name.',
  too_long: 'This is too long for a search. Type a part of the name.',
} satisfies Record<string, string>;

export const searchMessage = (code: string): string =>
  Object.hasOwn(searchMessages, code) ? searchMessages[code as keyof typeof searchMessages] : searchMessages.invalid;
