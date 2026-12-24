import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import {
  accessOf,
  answers,
  answersWithHistory,
  assessment,
  auditEntry,
  customerFile,
  decisionAnswers,
  erasedFile,
  fileId,
  listPage,
  noCase,
  refusedDecisions,
  renderApp,
  settled,
  submittedFile,
} from '../testSupport.tsx';

const idOf = (number: number) => `01990000-0000-7000-8000-${number.toString().padStart(12, '0')}`;
const item = (number: number) => ({ ...customerFile, id: idOf(number), givenName: `Zyx${'a'.repeat(number)}` });
const signedIn = { state: 'signedIn' } as const;
/** Without the first request, which asks who the user is. */
const paths = (fetchMock: ReturnType<typeof answers>) => fetchMock.mock.calls.slice(1).map(([path]) => path);

describe('the list', () => {
  it('adds the next page, says how many, and keeps the focus in place', async () => {
    const fetchMock = answers(
      accessOf(),
      listPage([item(1), item(2)], idOf(2), 5),
      listPage([item(3)], idOf(3), null),
      new Response(null, { status: 500 }),
      listPage([item(4), item(5)], null, null),
    );
    renderApp('/customer-files', signedIn);
    const names = () =>
      within(screen.getByRole('main'))
        .getAllByRole('link')
        .map((link) => link.textContent);
    const showMore = await screen.findByRole('button', { name: 'Show more' });

    await userEvent.click(showMore);
    expect(await screen.findByText('3 of 5 files shown.')).toHaveAttribute('role', 'status');
    expect(screen.getByText('1 more file shown.')).not.toHaveAttribute('role');
    expect(names()).toHaveLength(3);
    expect(showMore).toHaveFocus();

    await userEvent.click(showMore);
    expect(await screen.findByText('The next files could not be loaded.')).toBeVisible();
    expect(names()).toHaveLength(3);
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('2 more files shown.')).toBeVisible();
    expect(screen.getByText('5 files shown.')).toHaveAttribute('role', 'status');
    expect(new Set(names()).size).toBe(5);
    expect(screen.queryByRole('button', { name: 'Show more' })).not.toBeInTheDocument();
    expect(screen.getByText('These are all the files.')).toHaveFocus();
    expect(fetchMock.mock.lastCall?.[0]).toBe(`/api/v1/customer-files?order=NewestFirst&after=${idOf(3)}`);
  });

  it('shows the status and the times', async () => {
    answers(accessOf(), listPage([customerFile]));
    renderApp('/customer-files', signedIn);

    const row = await screen.findByRole('listitem');
    expect(within(row).getByRole('link', { name: 'Zyxwina Testperson' })).toHaveAttribute(
      'href',
      `/customer-files/${fileId}`,
    );
    expect(row).toHaveTextContent('Draft');
    expect(row).toHaveTextContent(/Created 20 Dec 2026/);
    expect(row).toHaveTextContent(/Updated 21 Dec 2026/);
    expect(screen.queryByRole('button', { name: 'Show more' })).not.toBeInTheDocument();
  });
});

describe('the filters', () => {
  const page = (...numbers: number[]) => listPage(numbers.map(item));

  it('come from the address, follow "Show more", and say how many files are shown', async () => {
    const fetchMock = answers(accessOf(), listPage([item(1), item(2)], idOf(2), 5), listPage([item(3)], null, null));
    renderApp('/customer-files?tier=Enhanced&status=Submitted', signedIn);

    expect(await screen.findByText('2 of 5 files shown.')).toHaveAttribute('role', 'status');
    expect(screen.getByLabelText('Status')).toHaveDisplayValue('Submitted');
    expect(screen.getByLabelText('Tier')).toHaveDisplayValue('Enhanced');
    await userEvent.click(screen.getByRole('button', { name: 'Show more' }));
    await screen.findByText('1 more file shown.');

    const filters = '/api/v1/customer-files?status=Submitted&tier=Enhanced&order=NewestFirst';
    expect(paths(fetchMock)).toEqual([filters, `${filters}&after=${idOf(2)}`]);
  });

  it('apply on request, and an empty result offers to clear them', async () => {
    const fetchMock = answers(accessOf(), page(1, 2), page(), page(1, 2));
    renderApp('/customer-files', signedIn);
    await screen.findByText('2 files shown.');
    expect(screen.queryByRole('button', { name: 'Clear' })).not.toBeInTheDocument();

    await userEvent.selectOptions(screen.getByLabelText('Tier'), 'Standard');
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(2);
    await userEvent.click(screen.getByRole('button', { name: 'Apply' }));
    expect(
      await screen.findByText('No files match the tier “Standard”. Clear the search to start again.'),
    ).toHaveAttribute('role', 'status');
    expect(screen.queryByRole('listitem')).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Clear' }));
    await screen.findByText('2 files shown.');
    expect(screen.getByRole('button', { name: 'Apply' })).toHaveFocus();
    expect(screen.getByLabelText('Tier')).toHaveDisplayValue('All');
    expect(paths(fetchMock)).toEqual([
      '/api/v1/customer-files?order=NewestFirst',
      '/api/v1/customer-files?tier=Standard&order=NewestFirst',
      '/api/v1/customer-files?order=NewestFirst',
    ]);
  });

  it('never show the files of the filters before', async () => {
    answers(accessOf(), page(1, 2), new Promise<Response>(() => undefined));
    renderApp('/customer-files', signedIn);
    await screen.findByText('2 files shown.');

    await userEvent.selectOptions(screen.getByLabelText('Status'), 'Draft');
    await userEvent.click(screen.getByRole('button', { name: 'Apply' }));

    expect(await screen.findByText('Loading the files…')).toBeVisible();
    expect(screen.queryByRole('listitem')).not.toBeInTheDocument();
  });

  it('applied again without a change load the list again', async () => {
    const fetchMock = answers(accessOf(), page(1), page(1, 2));
    renderApp('/customer-files', signedIn);
    await screen.findByText('1 file shown.');

    await userEvent.click(screen.getByRole('button', { name: 'Apply' }));

    await screen.findByText('2 files shown.');
    expect(paths(fetchMock)).toEqual([
      '/api/v1/customer-files?order=NewestFirst',
      '/api/v1/customer-files?order=NewestFirst',
    ]);
  });

  it('offer every state', async () => {
    answers(accessOf(), page(1));
    renderApp('/customer-files', signedIn);
    await screen.findByText('1 file shown.');

    const options = within(screen.getByLabelText('Status')).getAllByRole('option');
    expect(options.map(({ textContent }) => textContent)).toEqual([
      'All',
      'Draft',
      'Submitted',
      'Information requested',
      'Approved',
      'Rejected',
      'In review',
      'Closed',
      'Erased',
    ]);
  });

  it('ignore what is in no list', async () => {
    const fetchMock = answers(accessOf(), page(1));
    renderApp('/customer-files?tier=Synthetic&status=draft', signedIn);

    await screen.findByText('1 file shown.');
    expect(paths(fetchMock)).toEqual(['/api/v1/customer-files?order=NewestFirst']);
  });
});

describe('an erased file', () => {
  const name = 'Erased file 01990000-0000';

  it('is in the list with the start of its id, and without a tier', async () => {
    answers(accessOf(), listPage([erasedFile, customerFile]));
    renderApp('/customer-files', signedIn);

    const link = await screen.findByRole('link', { name });
    expect(link).toHaveAttribute('href', `/customer-files/${fileId}`);
    const row = screen.getAllByRole('listitem')[0];
    expect(row).toHaveTextContent(`${name}Erased`);
    expect(row).not.toHaveTextContent(/null|undefined|tier/);
    expect(screen.getByRole('link', { name: 'Zyxwina Testperson' })).toBeVisible();
  });

  it('has only its history, and asks for nothing else', async () => {
    const fetchMock = answersWithHistory(
      [listPage([auditEntry, { ...auditEntry, sequence: 99, action: 'ReviewCaseOpened', subject: 'ReviewCase' }])],
      accessOf('Analyst', 'Admin'),
      Response.json(erasedFile),
    );
    renderApp(`/customer-files/${fileId}`, signedIn);

    expect(await screen.findByRole('heading', { level: 1, name })).toBeVisible();
    expect(document.title).toBe('Customer file · VeriTier');
    expect(screen.getByText('This file was erased.')).toBeVisible();
    expect(screen.getByText(/The period after the end of the relationship was over\./)).toHaveTextContent(
      /^Erased .*2 Jan 2027/,
    );
    expect(await screen.findByText('Case opened')).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Open the case' })).not.toBeInTheDocument();
    expect(screen.getAllByRole('heading', { level: 2 }).map(({ textContent }) => textContent)).toEqual(['History']);
    expect(within(screen.getByRole('main')).queryByRole('button')).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
    expect(paths(fetchMock)).toEqual([`/api/v1/customer-files/${fileId}`]);
  });

  it('cannot be edited by its address', async () => {
    answers(accessOf('Analyst'), Response.json(erasedFile));
    renderApp(`/customer-files/${fileId}/edit`, signedIn);

    expect(await screen.findByText(/was erased, so nobody can edit it/)).toBeVisible();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
  });
});

it('a closed file keeps its data, says that it is final and offers nothing', async () => {
  answers(
    accessOf('Analyst', 'Reviewer'),
    Response.json({
      ...submittedFile,
      status: 'Closed',
      nextReviewOn: '2028-12-24',
      erasableOn: '2027-01-02',
      closing: { reason: 'NoAnswer', closedAt: '2026-12-26T10:00:00+00:00' },
    }),
    Response.json(assessment),
    noCase(),
    ...decisionAnswers(refusedDecisions('not_submitted')),
  );
  renderApp(`/customer-files/${fileId}`, signedIn);

  expect(await screen.findByRole('heading', { level: 1, name: 'Zyxwina Testperson' })).toBeVisible();
  expect(await screen.findByText('This file is closed. This is final.')).toBeVisible();
  expect(screen.getByText(/ended\. The customer never answered\.$/)).toBeVisible();
  expect(screen.getByText('2 January 2027').closest('p')).toHaveTextContent(
    /^The data of this customer can be erased from/,
  );
  expect(screen.queryByText(/Next review/)).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
  expect(within(screen.getByRole('main')).queryByRole('button')).not.toBeInTheDocument();
});

describe('the detail', () => {
  it('shows labels instead of codes, and never the name in the title', async () => {
    answers(accessOf(), Response.json(customerFile));
    renderApp(`/customer-files/${fileId}`, signedIn);

    expect(await screen.findByRole('heading', { level: 1, name: 'Zyxwina Testperson' })).toBeVisible();
    expect(document.title).toBe('Customer file · VeriTier');
    const main = screen.getByRole('main');
    for (const text of ['3 February 1990', 'Peru', 'Brazil', 'ends in 3456', 'Under 1,000', 'No', 'Draft']) {
      expect(main).toHaveTextContent(text);
    }
    expect(main).not.toHaveTextContent('Under1000');
  });

  it.each([
    ['Submitted', 'Submitted'],
    ['StatusOfANewerRelease', 'Unknown'],
  ])('offers no edit of a file that is %s', async (status, label) => {
    answers(accessOf('Analyst'), Response.json({ ...customerFile, status }));
    renderApp(`/customer-files/${fileId}`, signedIn);

    expect(await screen.findByText(label)).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
  });

  it('says that a file does not exist, with a way back', async () => {
    answers(accessOf(), Response.json({ code: 'customer_file_not_found' }, { status: 404 }));
    renderApp(`/customer-files/${fileId}`, signedIn);

    const heading = await screen.findByRole('heading', { level: 1, name: 'Customer file not found' });
    // The focus moves in an effect, just after the heading appears.
    await waitFor(() => {
      expect(heading).toHaveFocus();
    });
    expect(screen.getByRole('link', { name: 'All customer files' })).toHaveAttribute('href', '/customer-files');
  });

  it('cancels its request when the user leaves', async () => {
    const fetchMock = answers(accessOf(), new Promise<Response>(() => undefined));
    renderApp(`/customer-files/${fileId}`, signedIn);
    await screen.findByText('Loading the customer file…');
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await userEvent.click(screen.getByRole('link', { name: 'Privacy notice' }));

    expect(fetchMock.mock.calls[1]?.[1]?.signal?.aborted).toBe(true);
  });
});

describe('who sees what', () => {
  it.each([
    [['Analyst'], true],
    [['Reviewer'], true],
    [['Admin'], false],
    [['Admin', 'Analyst'], true],
    [[], false],
  ])('%j may write: %s', async (roles, mayWrite) => {
    answers(accessOf(...roles), listPage([customerFile]), Response.json(customerFile));
    renderApp('/customer-files', signedIn);

    await userEvent.click(await screen.findByRole('link', { name: 'Zyxwina Testperson' }));
    await screen.findByText('ends in 3456');
    expect(screen.queryAllByRole('link', { name: 'Edit' })).toHaveLength(mayWrite ? 1 : 0);

    answers(listPage([]));
    await userEvent.click(screen.getByRole('link', { name: 'All customer files' }));
    await screen.findByText('There are no customer files yet.');
    expect(screen.queryAllByRole('link', { name: 'New file' })).toHaveLength(mayWrite ? 1 : 0);
  });
});
