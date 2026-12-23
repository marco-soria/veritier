import { describe, expect, it, vi } from 'vitest';
import { loadRuntimeConfig, parseRuntimeConfig } from './runtimeConfig.ts';

const entra = {
  mode: 'entra',
  clientId: '00000000-0000-4000-8000-0000000000b1',
  authority: 'https://example.ciamlogin.com/00000000-0000-4000-8000-0000000000e1',
  apiScope: 'api://00000000-0000-4000-8000-0000000000a1/access_as_user',
};

describe('parseRuntimeConfig', () => {
  it('accepts a complete Entra config', () => {
    expect(parseRuntimeConfig({ auth: entra }, false)).toEqual({ auth: entra });
  });

  it('accepts development sign-in only where it is allowed', () => {
    expect(parseRuntimeConfig({ auth: { mode: 'dev' } }, true)).toEqual({ auth: { mode: 'dev' } });
    expect(parseRuntimeConfig({ auth: { mode: 'dev' } }, false)).toBeNull();
  });

  it.each([
    ['nothing', undefined],
    ['null', null],
    ['no auth', {}],
    ['an unknown mode', { auth: { ...entra, mode: 'other' } }],
    ['no client id', { auth: { ...entra, clientId: undefined } }],
    ['a malformed client id', { auth: { ...entra, clientId: 'not-an-id' } }],
    ['an http authority', { auth: { ...entra, authority: entra.authority.replace('https', 'http') } }],
    ['another authority host', { auth: { ...entra, authority: 'https://ciamlogin.com.example/tenant' } }],
    ['a scope without the api scheme', { auth: { ...entra, apiScope: 'access_as_user' } }],
    ['a trailing line break', { auth: { ...entra, clientId: `${entra.clientId}\n` } }],
  ])('rejects %s', (_case, value) => {
    expect(parseRuntimeConfig(value, true)).toBeNull();
  });
});

describe('loadRuntimeConfig', () => {
  it.each([
    ['a missing file', () => Promise.resolve(new Response('', { status: 404 }))],
    ['text that is not JSON', () => Promise.resolve(new Response('<html>'))],
    ['a network failure', () => Promise.reject(new TypeError('offline'))],
  ])('gives null for %s', async (_case, answer) => {
    vi.stubGlobal('fetch', vi.fn(answer));

    expect(await loadRuntimeConfig()).toBeNull();
  });
});
