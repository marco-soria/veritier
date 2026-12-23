import { describe, expect, it } from 'vitest';
import { runtimeConfigFrom } from './runtimeConfigPlugin.ts';

const complete = {
  ENTRA_CLIENT_ID: '00000000-0000-4000-8000-0000000000b1',
  ENTRA_AUTHORITY: 'https://example.ciamlogin.com/00000000-0000-4000-8000-0000000000e1',
  ENTRA_API_SCOPE: 'api://00000000-0000-4000-8000-0000000000a1/access_as_user',
};

function messageFrom(environment: Record<string, string>): string {
  try {
    runtimeConfigFrom(environment);
  } catch (error) {
    return String(error);
  }
  throw new Error('It did not fail.');
}

describe('runtimeConfigFrom', () => {
  it('gives Entra when all three variables are set', () => {
    expect(runtimeConfigFrom(complete)).toEqual({
      auth: {
        mode: 'entra',
        clientId: complete.ENTRA_CLIENT_ID,
        authority: complete.ENTRA_AUTHORITY,
        apiScope: complete.ENTRA_API_SCOPE,
      },
    });
  });

  it.each([[{}], [{ ENTRA_CLIENT_ID: '', ENTRA_AUTHORITY: '', ENTRA_API_SCOPE: '' }]])(
    'gives development sign-in when none is set',
    (environment) => {
      expect(runtimeConfigFrom(environment)).toEqual({ auth: { mode: 'dev' } });
    },
  );

  it.each(Object.keys(complete))('fails without %s and shows no value', (name) => {
    const message = messageFrom({ ...complete, [name]: '' });

    expect(message).toContain(`Missing: ${name}.`);
    for (const value of Object.values(complete)) {
      expect(message).not.toContain(value);
    }
  });

  it('fails on a malformed value and does not show it', () => {
    expect(messageFrom({ ...complete, ENTRA_CLIENT_ID: 'wrong-value' })).not.toContain('wrong-value');
  });
});
