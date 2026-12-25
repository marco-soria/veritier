import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { accessOf, answers, renderApp, screeningEntry, screeningList, sentBody, settled } from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
const available = { edition: '2026-12', date: '2026-12-01', entryCount: 240, isPublished: false };

/** Two requests start together on this page, so the answers go by address. */
function serve(state: { lists: object[]; isPublished: boolean; publish: () => Response }, ...roles: string[]) {
  const fetchMock = vi.fn<typeof fetch>((input, init) => {
    const path = input as string;
    if (path === '/api/v1/me') {
      return Promise.resolve(accessOf(...roles));
    }
    if (path.endsWith('/available')) {
      return Promise.resolve(Response.json({ ...available, isPublished: state.isPublished }));
    }
    return Promise.resolve(init?.method === 'POST' ? state.publish() : Response.json(state.lists));
  });
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

const posts = (fetchMock: ReturnType<typeof serve>) =>
  fetchMock.mock.calls.flatMap(([, init], index) => (init?.method === 'POST' ? [sentBody(fetchMock, index)] : []));

describe('the versions', () => {
  it.each([[['Analyst']], [['Reviewer']], [[]]])('%j reads them and sees no way to publish', async (roles) => {
    const older = { ...screeningList, id: screeningList.id.replace('b1', 'b2'), edition: '2026-11' };
    const fetchMock = serve(
      { lists: [{ ...screeningList, number: 2 }, older], isPublished: false, publish: () => Response.error() },
      ...roles,
    );
    renderApp('/screening-lists', signedIn);

    const [newest, second] = await screen.findAllByRole('listitem');
    expect(newest).toHaveTextContent(/Version 2 Active.*Edition 2026-12, 1 December 2026.*240 entries, threshold 0.88/);
    expect(second).toHaveTextContent('Version 1');
    expect(second).not.toHaveTextContent('Active');
    expect(screen.queryByText('Available edition')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Publish/ })).not.toBeInTheDocument();
    await settled();
    expect(fetchMock.mock.calls.some(([path]) => (path as string).endsWith('/available'))).toBe(false);
  });
});

describe('publishing', () => {
  let state: Parameters<typeof serve>[0];
  beforeEach(() => {
    state = {
      lists: [],
      isPublished: false,
      publish: () => {
        state.lists = [screeningList];
        state.isPublished = true;
        return Response.json(screeningList, { status: 201 });
      },
    };
  });

  const openQuestion = async () => {
    await userEvent.click(await screen.findByRole('button', { name: 'Publish edition 2026-12' }));
    return screen.getByRole('group', { name: 'Publish edition 2026-12?' });
  };

  it('takes two steps, says that it cannot be undone, and shows the new version', async () => {
    const fetchMock = serve(state, 'Admin');
    renderApp('/screening-lists', signedIn);
    expect(await screen.findByText('No version has been published yet.')).toBeVisible();

    const question = await openQuestion();
    expect(question).toHaveFocus();
    expect(question).toHaveTextContent('This cannot be undone.');
    expect(posts(fetchMock)).toEqual([]);

    await userEvent.click(within(question).getByRole('button', { name: 'Yes, publish it' }));

    const message = (await screen.findByText('Edition 2026-12 was published as version 1.')).parentElement;
    expect(message).toHaveFocus();
    // Nobody was approved before the first version.
    expect(message).not.toHaveTextContent('compared');
    expect(await screen.findByRole('link', { name: 'Version 1' })).toBeVisible();
    expect(await screen.findByText(/It is published already/)).toBeVisible();
    expect(screen.queryByRole('button', { name: /Publish/ })).not.toBeInTheDocument();
    expect(posts(fetchMock)).toEqual([{ edition: '2026-12' }]);
  });

  it('says after a later version that the approved files were not compared yet', async () => {
    state.publish = () => Response.json({ ...screeningList, number: 2 }, { status: 201 });
    serve(state, 'Admin');
    renderApp('/screening-lists', signedIn);

    await userEvent.click(within(await openQuestion()).getByRole('button', { name: 'Yes, publish it' }));

    const words = await screen.findByText(/The approved files were not compared with it yet\./);
    expect(words.parentElement).toHaveFocus();
    expect(within(words).getByRole('link', { name: 'Reviews' })).toHaveAttribute('href', '/reviews');
  });

  it('can be cancelled, and gives the focus back', async () => {
    const fetchMock = serve(state, 'Admin');
    renderApp('/screening-lists', signedIn);

    const question = await openQuestion();
    await userEvent.click(within(question).getByRole('button', { name: 'Cancel' }));

    expect(screen.getByRole('button', { name: 'Publish edition 2026-12' })).toHaveFocus();
    expect(posts(fetchMock)).toEqual([]);
  });

  it.each([
    [409, 'edition_already_published', 'This edition was already published. Nothing was changed.'],
    [409, 'edition_changed', /The available edition changed/],
    [500, '', 'The edition could not be published.'],
  ])('explains %i %s', async (status, code, message) => {
    state.publish = () => Response.json({ code }, { status });
    serve(state, 'Admin');
    renderApp('/screening-lists', signedIn);

    await userEvent.click(within(await openQuestion()).getByRole('button', { name: 'Yes, publish it' }));

    expect(await screen.findByText(message)).toBeVisible();
  });
});

describe('the entries', () => {
  it('shows labels, the missing parts and the next page, and no name in the title', async () => {
    const bare = {
      reference: 'SAN-0002',
      kind: 'Sanctions',
      name: 'Belmira Tostrevo',
      otherNames: [],
      dateOfBirth: null,
      nationalities: [],
    };
    const fetchMock = answers(
      accessOf(),
      Response.json({ list: screeningList, items: [screeningEntry], next: 'PEP-0001' }),
      Response.json({ list: screeningList, items: [bare], next: null }),
    );
    renderApp(`/screening-lists/${screeningList.id}`, signedIn);

    expect(await screen.findByRole('heading', { level: 1, name: 'Screening list, version 1' })).toBeVisible();
    expect(document.title).toBe('Screening list · VeriTier');
    expect(screen.getByText(/Every name on this list is invented/)).toBeVisible();
    const row = screen.getByRole('listitem');
    for (const text of [
      'PEP-0001',
      'Politically exposed person',
      'Zorvan Quillmar',
      'Also: Zorvan Bestrane',
      '6 May 1960',
      'Peru and Chile',
    ]) {
      expect(row).toHaveTextContent(text);
    }

    await userEvent.click(screen.getByRole('button', { name: 'Show more' }));

    expect(await screen.findByText('1 more entry shown.')).toBeVisible();
    expect(screen.getAllByRole('listitem')[1]).toHaveTextContent('Date of birth unknown, nationality unknown');
    expect(screen.getByText('These are all the entries.')).toHaveFocus();
    expect(fetchMock.mock.lastCall?.[0]).toBe(`/api/v1/screening-lists/${screeningList.id}/entries?after=PEP-0001`);
  });

  it('says that a list does not exist, with a way back', async () => {
    answers(accessOf(), Response.json({ traceId: 'synthetic' }, { status: 404 }));
    renderApp(`/screening-lists/${screeningList.id}`, signedIn);

    await waitFor(() => {
      expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Screening list not found');
    });
    expect(screen.getByRole('link', { name: 'All screening lists' })).toHaveAttribute('href', '/screening-lists');
  });
});
