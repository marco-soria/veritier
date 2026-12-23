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

type Answer = Response | Promise<Response> | (() => Promise<Response>);

/** Answers the requests in this order. */
export function answers(...responses: Answer[]) {
  const fetchMock = vi.fn<typeof fetch>();
  for (const response of responses) {
    fetchMock.mockImplementationOnce(typeof response === 'function' ? response : () => Promise.resolve(response));
  }
  vi.stubGlobal('fetch', fetchMock);
  return fetchMock;
}

/** The JSON body of a request, counted from 0. */
export function sentBody(fetchMock: ReturnType<typeof answers>, request: number): unknown {
  const body = fetchMock.mock.calls[request]?.[1]?.body;
  return typeof body === 'string' ? JSON.parse(body) : undefined;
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

export const screeningList = {
  id: '01990000-0000-7000-8000-0000000000b1',
  number: 1,
  edition: '2026-12',
  editionDate: '2026-12-01',
  entryCount: 240,
  threshold: 0.88,
  publishedAt: '2026-12-23T10:00:00+00:00',
};

/** The name is invented. */
export const screeningEntry = {
  reference: 'PEP-0001',
  kind: 'Pep',
  name: 'Zorvan Quillmar',
  otherNames: ['Zorvan Bestrane'],
  dateOfBirth: '1960-05-06',
  nationalities: ['PE', 'CL'],
};
