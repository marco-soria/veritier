import { describe, expect, it } from 'vitest';
import { answers, caseId, fileId, reviewCase, reviewCaseItem, sentBody } from '../testSupport.tsx';
import { finishCase, getCase, getCaseOfFile, listCases, startCase } from './cases.ts';

const token = () => Promise.resolve('synthetic-token');
const problem = (status: number, body: object) => Response.json(body, { status });

describe('listCases', () => {
  it('sends the status and the cursor', async () => {
    const page = { items: [reviewCaseItem], next: caseId, total: 60 };
    const fetchMock = answers(Response.json(page), Response.json({ items: [], next: null, total: null }));

    expect(await listCases(token)).toEqual({ kind: 'ok', value: page });
    await listCases(token, undefined, { filters: { status: 'Open' } }, caseId);
    expect(fetchMock.mock.calls.map(([path]) => path)).toEqual([
      '/api/v1/cases',
      `/api/v1/cases?status=Open&after=${caseId}`,
    ]);
  });

  it.each(Object.keys(reviewCaseItem))('refuses an item without %s', async (field) => {
    answers(Response.json({ items: [{ ...reviewCaseItem, [field]: undefined }], next: null, total: 1 }));

    expect(await listCases(token)).toEqual({ kind: 'error' });
  });

  it.each([[null], [{ items: [] }], [{ items: {}, next: null, total: 0 }], [{ items: [], next: '../me', total: 0 }]])(
    'refuses the shape %j',
    async (body) => {
      answers(Response.json(body));

      expect(await listCases(token)).toEqual({ kind: 'error' });
    },
  );
});

describe('getCase', () => {
  it('returns the case', async () => {
    answers(Response.json(reviewCase));

    expect(await getCase(caseId, token)).toEqual({ kind: 'ok', value: reviewCase });
  });

  // The page shows the status, not the outcome.
  it.each(Object.keys(reviewCase).filter((field) => field !== 'outcome'))(
    'refuses a case without %s',
    async (field) => {
      answers(Response.json({ ...reviewCase, [field]: undefined }));

      expect(await getCase(caseId, token)).toEqual({ kind: 'error' });
    },
  );

  it.each(Object.keys(reviewCase.hits[0] ?? {}))('refuses a hit without %s', async (field) => {
    answers(Response.json({ ...reviewCase, hits: [{ ...reviewCase.hits[0], [field]: undefined }] }));

    expect(await getCase(caseId, token)).toEqual({ kind: 'error' });
  });

  it('says that there is none', async () => {
    const fetchMock = answers(problem(404, { traceId: 'synthetic' }), problem(404, { traceId: 'synthetic' }));

    expect(await getCase('../me', token)).toEqual({ kind: 'notFound' });
    expect(fetchMock.mock.lastCall?.[0]).toBe('/api/v1/cases/..%2Fme');
    expect(await getCaseOfFile(fileId, token)).toEqual({ kind: 'notFound' });
  });
});

describe('working on a case', () => {
  it('sends the version and the findings', async () => {
    const fetchMock = answers(
      Response.json({ id: caseId, status: 'InProgress', version: 2, outcome: null }),
      Response.json({ id: caseId, status: 'Dismissed', version: 3, outcome: 'Dismissed' }),
    );
    const findings = [{ reference: 'SAN-0001', finding: 'Unclear' }];

    expect(await startCase(caseId, 1, token)).toEqual({ kind: 'ok', value: 'InProgress' });
    expect(await finishCase(caseId, 2, findings, token)).toEqual({ kind: 'ok', value: 'Dismissed' });
    expect(fetchMock.mock.calls.map(([path, init]) => [init?.method, path])).toEqual([
      ['POST', `/api/v1/cases/${caseId}/start`],
      ['POST', `/api/v1/cases/${caseId}/findings`],
    ]);
    expect(sentBody(fetchMock, 0)).toEqual({ version: 1 });
    expect(sentBody(fetchMock, 1)).toEqual({ version: 2, findings });
  });

  it.each([
    [404, { code: 'case_not_found' }, { kind: 'notFound' }],
    [409, { code: 'stale_version' }, { kind: 'changed' }],
    [409, { code: 'case_not_open' }, { kind: 'changed' }],
    [409, { code: 'case_not_in_progress' }, { kind: 'changed' }],
    [
      400,
      { code: 'invalid_fields', errors: [{ field: 'findings', code: 'required', text: 'x' }] },
      { kind: 'invalidFields', errors: [{ field: 'findings', code: 'required' }] },
    ],
    [400, { code: 'invalid_fields', errors: [] }, { kind: 'error' }],
    [400, { code: 'malformed_request' }, { kind: 'error' }],
    [409, [], { kind: 'error' }],
    [403, {}, { kind: 'notAllowed' }],
    [500, {}, { kind: 'error' }],
  ])('reads %i %j', async (status, body, expected) => {
    answers(problem(status, body));

    expect(await startCase(caseId, 1, token)).toEqual(expected);
  });
});
