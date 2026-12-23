import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { accessOf, answers, customerFile, fileId, renderApp } from '../testSupport.tsx';

const idOf = (number: number) => `01990000-0000-7000-8000-${number.toString().padStart(12, '0')}`;
const item = (number: number) => ({ ...customerFile, id: idOf(number), givenName: `Zyx${'a'.repeat(number)}` });
const signedIn = { state: 'signedIn' } as const;

describe('the list', () => {
  it('adds the next page, says how many, and keeps the focus in place', async () => {
    const fetchMock = answers(
      accessOf(),
      Response.json({ items: [item(1), item(2)], next: idOf(2) }),
      Response.json({ items: [item(3)], next: idOf(3) }),
      new Response(null, { status: 500 }),
      Response.json({ items: [item(4), item(5)], next: null }),
    );
    renderApp('/customer-files', signedIn);
    const names = () =>
      within(screen.getByRole('main'))
        .getAllByRole('link')
        .map((link) => link.textContent);
    const showMore = await screen.findByRole('button', { name: 'Show more' });

    await userEvent.click(showMore);
    expect(await screen.findByText('1 more file shown.')).toHaveAttribute('role', 'status');
    expect(names()).toHaveLength(3);
    expect(showMore).toHaveFocus();

    await userEvent.click(showMore);
    expect(await screen.findByText('The next files could not be loaded.')).toBeVisible();
    expect(names()).toHaveLength(3);
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

    expect(await screen.findByText('2 more files shown.')).toBeVisible();
    expect(new Set(names()).size).toBe(5);
    expect(screen.queryByRole('button', { name: 'Show more' })).not.toBeInTheDocument();
    expect(screen.getByText('These are all the files.')).toHaveFocus();
    expect(fetchMock.mock.lastCall?.[0]).toBe(`/api/v1/customer-files?after=${idOf(3)}`);
  });

  it('shows the status and the times', async () => {
    answers(accessOf(), Response.json({ items: [customerFile], next: null }));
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

    expect(await screen.findByRole('heading', { level: 1, name: 'Customer file not found' })).toHaveFocus();
    expect(screen.getByRole('link', { name: 'All customer files' })).toHaveAttribute('href', '/customer-files');
  });

  it('cancels its request when the user leaves', async () => {
    const fetchMock = answers(accessOf(), new Promise<Response>(() => undefined));
    renderApp(`/customer-files/${fileId}`, signedIn);
    await screen.findByText('Loading the customer file…');
    await waitFor(() => {
      expect(fetchMock).toHaveBeenCalledTimes(2);
    });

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
    answers(accessOf(...roles), Response.json({ items: [customerFile], next: null }), Response.json(customerFile));
    renderApp('/customer-files', signedIn);

    await userEvent.click(await screen.findByRole('link', { name: 'Zyxwina Testperson' }));
    await screen.findByText('ends in 3456');
    expect(screen.queryAllByRole('link', { name: 'Edit' })).toHaveLength(mayWrite ? 1 : 0);

    answers(Response.json({ items: [], next: null }));
    await userEvent.click(screen.getByRole('link', { name: 'All customer files' }));
    await screen.findByText('There are no customer files yet.');
    expect(screen.queryAllByRole('link', { name: 'New file' })).toHaveLength(mayWrite ? 1 : 0);
  });
});
