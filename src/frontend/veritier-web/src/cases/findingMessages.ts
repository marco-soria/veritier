import type { FieldError } from '../api/customerFiles.ts';

/** The wording for each code that the api can give for a finding. The rules themselves are only in Domain. */
export const findingMessages = {
  finding: {
    required: 'Say what this hit is.',
    invalid: 'This finding is not in the list. Choose another one.',
  },
  reason: {
    required: 'Choose why this is another person.',
    invalid: 'This reason cannot be used here. Choose another one.',
    same_value: 'The screening found this value to be the same. Choose another reason.',
    not_on_the_list: 'The list does not have this value. Choose another reason.',
  },
} satisfies Record<string, Record<string, string>>;

/** By the name of the control. The api names a finding by its position, as in "findings[0].reason". */
export function findingErrors(errors: FieldError[]): Map<string, string> {
  const found = new Map<string, string>();
  for (const { field, code } of errors) {
    const [, position, name] = /^findings\[(\d+)\]\.(finding|reason)$/.exec(field) ?? [];
    if (position && (name === 'finding' || name === 'reason')) {
      const messages: Record<string, string> = findingMessages[name];
      const message = Object.hasOwn(messages, code) ? messages[code] : undefined;
      if (message) {
        found.set(`${name}-${position}`, message);
      }
    }
  }
  return found;
}
