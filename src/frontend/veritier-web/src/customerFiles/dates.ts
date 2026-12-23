/** A calendar date (yyyy-MM-dd) is the same day everywhere, so it is read and shown in UTC. */
export const formatDate = (date: string) =>
  new Intl.DateTimeFormat('en-GB', { dateStyle: 'long', timeZone: 'UTC' }).format(new Date(`${date}T00:00:00Z`));

/** A moment, in the user's time zone. */
export const formatTime = (time: string) =>
  new Intl.DateTimeFormat('en-GB', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(time));
