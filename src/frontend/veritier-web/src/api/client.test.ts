import { describe, expect, it, vi } from 'vitest';
import { SignInRequiredError } from '../auth/AuthSession.ts';
import { getMyAccess } from './client.ts';

const token = () => Promise.resolve('synthetic-token');

function answerWith(body: unknown, init?: ResponseInit) {
  const fetchMock = vi.fn<typeof fetch>(() => Promise.resolve(new Response(JSON.stringify(body), init)));
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

describe('getMyAccess', () => {
  it('sends the token and returns the access', async () => {
    const fetchMock = answerWith({ userId: 'x', roles: ['Analyst'], isGuest: false });

    expect(await getMyAccess(token)).toEqual({ kind: 'ok', value: { roles: ['Analyst'], isGuest: false } });
    const [path, init] = fetchMock.mock.calls[0] ?? [];
    expect(path).toBe('/api/v1/me');
    expect(new Headers(init?.headers).get('Authorization')).toBe('Bearer synthetic-token');
  });

  it.each([
    [401, {}, { kind: 'signInAgain' }],
    [403, {}, { kind: 'notAllowed' }],
    [429, { 'Retry-After': '17' }, { kind: 'tooManyRequests', retryAfterSeconds: 17 }],
    [429, {}, { kind: 'tooManyRequests', retryAfterSeconds: null }],
    [429, { 'Retry-After': 'soon' }, { kind: 'tooManyRequests', retryAfterSeconds: null }],
    [500, {}, { kind: 'error' }],
    [404, {}, { kind: 'error' }],
  ])('maps status %i with headers %o', async (status, headers, expected) => {
    answerWith({ title: 'Text from the server' }, { status, headers: headers as Record<string, string> });

    expect(await getMyAccess(token)).toEqual(expected);
  });

  it.each([
    [null],
    ['text'],
    [{}],
    [{ roles: 'Analyst', isGuest: false }],
    [{ roles: [1], isGuest: false }],
    [{ roles: [] }],
  ])('refuses the shape %o', async (body) => {
    answerWith(body);

    expect(await getMyAccess(token)).toEqual({ kind: 'error' });
  });

  it('asks for a new sign-in when the session has no usable token, without calling the api', async () => {
    const fetchMock = answerWith({});

    expect(await getMyAccess(() => Promise.reject(new SignInRequiredError()))).toEqual({ kind: 'signInAgain' });
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('gives a generic error when the network or the token request fails', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => Promise.reject(new TypeError('offline'))),
    );

    expect(await getMyAccess(token)).toEqual({ kind: 'error' });
    expect(await getMyAccess(() => Promise.reject(new Error('timed_out')))).toEqual({ kind: 'error' });
  });
});
