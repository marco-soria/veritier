import { act, render } from '@testing-library/react';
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

/** What the next requests for the options of a review get. After them it is `reviewOptions`. */
let currentOptions: object[] = [];

export function answerReviewOptions(...options: object[]) {
  currentOptions = options;
}

type Answer = Response | Promise<Response> | (() => Promise<Response>);

/** For an analyst, long before the date. */
export const reviewOptions = {
  refusal: null as string | null,
  reasons: ['CircumstancesChanged', 'RequestedEarly'],
  daysUntilDue: 365 as number | null,
  leavesItToAnotherReviewer: false,
  current: null as object | null,
  comparison: { notComparedWith: null, newest: null } as object | null,
};

/** The top of "Reviews" asks for it. */
export const comparisonStatus = { listNumber: 1 as number | null, notCompared: 0, withNewHits: 0 };

/**
 * Answers the requests in this order. The history of a file is apart: every page of a file asks for it. So are the options of
 * its review, which the page of an approved file asks for, and the comparison with a new list, which has tests of its own.
 */
export function answers(...responses: Answer[]) {
  return answersWithHistory([], ...responses);
}

export function answersWithHistory(history: Answer[], ...responses: Answer[]) {
  const timeline = inOrder(history.length > 0 ? history : [Response.json({ items: [], next: null })]);
  const fetchMock = inOrder(responses);
  // `fetchMock` has only the requests of the test. All of them are in `vi.mocked(fetch)`.
  const all = vi.fn((...[path, init]: Parameters<typeof fetch>) =>
    typeof path !== 'string'
      ? fetchMock(path, init)
      : path.includes('/timeline')
        ? timeline(path, init)
        : path.endsWith('/review-options')
          ? Promise.resolve(Response.json(currentOptions.shift() ?? reviewOptions))
          : path.endsWith('/reviews/screening')
            ? Promise.resolve(Response.json(comparisonStatus))
            : fetchMock(path, init),
  );
  vi.stubGlobal('fetch', all);
  return fetchMock;
}

function inOrder(responses: Answer[]) {
  const fetchMock = vi.fn<typeof fetch>();
  for (const response of responses) {
    fetchMock.mockImplementationOnce(typeof response === 'function' ? response : () => Promise.resolve(response));
  }
  return fetchMock;
}

/**
 * Waits until nothing is on its way any more: effects, the promise of the token, requests, their answers and what those start. Only
 * then does a count of the requests prove that there is none too many. It waits for turns of the event loop, so a slow machine
 * changes nothing. A promise that a test never keeps does not hold it up.
 */
export async function settled() {
  for (let turn = 0; turn < 10; turn++) {
    await act(() => new Promise((resolve) => setTimeout(resolve)));
  }
}

/** The JSON body of a request, counted from 0. */
export function sentBody(fetchMock: ReturnType<typeof answers>, request: number): unknown {
  const body = fetchMock.mock.calls[request]?.[1]?.body;
  return typeof body === 'string' ? JSON.parse(body) : undefined;
}

/** The first page of a list. */
export const listPage = (items: object[], next: string | null = null, total: number | null = items.length) =>
  Response.json({ items, next, total });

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
  nextReviewOn: null as string | null,
  erasableOn: null as string | null,
  closing: null as { reason: string; closedAt: string } | null,
  tier: null,
  points: null,
  createdAt: '2026-12-20T10:00:00+00:00',
  updatedAt: '2026-12-21T11:30:00+00:00',
};

/** As the api sends it: without a value of the customer. */
export const erasedFile = {
  ...Object.fromEntries(Object.keys(customerFile).map((field) => [field, null])),
  id: fileId,
  status: 'Erased',
  version: 7,
  erasure: { basis: 'ClosedPeriodOver', erasedAt: '2027-01-02T12:00:00+00:00' },
  createdAt: customerFile.createdAt,
  updatedAt: customerFile.updatedAt,
};

export const submittedFile = { ...customerFile, status: 'Submitted', version: 4, tier: 'Enhanced', points: 80 };

/** The answer for a file that no case was opened for. */
export const noCase = () => Response.json({ code: 'case_not_found' }, { status: 404 });

export const possibleDecisions = [
  { kind: 'Approve', refusal: null, reasons: [], needsStatement: false, nextReviewOn: '2027-12-23' },
  {
    kind: 'Reject',
    refusal: null,
    reasons: ['RiskTooHigh', 'InformationNotReliable'],
    needsStatement: false,
    nextReviewOn: null,
  },
  {
    kind: 'RequestInformation',
    refusal: null,
    reasons: ['Identity', 'Document'],
    needsStatement: false,
    nextReviewOn: null,
  },
];

/** The same refusal for each decision. */
export const refusedDecisions = (refusal: string) =>
  possibleDecisions.map(({ kind }) => ({ kind, refusal, reasons: [], needsStatement: false, nextReviewOn: null }));

/** The two answers of the section "Decision" of a file. */
export const decisionAnswers = (options: object[] = refusedDecisions('read_only'), items: object[] = []) =>
  [Response.json({ options }), Response.json({ items })] as const;

export const pastDecision = {
  kind: 'RequestInformation',
  reason: 'Identity' as string | null,
  statement: false,
  decidedAt: '2026-12-23T12:00:00+00:00',
  byYou: false,
  nextReviewOn: null as string | null,
};

/** In the list of decisions. */
export const waitingFile = {
  id: fileId,
  givenName: 'Zyxwina',
  familyName: 'Testperson',
  tier: 'Enhanced',
  points: 80,
  submittedAt: '2026-12-23T10:00:00+00:00',
  caseOutcome: 'Escalated' as string | null,
  decision: null as object | null,
};

export const caseId = '01990000-0000-7000-8000-0000000000c1';

export const reviewCaseItem = {
  id: caseId,
  customerFileId: fileId,
  status: 'Open',
  fileStatus: 'Submitted',
  givenName: 'Zyxwina',
  familyName: 'Testperson',
  tier: 'Standard',
  points: 25,
  strongHits: 0,
  weakHits: 2,
  openedAt: '2026-12-23T10:00:00+00:00',
};

/** Two weak hits: one with both values on the list, one with none. The names are invented. */
export const reviewCase = {
  id: caseId,
  customerFileId: fileId,
  status: 'Open',
  fileStatus: 'Submitted',
  isEarlierSubmission: false,
  version: 1,
  openedAt: '2026-12-23T10:00:00+00:00',
  startedAt: null as string | null,
  startedByYou: false,
  finishedAt: null as string | null,
  finishedByYou: false,
  outcome: null as string | null,
  tier: 'Standard',
  points: 25,
  customer: { givenName: 'Zyxwina', familyName: 'Testperson', dateOfBirth: '1990-02-03', nationality: 'PE' } as
    object | null,
  hits: [
    {
      reference: 'SAN-0001',
      kind: 'Sanctions',
      name: 'Zorvan Quillmar',
      isMainName: true,
      dateOfBirth: '1960-05-06' as string | null,
      nationalities: ['CL', 'PE'],
      score: 0.9556,
      sameName: false,
      sameDateOfBirth: false,
      sameNationality: true,
      strength: 'Weak',
      finding: null as string | null,
      reason: null as string | null,
    },
    {
      reference: 'PEP-0002',
      kind: 'Pep',
      name: 'Zorvan Bestrane',
      isMainName: false,
      dateOfBirth: null,
      nationalities: [],
      score: 0.88,
      sameName: false,
      sameDateOfBirth: false,
      sameNationality: false,
      strength: 'Weak',
      finding: null,
      reason: null,
    },
  ],
};

export const startedCase = {
  ...reviewCase,
  status: 'InProgress',
  version: 2,
  startedAt: '2026-12-23T11:00:00+00:00',
  startedByYou: true,
};

/** The name on the list is invented. */
export const assessment = {
  policyVersion: 1,
  tier: 'Enhanced',
  points: 80,
  assessedAt: '2026-12-23T10:00:00+00:00',
  contributions: [
    { factor: 'Occupation', value: 'CashIntensiveTrade', causes: [], points: 25 },
    { factor: 'CountryRisk', value: 'Increased', causes: ['Nationality', 'DocumentIssuingCountry'], points: 15 },
    { factor: 'LivesOutsideNationality', value: 'Yes', causes: [], points: 5 },
    { factor: 'Screening', value: 'StrongHit', causes: [], points: 35 },
  ],
  rules: ['StrongHit', 'WeakHit'],
  run: {
    listId: '01990000-0000-7000-8000-0000000000b1',
    listNumber: 1,
    ruleVersion: 1,
    threshold: 0.88,
    hits: [
      {
        reference: 'SAN-0001',
        kind: 'Sanctions',
        name: 'Zorvan Quillmar',
        isMainName: true,
        sameDateOfBirth: true,
        sameNationality: true,
        score: 0.9556,
        strength: 'Strong',
      },
      {
        reference: 'PEP-0002',
        kind: 'Pep',
        name: 'Zorvan Bestrane',
        isMainName: false,
        sameName: false,
        sameDateOfBirth: false,
        sameNationality: false,
        score: 0.88,
        strength: 'Weak',
      },
    ],
  },
};

export const riskPolicy = {
  version: 1,
  factors: [
    {
      factor: 'Occupation',
      values: [
        { value: 'Retired', points: 0 },
        { value: 'CashIntensiveTrade', points: 25 },
      ],
    },
    {
      factor: 'Screening',
      values: [
        { value: 'NoHit', points: 0 },
        { value: 'StrongHit', points: 35 },
      ],
    },
  ],
  tiers: [
    { tier: 'Simplified', fromPoints: 0, reviewEveryMonths: 36 },
    { tier: 'Standard', fromPoints: 30, reviewEveryMonths: 24 },
    { tier: 'Enhanced', fromPoints: 60, reviewEveryMonths: 12 },
  ],
  rules: [{ rule: 'WeakHit', lowestTier: 'Standard' }],
  countries: [{ code: 'XY', risk: 'High' }],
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

export const auditEntry = {
  sequence: 3,
  time: '2026-12-23T10:00:00+00:00',
  by: 'SomebodyElse',
  roles: ['Analyst'],
  action: 'CustomerFileSubmitted' as string | null,
  stateBefore: 'Draft' as string | null,
  stateAfter: 'Submitted' as string | null,
  listVersion: 1 as number | null,
  policyVersion: 1 as number | null,
  hash: 'b'.repeat(64),
  subject: 'CustomerFile' as string | null,
  subjectId: fileId,
};

export const auditGroups = [
  'StoredValues',
  'Chain',
  'Assessments',
  'Cases',
  'Decisions',
  'Reviews',
  'FileStates',
  'Preparers',
  'FourEyes',
].map((group) => ({ group, failures: 0, notChecked: 0 }));

export const auditReport = {
  ranAt: '2026-12-23T12:00:00+00:00',
  counts: {
    entries: 15,
    files: 2,
    assessments: 3,
    cases: 2,
    decisions: 1,
    reviews: 1,
    comparisons: 4,
    closures: 1,
    erasures: 0,
  },
  groups: auditGroups,
  failureCount: 0,
  failures: [] as object[],
  head: { sequence: 15, hash: 'a'.repeat(64) },
};
