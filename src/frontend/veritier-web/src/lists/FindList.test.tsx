import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import closedLists from '../customerFiles/closedLists.json';
import {
  accessOf,
  answers,
  customerFile,
  fileId,
  listPage,
  renderApp,
  reviewCaseItem,
  sentBody,
} from '../testSupport.tsx';
import { searchMessage, searchMessages } from './searchMessages.ts';

const signedIn = { state: 'signedIn' } as const;
const search = '/api/v1/customer-files/search';
const paths = (fetchMock: ReturnType<typeof answers>) => fetchMock.mock.calls.slice(1).map(([path]) => path);
const name = () => screen.getByLabelText('Name');
const apply = () => userEvent.click(screen.getByRole('button', { name: 'Apply' }));
const refused = (code: string) =>
  Response.json({ code: 'invalid_fields', errors: [{ field: 'text', code }] }, { status: 400 });

async function searchFor(text: string, ...responses: Parameters<typeof answers>) {
  const fetchMock = answers(accessOf(), listPage([customerFile]), ...responses);
  const app = renderApp('/customer-files', signedIn);
  await screen.findByText('1 file shown.');
  await userEvent.type(name(), text);
  return { fetchMock, ...app };
}

describe('the name', () => {
  it('is sent only on request, in one body, with the filters', async () => {
    const { fetchMock } = await searchFor(' testp zyx ', listPage([customerFile, { ...customerFile, id: idOf(2) }]));
    expect(name()).toHaveAttribute('autocomplete', 'off');
    expect(name()).toHaveAttribute('spellcheck', 'false');
    expect(fetchMock).toHaveBeenCalledTimes(2);
    await userEvent.selectOptions(screen.getByLabelText('Tier'), 'Enhanced');
    await userEvent.selectOptions(screen.getByLabelText('Order'), 'Oldest first');
    await apply();

    expect(await screen.findByText('2 files shown.')).toHaveAttribute('role', 'status');
    // One request for the name, the filter and the order together.
    expect(paths(fetchMock)).toEqual(['/api/v1/customer-files?order=NewestFirst', search]);
    expect(sentBody(fetchMock, 2)).toEqual({ text: 'testp zyx', tier: 'Enhanced', order: 'OldestFirst' });
    expect(document.title).toBe('Customer files · VeriTier');
  });

  it('goes with the next page', async () => {
    const { fetchMock } = await searchFor(
      'zyx',
      listPage([customerFile], fileId, 2),
      listPage([{ ...customerFile, id: idOf(2) }], null, null),
    );
    await apply();
    await screen.findByText('1 of 2 files shown.');
    await userEvent.click(screen.getByRole('button', { name: 'Show more' }));

    await screen.findByText('2 files shown.');
    expect(sentBody(fetchMock, 3)).toEqual({ text: 'zyx', order: 'NewestFirst', after: fileId });
  });

  it('is there again after a file, for its own list only, and gone after signing out', async () => {
    const { fetchMock, become } = await searchFor(
      'zyx',
      listPage([customerFile]),
      Response.json(customerFile),
      listPage([customerFile]),
      listPage([reviewCaseItem]),
      accessOf(),
      listPage([reviewCaseItem]),
      listPage([customerFile]),
    );
    await apply();
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledTimes(3);
    });
    await userEvent.click(await screen.findByRole('link', { name: 'Zyxwina Testperson' }));
    await screen.findByText('ends in 3456');
    await userEvent.click(screen.getByRole('link', { name: 'All customer files' }));

    expect(name()).toHaveValue('zyx');
    await screen.findByText('1 file shown.');
    expect(paths(fetchMock).at(-1)).toBe(search);
    expect(sentBody(fetchMock, 4)).toEqual({ text: 'zyx', order: 'NewestFirst' });

    await userEvent.click(screen.getByRole('link', { name: 'Cases' }));
    await screen.findByText('1 case shown.');
    expect(name()).toHaveValue('');

    become({ state: 'signedOut', userKey: null });
    become({ state: 'signedIn', userKey: 'user-1' });
    await screen.findByText('1 case shown.');
    await userEvent.click(screen.getByRole('link', { name: 'Customer files' }));
    await screen.findByText('1 file shown.');
    expect(name()).toHaveValue('');
    expect(paths(fetchMock).at(-1)).toBe('/api/v1/customer-files?order=NewestFirst');
  });

  it('is nowhere in the storage or the history of the browser', async () => {
    await searchFor('zyxw', listPage([customerFile]));
    await apply();
    await screen.findByText('1 file shown.');

    const stored = JSON.stringify([
      Object.entries(localStorage),
      Object.entries(sessionStorage),
      window.history.state,
      window.location.href,
    ]);
    expect(stored).not.toContain('zyxw');
  });

  it('that finds nothing is repeated on the page with the filters, and can be cleared', async () => {
    const { fetchMock } = await searchFor('zor', listPage([]), listPage([customerFile]));
    await userEvent.selectOptions(screen.getByLabelText('Status'), 'Draft');
    await apply();

    const empty = 'No files match the name “zor” and the status “Draft”. Clear the search to start again.';
    expect(await screen.findByText(empty)).toHaveAttribute('role', 'status');
    expect(document.title).not.toContain('zor');
    await userEvent.click(screen.getByRole('button', { name: 'Clear' }));

    await screen.findByText('1 file shown.');
    expect(name()).toHaveValue('');
    expect(screen.getByRole('button', { name: 'Apply' })).toHaveFocus();
    expect(screen.queryByRole('button', { name: 'Clear' })).not.toBeInTheDocument();
    expect(paths(fetchMock).at(-1)).toBe('/api/v1/customer-files?order=NewestFirst');
  });

  it('that is refused says why at the field, and stays', async () => {
    await searchFor('z', refused('too_short'));
    await apply();

    expect(await screen.findByText('Nothing was searched. Check the name.')).toHaveAttribute('role', 'status');
    expect(name()).toHaveAccessibleDescription(`The start of any word of the name. ${searchMessages.too_short}`);
    expect(name()).toHaveValue('z');
    expect(screen.queryByRole('listitem')).not.toBeInTheDocument();
  });

  it('stays when the limit is reached, and the page says how long to wait', async () => {
    const limited = () => new Response(null, { status: 429, headers: { 'Retry-After': '17' } });
    const { fetchMock } = await searchFor('zyx', limited(), listPage([customerFile], fileId, 2), limited());
    await apply();

    expect(await screen.findByText('Too many requests. Try again in 17 s.')).toBeVisible();
    expect(name()).toHaveValue('zyx');
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    await screen.findByText('1 of 2 files shown.');
    expect(sentBody(fetchMock, 3)).toEqual({ text: 'zyx', order: 'NewestFirst' });

    // The next page fails alone: what is there stays.
    await userEvent.click(screen.getByRole('button', { name: 'Show more' }));
    expect(await screen.findByText('Too many requests. Try again in 17 s.')).toBeVisible();
    expect(within(screen.getByRole('main')).getAllByRole('listitem')).toHaveLength(1);
    expect(name()).toHaveValue('zyx');
  });
});

describe('the filters and the order', () => {
  const summary = () => screen.getByText(/^Filters and order/);

  it('are closed on a small screen, say how many are not as at the start, and are sent all the same', async () => {
    const fetchMock = answers(
      accessOf(),
      listPage([reviewCaseItem]),
      listPage([reviewCaseItem]),
      listPage([reviewCaseItem]),
    );
    renderApp('/cases?tier=Standard&order=NewestFirst', signedIn);
    await screen.findByText('1 case shown.');
    // Open cases are the start, not a choice.
    expect(summary()).toHaveTextContent(/^Filters and order \(2 active\)$/);
    expect(summary().closest('details')).not.toHaveAttribute('open');

    expect(name()).toHaveAccessibleDescription('The start of any word of the name.');
    await userEvent.type(name(), 'zyx{Enter}');
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledTimes(3);
    });
    expect(sentBody(fetchMock, 2)).toEqual({ text: 'zyx', status: 'Open', tier: 'Standard', order: 'NewestFirst' });
    expect(screen.getByRole('button', { name: 'Apply' })).toHaveFocus();

    await userEvent.click(screen.getByRole('button', { name: 'Clear' }));
    await screen.findByText('1 case shown.');
    expect(summary()).toHaveTextContent(/^Filters and order$/);
  });

  it('are open on a wide one', async () => {
    vi.stubGlobal('matchMedia', () => Object.assign(new EventTarget(), { matches: true }));
    answers(accessOf(), listPage([customerFile]));
    renderApp('/customer-files', signedIn);
    await screen.findByText('1 file shown.');

    expect(summary().closest('details')).toHaveAttribute('open');
    expect(screen.getByLabelText('Status')).toBeVisible();
  });
});

it('the messages are for codes that exist, and an unknown code has one too', () => {
  expect(closedLists.fieldCodes).toEqual(expect.arrayContaining(Object.keys(searchMessages)));
  expect(searchMessage('toString')).toBe(searchMessages.invalid);
});

function idOf(number: number) {
  return `01990000-0000-7000-8000-${number.toString().padStart(12, '0')}`;
}
