import { render } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { vi } from 'vitest';
import { App } from './App.tsx';
import { AuthSessionContext, type AuthSession } from './auth/AuthSession.ts';

/** Renders the app for one user. `become` changes the session without a reload, as development sign-in does. */
export function renderApp(path: string, overrides: Partial<AuthSession> = {}) {
  const session: AuthSession = {
    state: 'signedOut',
    userKey: overrides.state === 'signedIn' ? 'user-1' : null,
    signInFailed: false,
    signIn: vi.fn(() => Promise.resolve()),
    signOut: vi.fn(() => Promise.resolve()),
    getAccessToken: vi.fn(() => Promise.resolve('synthetic-token')),
    ...overrides,
  };
  const app = (value: AuthSession) => (
    <MemoryRouter initialEntries={[path]}>
      <AuthSessionContext value={value}>
        <App />
      </AuthSessionContext>
    </MemoryRouter>
  );
  const { rerender } = render(app(session));
  return {
    session,
    become: (change: Partial<AuthSession>) => {
      rerender(app({ ...session, ...change }));
    },
  };
}

/** Answers the requests in this order. */
export function answers(...responses: (Response | Promise<Response>)[]) {
  const fetchMock = vi.fn<typeof fetch>();
  for (const response of responses) {
    fetchMock.mockReturnValueOnce(Promise.resolve(response));
  }
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

export const fileId = '01990000-0000-7000-8000-000000000001';

/** Obviously synthetic. */
export const customerFile = {
  id: fileId,
  status: 'Draft',
  version: 3,
  givenName: 'Zyxwina',
  familyName: 'Testperson',
  dateOfBirth: '1990-02-03',
  nationality: 'PE',
  countryOfResidence: 'BR',
  documentType: 'Passport',
  documentIssuingCountry: 'PE',
  documentLast4: '3456',
  occupation: 'Retired',
  expectedMonthlyVolumeUsd: 'Under1000',
  sourceOfFunds: 'Pension',
  isPoliticallyExposed: false,
  createdAt: '2026-12-20T10:00:00+00:00',
  updatedAt: '2026-12-21T11:30:00+00:00',
};

export const accessOf = (...roles: string[]) => Response.json({ roles, isGuest: roles.length === 0 });
