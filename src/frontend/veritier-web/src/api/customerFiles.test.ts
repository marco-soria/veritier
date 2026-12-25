import { describe, expect, it, vi } from 'vitest';
import { answers, customerFile, erasedFile, fileId, listPage, sentBody, submittedFile } from '../testSupport.tsx';
import {
  createCustomerFile,
  editCustomerFile,
  getCustomerFile,
  listCustomerFiles,
  submitCustomerFile,
} from './customerFiles.ts';

const token = () => Promise.resolve('synthetic-token');
const item = customerFile;

describe('listCustomerFiles', () => {
  it('asks for a page and returns it', async () => {
    const page = { items: [item], next: fileId, total: 60 };
    const last = { items: [], next: null, total: null };
    const fetchMock = answers(Response.json(page), Response.json(last));

    expect(await listCustomerFiles(token)).toEqual({ kind: 'ok', value: page });
    expect(await listCustomerFiles(token, undefined, {}, fileId)).toEqual({ kind: 'ok', value: last });
    expect(fetchMock.mock.calls.map(([path]) => path)).toEqual([
      '/api/v1/customer-files',
      `/api/v1/customer-files?after=${fileId}`,
    ]);
  });

  it('sends the filters with and without a cursor', async () => {
    const empty = () => listPage([]);
    const fetchMock = answers(empty(), empty());

    await listCustomerFiles(token, undefined, { filters: { tier: 'Enhanced', status: '' } });
    await listCustomerFiles(token, undefined, { filters: { status: 'Submitted', tier: 'Enhanced' } }, fileId);
    expect(fetchMock.mock.calls.map(([path]) => path)).toEqual([
      '/api/v1/customer-files?tier=Enhanced',
      `/api/v1/customer-files?status=Submitted&tier=Enhanced&after=${fileId}`,
    ]);
  });

  it('sends a name in the body only, with everything else', async () => {
    const fetchMock = answers(listPage([]), listPage([]));

    await listCustomerFiles(token, undefined, { text: 'zyx' });
    await listCustomerFiles(token, undefined, { text: 'zyx', filters: { tier: 'Enhanced' } }, fileId);
    expect(fetchMock.mock.calls.map(([path, init]) => [path, init?.method])).toEqual([
      ['/api/v1/customer-files/search', 'POST'],
      ['/api/v1/customer-files/search', 'POST'],
    ]);
    expect(sentBody(fetchMock, 0)).toEqual({ text: 'zyx' });
    expect(sentBody(fetchMock, 1)).toEqual({ text: 'zyx', tier: 'Enhanced', after: fileId });
  });

  it('gives the codes of a refused name, and nothing else of the answer', async () => {
    answers(
      Response.json(
        { code: 'invalid_fields', errors: [{ field: 'text', code: 'too_short', value: 'z' }] },
        { status: 400 },
      ),
      Response.json({ code: 'malformed_request' }, { status: 400 }),
    );

    expect(await listCustomerFiles(token, undefined, { text: 'z' })).toEqual({
      kind: 'invalidFields',
      errors: [{ field: 'text', code: 'too_short' }],
    });
    expect(await listCustomerFiles(token, undefined, { text: 'z' })).toEqual({ kind: 'error' });
  });

  it.each([
    [null],
    [[]],
    [{ items: [item], next: null }],
    [{ items: [item], next: null, total: '1' }],
    [{ items: [item], total: 1 }],
    [{ items: {}, next: null, total: 1 }],
    [{ items: [item], next: '../me', total: 1 }],
    [{ items: [{ ...item, id: '../me' }], next: null, total: 1 }],
    [{ items: [{ ...item, createdAt: 'yesterday' }], next: null, total: 1 }],
    [{ items: [{ ...item, givenName: null }], next: null, total: 1 }],
    [{ items: [{ ...item, tier: 3 }], next: null, total: 1 }],
    [{ items: [{ ...item, points: '80' }], next: null, total: 1 }],
  ])('refuses the shape %j', async (body) => {
    answers(Response.json(body));

    expect(await listCustomerFiles(token)).toEqual({ kind: 'error' });
  });
});

describe('getCustomerFile', () => {
  it('returns the file', async () => {
    const fetchMock = answers(Response.json(customerFile));

    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'ok', value: customerFile });
    expect(fetchMock.mock.calls[0]?.[0]).toBe(`/api/v1/customer-files/${fileId}`);
  });

  it.each(Object.keys(customerFile))('refuses a file without %s', async (field) => {
    answers(Response.json({ ...customerFile, [field]: undefined }));

    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'error' });
  });

  it('knows an erased file, which has no values', async () => {
    answers(Response.json(erasedFile), listPage([erasedFile, item]));

    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'ok', value: erasedFile });
    expect(await listCustomerFiles(token)).toMatchObject({ kind: 'ok', value: { items: [erasedFile, item] } });
  });

  it('refuses a file without a name that was not erased', async () => {
    const nameless = { ...erasedFile, status: 'Draft' };
    answers(Response.json(nameless), listPage([nameless]));

    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'error' });
    expect(await listCustomerFiles(token)).toEqual({ kind: 'error' });
  });

  it('knows a file that does not exist, and keeps the shared outcomes', async () => {
    answers(
      Response.json({ code: 'customer_file_not_found' }, { status: 404 }),
      Response.json({ traceId: 'synthetic' }, { status: 404 }),
      new Response(null, { status: 401 }),
      new Response(null, { status: 500 }),
    );

    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'notFound' });
    expect(await getCustomerFile('not an id', token)).toEqual({ kind: 'notFound' });
    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'signInAgain' });
    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'error' });
  });
});

describe('saving', () => {
  const input = {
    givenName: 'Zyxwina',
    familyName: 'Testperson',
    dateOfBirth: '1990-02-03',
    nationality: 'PE',
    countryOfResidence: 'BR',
    documentType: 'Passport',
    documentIssuingCountry: 'PE',
    occupation: 'Retired',
    expectedMonthlyVolumeUsd: 'Under1000',
    sourceOfFunds: 'Pension',
  };
  const problem = (status: number, body: unknown) => Response.json(body, { status });

  it('sends the body, and asks for a token without a redirect', async () => {
    const fetchMock = answers(Response.json(customerFile, { status: 201 }), Response.json(customerFile));
    const getAccessToken = vi.fn(token);

    expect(await createCustomerFile(input, getAccessToken)).toEqual({ kind: 'ok', value: customerFile });
    expect(await editCustomerFile(fileId, { ...input, version: 3 }, getAccessToken)).toMatchObject({ kind: 'ok' });

    const requests = fetchMock.mock.calls.map(([path, init]) => [path, init?.method]);
    expect(requests).toEqual([
      ['/api/v1/customer-files', 'POST'],
      [`/api/v1/customer-files/${fileId}`, 'PUT'],
    ]);
    expect(sentBody(fetchMock, 0)).toEqual(input);
    expect(sentBody(fetchMock, 1)).toEqual({ ...input, version: 3 });
    expect(new Headers(fetchMock.mock.calls[0]?.[1]?.headers).get('Content-Type')).toBe('application/json');
    expect(getAccessToken.mock.calls).toEqual([[{ redirect: false }], [{ redirect: false }]]);
  });

  it.each([
    [
      400,
      { code: 'invalid_fields', title: 'Server text', errors: [{ field: 'givenName', code: 'required', text: 'x' }] },
      { kind: 'invalidFields', errors: [{ field: 'givenName', code: 'required' }] },
    ],
    [409, { code: 'stale_version' }, { kind: 'staleVersion' }],
    [409, { code: 'not_a_draft' }, { kind: 'notADraft' }],
    [409, { code: 'duplicate_document', existingId: fileId }, { kind: 'duplicateDocument', existingId: fileId }],
    [404, { code: 'customer_file_not_found' }, { kind: 'notFound' }],
    [401, {}, { kind: 'signInAgain' }],
    [403, {}, { kind: 'notAllowed' }],
    [429, {}, { kind: 'tooManyRequests', retryAfterSeconds: null }],
    [500, {}, { kind: 'error' }],
    // Malformed answers.
    [400, { code: 'malformed_request' }, { kind: 'error' }],
    [400, { code: 'invalid_fields' }, { kind: 'error' }],
    [400, { code: 'invalid_fields', errors: [] }, { kind: 'error' }],
    [400, { code: 'invalid_fields', errors: [{ field: 'givenName' }] }, { kind: 'error' }],
    [400, null, { kind: 'error' }],
    [404, { traceId: 'synthetic' }, { kind: 'error' }],
    [409, { code: 'duplicate_document' }, { kind: 'error' }],
    [409, { code: 'duplicate_document', existingId: '../me' }, { kind: 'error' }],
    [409, { code: 'something_new' }, { kind: 'error' }],
    [200, { id: fileId }, { kind: 'error' }],
  ])('maps %i %j', async (status, body, expected) => {
    answers(problem(status, body));

    expect(await editCustomerFile(fileId, { ...input, version: 3 }, token)).toEqual(expected);
  });

  it('gives an error for an answer that is not JSON', async () => {
    answers(new Response('<html>', { status: 409 }));

    expect(await createCustomerFile(input, token)).toEqual({ kind: 'error' });
  });
});

describe('submitCustomerFile', () => {
  it('sends the version, and asks for a token without a redirect', async () => {
    const fetchMock = answers(Response.json(submittedFile));
    const getAccessToken = vi.fn(token);

    expect(await submitCustomerFile(fileId, 3, getAccessToken)).toEqual({ kind: 'ok', value: submittedFile });
    expect(fetchMock.mock.calls[0]?.[0]).toBe(`/api/v1/customer-files/${fileId}/submission`);
    expect(fetchMock.mock.calls[0]?.[1]?.method).toBe('POST');
    expect(sentBody(fetchMock, 0)).toEqual({ version: 3 });
    expect(getAccessToken).toHaveBeenCalledWith({ redirect: false });
  });

  it.each([
    [409, { code: 'stale_version' }, { kind: 'staleVersion' }],
    [409, { code: 'not_a_draft' }, { kind: 'notADraft' }],
    [409, { code: 'no_screening_list' }, { kind: 'noScreeningList' }],
    [409, { code: 'duplicate_document', existingId: fileId }, { kind: 'error' }],
    [404, { code: 'customer_file_not_found' }, { kind: 'notFound' }],
    [
      400,
      { code: 'invalid_fields', errors: [{ field: 'givenName', code: 'invalid' }] },
      { kind: 'invalidFields', errors: [{ field: 'givenName', code: 'invalid' }] },
    ],
  ])('maps %i %j', async (status, body, expected) => {
    answers(Response.json(body, { status }));

    expect(await submitCustomerFile(fileId, 3, token)).toEqual(expected);
  });

  it.each([
    [401, 'signInAgain'],
    [403, 'notAllowed'],
    [500, 'error'],
  ])('keeps the shared outcome of %i without a body', async (status, kind) => {
    answers(new Response(null, { status }));

    expect(await submitCustomerFile(fileId, 3, token)).toEqual({ kind });
  });
});
