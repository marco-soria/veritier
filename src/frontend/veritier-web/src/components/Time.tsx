import { formatTime } from '../customerFiles/dates.ts';

export function Time({ value }: { value: string }) {
  return <time dateTime={value}>{formatTime(value)}</time>;
}
