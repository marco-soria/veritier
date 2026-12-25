import { describe, expect, it, vi } from 'vitest';
import { answers, screeningEntry, screeningList, sentBody } from '../testSupport.tsx';
import {
  getAvailableEdition,
  listScreeningEntries,
  listScreeningLists,
  publishScreeningList,
} from './screeningLists.ts';

const token = () => Promise.resolve('synthetic-token');
const available = { edition: '2026-12', date: '2026-12-01', entryCount: 240, isPublished: false };
const page = { list: screeningList, items: [screeningEntry], next: 'PEP-0001' };

describe('reading', () => {
  it('returns the versions, the available edition and a page of entries', async () => {
    const fetchMock = answers(Response.json([screeningList]), Response.json(available), Response.json(page));

    expect(await listScreeningLists(token)).toEqual({ kind: 'ok', value: [screeningList] });
    expect(await getAvailableEdition(token)).toEqual({ kind: 'ok', value: available });
    expect(await listScreeningEntries(screeningList.id, token, undefined, 'PEP-0001')).toEqual({
      kind: 'ok',
      value: page,
    });
    expect(fetchMock.mock.calls.map(([path]) => path)).toEqual([
      '/api/v1/screening-lists',
      '/api/v1/screening-lists/available',
      `/api/v1/screening-lists/${screeningList.id}/entries?after=PEP-0001`,
    ]);
  });

  it.each(Object.keys(screeningList))('refuses a version without %s', async (field) => {
    answers(Response.json([{ ...screeningList, [field]: undefined }]));

    expect(await listScreeningLists(token)).toEqual({ kind: 'error' });
  });

  it.each(Object.keys(available))('refuses an edition without %s', async (field) => {
    answers(Response.json({ ...available, [field]: undefined }));

    expect(await getAvailableEdition(token)).toEqual({ kind: 'error' });
  });

  it.each([
    ...Object.keys(screeningEntry).map((field) => ({ ...page, items: [{ ...screeningEntry, [field]: undefined }] })),
    { ...page, next: '../me' },
    { ...page, list: null },
    { list: screeningList, items: [] },
  ])('refuses the page %j', async (body) => {
    answers(Response.json(body));

    expect(await listScreeningEntries(screeningList.id, token)).toEqual({ kind: 'error' });
  });

  it('knows a list that does not exist', async () => {
    answers(Response.json({ traceId: 'synthetic' }, { status: 404 }));

    expect(await listScreeningEntries('not an id', token)).toEqual({ kind: 'notFound' });
  });
});

describe('publishing', () => {
  it('names the edition, and asks for a token without a redirect', async () => {
    const fetchMock = answers(Response.json(screeningList, { status: 201 }));
    const getAccessToken = vi.fn(token);

    expect(await publishScreeningList('2026-12', getAccessToken)).toEqual({ kind: 'ok', value: screeningList });
    expect(sentBody(fetchMock, 0)).toEqual({ edition: '2026-12' });
    expect(getAccessToken).toHaveBeenCalledWith({ redirect: false });
  });

  it.each([
    [409, { code: 'edition_already_published' }, 'alreadyPublished'],
    [409, { code: 'edition_changed' }, 'editionChanged'],
    [409, { code: 'something_else' }, 'error'],
    [403, {}, 'notAllowed'],
    [500, {}, 'error'],
  ])('maps %i with %j', async (status, body, kind) => {
    answers(Response.json(body, { status }));

    expect(await publishScreeningList('2026-12', token)).toEqual({ kind });
  });
});
