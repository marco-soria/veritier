const pages = new Map([
  ['CustomerFile', { path: '/customer-files', text: 'Open the customer file' }],
  ['ReviewCase', { path: '/cases', text: 'Open the case' }],
  ['ScreeningListVersion', { path: '/screening-lists', text: 'Open the screening list' }],
]);

/** The page of what an entry or a failure is about. Null for something without one. */
export function linkTo(subject: string | null, id: string | null): { to: string; text: string } | null {
  const page = pages.get(subject ?? '');
  return page && id !== null ? { to: `${page.path}/${id}`, text: page.text } : null;
}
