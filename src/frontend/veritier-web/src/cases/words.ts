/** "1 strong hit and 2 weak hits". */
export function hitsInWords(strong: number, weak: number): string {
  const parts = [count(strong, 'strong hit'), count(weak, 'weak hit')].filter((text) => text !== null);
  return parts.length === 0 ? 'No hits' : parts.join(' and ');
}

const count = (number: number, what: string) =>
  number === 0 ? null : `${number.toString()} ${what}${number === 1 ? '' : 's'}`;
