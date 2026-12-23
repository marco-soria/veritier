import { describe, expect, it } from 'vitest';
import { answers, customerFile, fileId } from '../testSupport.tsx';
import { getCustomerFile, listCustomerFiles } from './customerFiles.ts';

const token = () => Promise.resolve('synthetic-token');
const item = customerFile;

describe('listCustomerFiles', () => {
  it('asks for a page and returns it', async () => {
    const page = { items: [item], next: fileId };
    const fetchMock = answers(Response.json(page), Response.json({ items: [], next: null }));

    expect(await listCustomerFiles(token)).toEqual({ kind: 'ok', value: page });
    expect(await listCustomerFiles(token, undefined, fileId)).toEqual({ kind: 'ok', value: { items: [], next: null } });
    expect(fetchMock.mock.calls.map(([path]) => path)).toEqual([
      '/api/v1/customer-files',
      `/api/v1/customer-files?after=${fileId}`,
    ]);
  });

  it.each([
    [null],
    [[]],
    [{ items: [item] }],
    [{ items: {}, next: null }],
    [{ items: [item], next: '../me' }],
    [{ items: [{ ...item, id: '../me' }], next: null }],
    [{ items: [{ ...item, createdAt: 'yesterday' }], next: null }],
    [{ items: [{ ...item, givenName: null }], next: null }],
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

  it('knows a file that does not exist, and keeps the shared outcomes', async () => {
    answers(
      Response.json({ code: 'customer_file_not_found' }, { status: 404 }),
      new Response(null, { status: 404 }),
      new Response(null, { status: 401 }),
      new Response(null, { status: 500 }),
    );

    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'notFound' });
    expect(await getCustomerFile('not an id', token)).toEqual({ kind: 'notFound' });
    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'signInAgain' });
    expect(await getCustomerFile(fileId, token)).toEqual({ kind: 'error' });
  });
});
