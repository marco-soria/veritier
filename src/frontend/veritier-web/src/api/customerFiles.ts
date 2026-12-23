import { isRecord, send, type ApiResult, type GetAccessToken } from './client.ts';

const path = '/api/v1/customer-files';

export interface CustomerFileListItem {
  id: string;
  status: string;
  givenName: string;
  familyName: string;
  createdAt: string;
  updatedAt: string;
}

export interface CustomerFile extends CustomerFileListItem {
  version: number;
  /** A calendar date: yyyy-MM-dd. */
  dateOfBirth: string;
  nationality: string;
  countryOfResidence: string;
  documentType: string;
  documentIssuingCountry: string;
  documentLast4: string;
  occupation: string;
  expectedMonthlyVolumeUsd: string;
  sourceOfFunds: string;
  isPoliticallyExposed: boolean;
}

export interface CustomerFilePage {
  items: CustomerFileListItem[];
  /** The cursor of the next page; null on the last one. */
  next: string | null;
}

export interface NotFound {
  kind: 'notFound';
}

const isText = (value: unknown): value is string => typeof value === 'string';
// Ids become part of addresses, and dates are formatted: both must be what they claim to be.
const isId = (value: unknown): value is string =>
  isText(value) && /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(value);
const isTime = (value: unknown) => isText(value) && !Number.isNaN(Date.parse(value));
const isDate = (value: unknown) => isTime(value) && /^\d{4}-\d\d-\d\d$/.test(String(value));

const isListItem = (body: unknown): body is CustomerFileListItem =>
  isRecord(body) &&
  isId(body.id) &&
  isText(body.status) &&
  isText(body.givenName) &&
  isText(body.familyName) &&
  isTime(body.createdAt) &&
  isTime(body.updatedAt);

const isCustomerFile = (body: unknown): body is CustomerFile =>
  isRecord(body) &&
  isListItem(body) &&
  Number.isInteger(body.version) &&
  isDate(body.dateOfBirth) &&
  isText(body.nationality) &&
  isText(body.countryOfResidence) &&
  isText(body.documentType) &&
  isText(body.documentIssuingCountry) &&
  isText(body.documentLast4) &&
  isText(body.occupation) &&
  isText(body.expectedMonthlyVolumeUsd) &&
  isText(body.sourceOfFunds) &&
  typeof body.isPoliticallyExposed === 'boolean';

const parseCustomerFile = (body: unknown) => (isCustomerFile(body) ? body : null);

function parsePage(body: unknown): CustomerFilePage | null {
  if (!isRecord(body)) {
    return null;
  }

  const { items, next } = body;
  return Array.isArray(items) && items.every(isListItem) && (next === null || isId(next)) ? { items, next } : null;
}

/** Newest first. Pass the cursor of the last page for the one after it. */
export const listCustomerFiles = (
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
  after?: string,
): Promise<ApiResult<CustomerFilePage>> =>
  send({ path: after ? `${path}?after=${after}` : path, getAccessToken, signal, parse: parsePage });

export const getCustomerFile = (
  id: string,
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<CustomerFile, NotFound>> =>
  send<CustomerFile, NotFound>({
    path: `${path}/${encodeURIComponent(id)}`,
    getAccessToken,
    signal,
    parse: parseCustomerFile,
    // An address that is not an id has no code in its 404.
    readFailure: (response) => Promise.resolve(response.status === 404 ? { kind: 'notFound' } : null),
  });

/** What the user typed. The api checks it. */
export interface CustomerFileInput {
  givenName: string;
  familyName: string;
  dateOfBirth: string;
  nationality: string;
  countryOfResidence: string;
  documentType: string;
  documentIssuingCountry: string;
  /** Left out of an edit to keep the saved one. */
  documentNumber?: string;
  occupation: string;
  expectedMonthlyVolumeUsd: string;
  sourceOfFunds: string;
  isPoliticallyExposed?: boolean;
}

export interface FieldError {
  field: string;
  code: string;
}

export type SaveFailure =
  | NotFound
  | { kind: 'invalidFields'; errors: FieldError[] }
  | { kind: 'staleVersion' }
  | { kind: 'duplicateDocument'; existingId: string };

const isFieldError = (value: unknown): value is FieldError =>
  isRecord(value) && isText(value.field) && isText(value.code);

async function readSaveFailure(response: Response): Promise<SaveFailure | null> {
  if (![400, 404, 409].includes(response.status)) {
    return null;
  }

  const body: unknown = await response.json();
  if (!isRecord(body)) {
    return null;
  }

  const { code, errors, existingId } = body;
  switch (code) {
    case 'invalid_fields':
      return Array.isArray(errors) && errors.length > 0 && errors.every(isFieldError)
        ? { kind: 'invalidFields', errors: errors.map(({ field, code }) => ({ field, code })) }
        : null;
    case 'stale_version':
      return { kind: 'staleVersion' };
    case 'duplicate_document':
      return isId(existingId) ? { kind: 'duplicateDocument', existingId } : null;
    case 'customer_file_not_found':
      return { kind: 'notFound' };
    default:
      return null;
  }
}

export const createCustomerFile = (
  input: CustomerFileInput,
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<CustomerFile, SaveFailure>> =>
  send({
    path,
    write: { method: 'POST', body: input },
    getAccessToken,
    signal,
    parse: parseCustomerFile,
    readFailure: readSaveFailure,
  });

/** The version is the one that the user saw. */
export const editCustomerFile = (
  id: string,
  input: CustomerFileInput & { version: number },
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<CustomerFile, SaveFailure>> =>
  send({
    path: `${path}/${id}`,
    write: { method: 'PUT', body: input },
    getAccessToken,
    signal,
    parse: parseCustomerFile,
    readFailure: readSaveFailure,
  });
