import { describe, expect, it, vi } from 'vitest';
import { answers, auditEntry, auditReport, fileId, sentBody } from '../testSupport.tsx';
import { checkAuditTrail, listAuditEntries, listTimeline } from './audit.ts';

const token = vi.fn(() => Promise.resolve('synthetic-token'));

describe('listTimeline', () => {
  it('asks for the file and turns the cursor into text', async () => {
    const fetchMock = answers();
    const timeline = vi.fn<typeof fetch>(() => Promise.resolve(Response.json({ items: [auditEntry], next: 50 })));
    vi.stubGlobal('fetch', timeline);

    expect(await listTimeline(fileId, token, undefined, '7')).toEqual({
      kind: 'ok',
      value: { items: [auditEntry], next: '50' },
    });
    expect(timeline.mock.calls[0]?.[0]).toBe(`/api/v1/customer-files/${fileId}/timeline?after=7`);
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('knows a file that does not exist', async () => {
    vi.stubGlobal('fetch', () => Promise.resolve(Response.json({ traceId: 'synthetic' }, { status: 404 })));

    expect(await listTimeline(fileId, token)).toEqual({ kind: 'notFound' });
  });
});

describe('listAuditEntries', () => {
  it.each([
    { sequence: '1' },
    { time: 'yesterday' },
    { roles: null },
    { action: 5 },
    { hash: 'zz' },
    { subjectId: '../me' },
    { listVersion: 'one' },
  ])('refuses an entry with %j', async (change) => {
    answers(Response.json({ items: [{ ...auditEntry, ...change }], next: null }));

    expect(await listAuditEntries(token)).toEqual({ kind: 'error' });
  });
});

describe('checkAuditTrail', () => {
  it.each([
    [null, {}],
    ['15 abc', { sequence: '15', hash: 'abc' }],
    ['  15\n abc  ', { sequence: '15', hash: 'abc' }],
    ['', { sequence: '', hash: '' }],
    ['15', { sequence: '15', hash: '' }],
    ['15 abc def', { sequence: '15', hash: 'abc def' }],
  ])('sends the kept head %j as it was typed', async (typed, body) => {
    const fetchMock = answers(Response.json(auditReport));

    expect((await checkAuditTrail(typed, token)).kind).toBe('ok');
    expect(fetchMock.mock.calls[0]?.[0]).toBe('/api/v1/audit/check');
    expect(sentBody(fetchMock, 0)).toEqual(body);
  });

  it.each([
    [409, { code: 'check_running' }, { kind: 'alreadyRunning' }],
    [400, { code: 'invalid_fields' }, { kind: 'invalidHead' }],
    [400, { code: 'malformed_request' }, { kind: 'invalidHead' }],
    [400, { code: 'something_else' }, { kind: 'error' }],
    [403, {}, { kind: 'notAllowed' }],
    [500, { code: 'check_running' }, { kind: 'error' }],
  ])('maps %i %j', async (status, body, expected) => {
    answers(Response.json(body, { status }));

    expect(await checkAuditTrail(null, token)).toEqual(expected);
  });

  it.each([
    { ranAt: 'now' },
    { counts: { entries: 1 } },
    { groups: [{ group: 'Chain' }] },
    { failureCount: null },
    { failures: [{ group: 'Chain', code: 'entry_changed', sequence: null, subject: null, subjectId: 'javascript:' }] },
    { head: { sequence: 1, hash: 'short' } },
  ])('refuses a result with %j', async (change) => {
    answers(Response.json({ ...auditReport, ...change }));

    expect(await checkAuditTrail(null, token)).toEqual({ kind: 'error' });
  });
});
