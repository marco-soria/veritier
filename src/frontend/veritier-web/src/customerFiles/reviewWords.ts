import { formatDate } from './dates.ts';

/** The days come from the api, so that the page and the api never disagree about today. */
export const dueInWords = (dueOn: string, daysUntilDue: number): string =>
  daysUntilDue === 0 ? 'Due today' : `${daysUntilDue < 0 ? 'Overdue since' : 'Due on'} ${formatDate(dueOn)}`;
