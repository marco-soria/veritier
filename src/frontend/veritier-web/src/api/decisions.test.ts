import { describe, expect, it } from 'vitest';
import {
  answers,
  customerFile,
  fileId,
  pastDecision,
  possibleDecisions,
  sentBody,
  waitingFile,
} from '../testSupport.tsx';
import { decide, getDecisionOptions, listDecisions, listDecisionFiles } from './decisions.ts';

const token = () => Promise.resolve('synthetic-token');

describe('listDecisionFiles', () => {
  it('sends the tier and the cursor', async () => {
    // As the api writes it.
    const cursor = `2026-12-22T09:15:00.123456Z_${fileId}`;
    const page = {
      items: [waitingFile, { ...waitingFile, caseOutcome: null, decision: pastDecision }],
      next: cursor,
      total: 60,
    };
    const fetchMock = answers(Response.json(page), Response.json({ items: [], next: null, total: null }));

    expect(await listDecisionFiles(token)).toEqual({ kind: 'ok', value: page });
    await listDecisionFiles(token, undefined, { filters: { tier: 'Enhanced' } }, cursor);
    expect(fetchMock.mock.calls.map(([path]) => path)).toEqual([
      '/api/v1/decisions',
      `/api/v1/decisions?tier=Enhanced&after=${encodeURIComponent(cursor)}`,
    ]);
  });

  it('refuses the id of a file as the cursor', async () => {
    answers(Response.json({ items: [waitingFile], next: fileId, total: 60 }));

    expect(await listDecisionFiles(token)).toEqual({ kind: 'error' });
  });

  it.each(Object.keys(waitingFile))('refuses an item without %s', async (field) => {
    answers(Response.json({ items: [{ ...waitingFile, [field]: undefined }], next: null, total: 1 }));

    expect(await listDecisionFiles(token)).toEqual({ kind: 'error' });
  });
});

describe('the options and the decisions of a file', () => {
  it('are returned', async () => {
    const fetchMock = answers(
      Response.json({ options: possibleDecisions }),
      Response.json({ items: [pastDecision] }),
      Response.json({ traceId: 'synthetic' }, { status: 404 }),
    );

    expect(await getDecisionOptions(fileId, token)).toEqual({ kind: 'ok', value: possibleDecisions });
    expect(await listDecisions(fileId, token)).toEqual({ kind: 'ok', value: [pastDecision] });
    expect(await listDecisions('../me', token)).toEqual({ kind: 'notFound' });
    expect(fetchMock.mock.calls.map(([path]) => path)).toEqual([
      `/api/v1/customer-files/${fileId}/decision-options`,
      `/api/v1/customer-files/${fileId}/decisions`,
      '/api/v1/customer-files/..%2Fme/decisions',
    ]);
  });

  it.each(Object.keys(possibleDecisions[0] ?? {}))('refuse an option without %s', async (field) => {
    answers(Response.json({ options: [{ ...possibleDecisions[0], [field]: undefined }] }));

    expect(await getDecisionOptions(fileId, token)).toEqual({ kind: 'error' });
  });

  it.each(Object.keys(pastDecision))('refuse a decision without %s', async (field) => {
    answers(Response.json({ items: [{ ...pastDecision, [field]: undefined }] }));

    expect(await listDecisions(fileId, token)).toEqual({ kind: 'error' });
  });
});

describe('decide', () => {
  it('sends the decision and returns the file', async () => {
    const fetchMock = answers(Response.json(customerFile));
    const input = { version: 4, kind: 'Reject', reason: 'RiskTooHigh' };

    expect(await decide(fileId, input, token)).toEqual({ kind: 'ok', value: customerFile });
    expect(fetchMock.mock.calls[0]?.[0]).toBe(`/api/v1/customer-files/${fileId}/decisions`);
    expect(sentBody(fetchMock, 0)).toEqual(input);
  });

  it.each([
    [404, { code: 'customer_file_not_found' }, { kind: 'notFound' }],
    [409, { code: 'stale_version' }, { kind: 'staleVersion' }],
    [400, { code: 'invalid_fields', errors: [{ field: 'reason', code: 'required' }] }, { kind: 'invalidFields' }],
    [403, { code: 'prepared_by_you' }, { kind: 'refused', code: 'prepared_by_you' }],
    [409, { code: 'sanctions_match' }, { kind: 'refused', code: 'sanctions_match' }],
    [403, {}, { kind: 'notAllowed' }],
    [400, { code: 'other' }, { kind: 'error' }],
    [500, { code: 'stale_version' }, { kind: 'error' }],
  ])('reads %i %j', async (status, body, expected) => {
    answers(Response.json(body, { status }));

    expect(await decide(fileId, { version: 4, kind: 'Approve' }, token)).toEqual(expected);
  });

  it('reads the empty answer of an authorization policy', async () => {
    answers(new Response(null, { status: 403 }));

    expect(await decide(fileId, { version: 4, kind: 'Approve' }, token)).toEqual({ kind: 'notAllowed' });
  });
});
