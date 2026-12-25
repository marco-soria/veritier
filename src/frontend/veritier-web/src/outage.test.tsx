import { act, fireEvent, screen } from '@testing-library/react';
import { beforeEach, afterEach, describe, expect, it, vi } from 'vitest';
import { getMyAccess } from './api/client.ts';
import { getCustomerFile, listCustomerFiles, submitCustomerFile } from './api/customerFiles.ts';
import { tryNow } from './api/outage.ts';
import {
  accessOf,
  assessment,
  customerFile,
  decisionAnswers,
  erasedFile,
  fileId,
  listPage,
  noCase,
  renderApp,
  reviewOptions,
  submittedFile,
} from './testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
const token = () => Promise.resolve('synthetic-token');
const unavailable = (headers: Record<string, string> = {}) =>
  Response.json({ code: 'unavailable', traceId: 'synthetic' }, { status: 503, headers });
const lostMessage = 'VeriTier cannot be reached.';
const seconds = (count: number) => act(() => vi.advanceTimersByTimeAsync(count * 1000));
const button = (name: string) => screen.getByRole('button', { name });

function stub(answer: (path: string, init?: RequestInit) => Response | Promise<Response>) {
  const fetchMock = vi.fn((path: string, init?: RequestInit) => Promise.resolve(answer(path, init)));
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

beforeEach(() => {
  vi.useFakeTimers();
  // The pauses without their chance: 2, 4, 8, 16 and 30 seconds.
  vi.spyOn(Math, 'random').mockReturnValue(0);
});

afterEach(() => {
  vi.useRealTimers();
});

describe('a read while VeriTier cannot be reached', () => {
  const cases: [string, () => Response | Promise<Response>][] = [
    ['a 503 of the api', unavailable],
    ['a 502 of a proxy', () => new Response('<html>', { status: 502 })],
    ['a 504 of a proxy', () => new Response('<html>', { status: 504 })],
    ['a 404 that the api did not send', () => new Response('<html>', { status: 404 })],
    ['no connection', () => Promise.reject(new TypeError('offline'))],
  ];

  it.each(cases)('is repeated after %s, with growing pauses, and then waits for the user', async (_, failure) => {
    let isBack = false;
    const fetchMock = stub(() => (isBack ? accessOf('Analyst') : failure()));
    const answer = getMyAccess(token);

    let expected = 1;
    await seconds(0);
    expect(fetchMock).toHaveBeenCalledTimes(expected);
    for (const pause of [2, 4, 8, 16, 30]) {
      await seconds(pause - 0.1);
      expect(fetchMock).toHaveBeenCalledTimes(expected);
      await seconds(0.1);
      expect(fetchMock).toHaveBeenCalledTimes(++expected);
    }
    await seconds(3600);
    expect(fetchMock).toHaveBeenCalledTimes(6);

    isBack = true;
    tryNow();
    expect(await answer).toEqual({ kind: 'ok', value: { roles: ['Analyst'], isGuest: false } });
  });

  it('waits as long as the api says, and more by chance', async () => {
    vi.mocked(Math.random).mockReturnValue(0.5);
    const fetchMock = stub(() =>
      fetchMock.mock.calls.length === 1 ? unavailable({ 'Retry-After': '20' }) : accessOf(),
    );
    const answer = getMyAccess(token);

    await seconds(24.9);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    await seconds(0.1);

    expect(await answer).toMatchObject({ kind: 'ok' });
  });

  it('is not repeated while nobody looks at the page', async () => {
    const isHidden = vi.spyOn(document, 'hidden', 'get').mockReturnValue(true);
    const fetchMock = stub(() => (fetchMock.mock.calls.length === 1 ? unavailable() : accessOf()));
    const answer = getMyAccess(token);
    await seconds(3600);
    expect(fetchMock).toHaveBeenCalledTimes(1);

    isHidden.mockReturnValue(false);
    document.dispatchEvent(new Event('visibilitychange'));

    expect(await answer).toMatchObject({ kind: 'ok' });
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('ends when nobody wants the answer any more', async () => {
    const fetchMock = stub(() => unavailable());
    const request = new AbortController();
    const answer = getCustomerFile(fileId, token, request.signal);
    await seconds(1);
    request.abort();
    await answer;
    await seconds(3600);

    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('is repeated when it is a search, which is a POST', async () => {
    const fetchMock = stub(() => (fetchMock.mock.calls.length === 1 ? unavailable() : listPage([])));
    const answer = listCustomerFiles(token, undefined, { text: 'zyx' });
    await seconds(2);

    expect(await answer).toMatchObject({ kind: 'ok' });
    expect(fetchMock.mock.calls.map(([, init]) => init?.method)).toEqual(['POST', 'POST']);
  });

  it.each([429, 500])('is not repeated after a %i', async (status) => {
    const fetchMock = stub(() => new Response(null, { status }));

    expect(await getMyAccess(token)).toMatchObject({ kind: status === 429 ? 'tooManyRequests' : 'error' });
    await seconds(3600);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it.each(cases)('never repeats a write after %s', async (_, failure) => {
    const fetchMock = stub(failure);

    expect(await submitCustomerFile(fileId, 3, token)).toMatchObject({ kind: 'unavailable' });
    await seconds(3600);
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });
});

/** Every request of a page of a file, or a 503 while the api is away. */
function world(file: object = submittedFile) {
  const state = { isAway: false, file, write: (): Response => unavailable() };
  const fetchMock = stub((path, init) => {
    if (init?.method && !path.endsWith('/search')) {
      return state.write();
    }
    if (path === '/api/v1/me') {
      return accessOf('Analyst', 'Admin');
    }
    if (state.isAway) {
      return unavailable();
    }
    switch (path.split('/').at(-1)) {
      case fileId:
        return Response.json(state.file);
      case 'case':
        return noCase();
      case 'assessment':
        return Response.json(assessment);
      case 'review-options':
        return Response.json(reviewOptions);
      case 'decision-options':
        return decisionAnswers()[0];
      case 'decisions':
        return decisionAnswers()[1];
      case 'timeline':
        return Response.json({ items: [], next: null });
      default:
        return listPage([{ ...customerFile, tier: null }], fileId, 2);
    }
  });
  return { state, fetchMock };
}

const open = async (path: string) => {
  const app = renderApp(path, signedIn);
  await seconds(0);
  await seconds(0);
  return app;
};

describe('a page while VeriTier cannot be reached', () => {
  it('says it once, stops after a while and goes on without a reload', async () => {
    const { state } = world();
    await open(`/customer-files/${fileId}`);
    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent('Zyxwina Testperson');
    expect(screen.queryByText(lostMessage)).not.toBeInTheDocument();
    state.isAway = true;

    screen.getByRole('link', { name: 'All customer files' }).click();
    await seconds(0);
    expect(screen.getAllByText(lostMessage)).toHaveLength(1);
    expect(screen.getByText('Trying again…', { exact: false }).closest('[role=status]')).toBeInTheDocument();

    await seconds(3600);
    expect(screen.getAllByText(lostMessage)).toHaveLength(1);
    expect(button('Try again')).toBeVisible();

    state.isAway = false;
    button('Try again').focus();
    fireEvent.click(button('Try again'));
    await seconds(0);
    expect(screen.queryByText(lostMessage)).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Zyxwina Testperson/ })).toBeVisible();
    // The button that had the focus is gone.
    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
  });

  it('counts the requests of the page of a file during a whole outage', async () => {
    const { state, fetchMock } = world();
    // The file itself comes, and then every part of its page fails.
    const answer = fetchMock.getMockImplementation();
    fetchMock.mockImplementation((path, init) =>
      path.endsWith(fileId)
        ? Promise.resolve(Response.json(state.file))
        : (answer?.(path, init) ?? Promise.reject(new Error())),
    );
    state.isAway = true;
    await open(`/customer-files/${fileId}`);
    expect(screen.getAllByText(lostMessage)).toHaveLength(1);
    expect(screen.getAllByText('Not loaded yet.').length).toBeGreaterThan(2);
    expect(screen.queryByText(/^Loading/)).not.toBeInTheDocument();
    const once = fetchMock.mock.calls.length;

    await seconds(3600);

    // The access and the file, and five more times each other part.
    expect(fetchMock).toHaveBeenCalledTimes(2 + (once - 2) * 6);
    expect(fetchMock.mock.calls.length).toBeLessThan(60);
  });

  it('keeps a list that is asked for again, and says that it can be out of date', async () => {
    const { state } = world();
    await open('/customer-files');
    state.isAway = true;

    fireEvent.click(button('Apply'));
    await seconds(0);

    expect(screen.getByRole('link', { name: /Zyxwina Testperson/ })).toBeVisible();
    expect(screen.getByText('What you see can be out of date.')).toBeVisible();
  });

  it('keeps the list when its next page does not come, and goes on with it', async () => {
    const { state, fetchMock } = world();
    await open('/customer-files');
    state.isAway = true;
    fireEvent.click(button('Show more'));
    await seconds(0);
    expect(screen.getByRole('link', { name: /Zyxwina Testperson/ })).toBeVisible();
    expect(screen.getAllByText(lostMessage)).toHaveLength(1);

    state.isAway = false;
    fireEvent.click(button('Try now'));
    await seconds(0);

    expect(screen.queryByText(lostMessage)).not.toBeInTheDocument();
    expect(fetchMock.mock.calls.at(-1)?.[0]).toContain(`after=${fileId}`);
  });

  it('shows nothing of a customer after an erasure whose answer was lost', async () => {
    const { state } = world(customerFile);
    await open(`/customer-files/${fileId}`);
    fireEvent.click(button('Erase at the customer’s request'));
    fireEvent.click(button('Yes, erase it'));
    await seconds(0);
    expect(screen.getByText('VeriTier cannot be reached now. It may have been saved.')).toBeVisible();

    // It was erased, and the next request says so.
    state.write = () => Response.json({ code: 'not_erasable' }, { status: 409 });
    state.isAway = true;
    fireEvent.click(button('Send again'));
    await seconds(0);
    expect(screen.getByText(/^It may be your own change/)).toBeVisible();
    fireEvent.click(button('Load the current version'));
    await seconds(0);

    expect(screen.getByText(lostMessage)).toBeVisible();
    for (const value of [/Zyxwina/, /Testperson/, /3456/, /1990/]) {
      expect(document.body).not.toHaveTextContent(value);
    }

    state.isAway = false;
    state.file = erasedFile;
    await seconds(2);
    expect(screen.getByText('This file was erased.')).toBeVisible();
    expect(document.body).not.toHaveTextContent(/Zyxwina/);
  });

  it.each([
    ['not found', () => Response.json({ code: 'customer_file_not_found' }, { status: 404 }), 'Customer file not found'],
    ['erased', () => Response.json(erasedFile), 'This file was erased.'],
    ['not allowed', () => new Response(null, { status: 403 }), 'Your account is not allowed to use VeriTier.'],
  ])('shows at once that the file is %s', async (_, answer, words) => {
    const { state, fetchMock } = world();
    const before = fetchMock.getMockImplementation();
    state.isAway = true;
    await open(`/customer-files/${fileId}`);
    fetchMock.mockImplementation((path, init) =>
      path.endsWith(fileId) ? Promise.resolve(answer()) : (before?.(path, init) ?? Promise.reject(new Error())),
    );
    state.isAway = false;
    await seconds(2);

    expect(screen.getByText(words)).toBeVisible();
    expect(screen.queryByText(lostMessage)).not.toBeInTheDocument();
  });

  it('ends with the session', async () => {
    const { state, fetchMock } = world();
    state.isAway = true;
    const { become } = await open('/customer-files');
    expect(screen.getByText(lostMessage)).toBeVisible();

    become({ state: 'signedOut', userKey: null });
    await seconds(0);
    expect(screen.queryByText(lostMessage)).not.toBeInTheDocument();
    fetchMock.mockClear();
    await seconds(3600);

    expect(fetchMock).not.toHaveBeenCalled();
  });
});
