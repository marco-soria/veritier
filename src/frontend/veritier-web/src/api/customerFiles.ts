import {
  isDate,
  isId,
  isOptional,
  isRecord,
  isText,
  isTime,
  isWhole,
  send,
  type ApiResult,
  type GetAccessToken,
  type NotFound,
} from './client.ts';
import { listOf } from './lists.ts';

const path = '/api/v1/customer-files';

export interface CustomerFileListItem {
  id: string;
  status: string;
  givenName: string;
  familyName: string;
  /** Null in a draft, like the points. */
  tier: string | null;
  points: number | null;
  createdAt: string;
  updatedAt: string;
}

/** The personal and declared data is gone. Nothing of it is in the answer. */
export interface ErasedListItem {
  id: string;
  status: 'Erased';
  createdAt: string;
  updatedAt: string;
}

export interface ErasedFile extends ErasedListItem {
  version: number;
  /** Null when nothing says so: then the audit check reports it. */
  erasure: { basis: string; erasedAt: string } | null;
}

export const isErased = <T extends { status: string }>(file: T): file is Extract<T, { status: 'Erased' }> =>
  file.status === 'Erased';

/** What an erased file is called instead of a name. The start of an id is a time, so eight characters are the same for a minute. */
export const erasedName = ({ id }: ErasedListItem): string => `Erased file ${id.slice(0, 13)}`;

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
  /** What the newest decision gave, if it was an approval. It stays during a review: yyyy-MM-dd. */
  nextReviewOn: string | null;
  /** The first day on which it can be erased, in UTC. Null in a state without a period: yyyy-MM-dd. */
  erasableOn: string | null;
  /** Only of a closed file. */
  closing: { reason: string; closedAt: string } | null;
}

/** A draft, a file that was sent back, or one in review. The api checks it too. */
export const isEditable = ({ status }: CustomerFile): boolean =>
  ['Draft', 'InformationRequested', 'InReview'].includes(status);

const isListItem = (body: unknown): body is CustomerFileListItem =>
  isRecord(body) &&
  isId(body.id) &&
  isText(body.status) &&
  isText(body.givenName) &&
  isText(body.familyName) &&
  (body.tier === null || isText(body.tier)) &&
  (body.points === null || isWhole(body.points)) &&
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
  typeof body.isPoliticallyExposed === 'boolean' &&
  isOptional(body.nextReviewOn, isDate) &&
  isOptional(body.erasableOn, isDate) &&
  isOptional(body.closing, (it) => isRecord(it) && isText(it.reason) && isTime(it.closedAt));

const isErasedItem = (body: unknown): body is ErasedListItem =>
  isRecord(body) && isId(body.id) && body.status === 'Erased' && isTime(body.createdAt) && isTime(body.updatedAt);

const isErasedFile = (body: unknown): body is ErasedFile =>
  isRecord(body) &&
  isErasedItem(body) &&
  Number.isInteger(body.version) &&
  isOptional(body.erasure, (it) => isRecord(it) && isText(it.basis) && isTime(it.erasedAt));

export const parseErasedFile = (body: unknown) => (isErasedFile(body) ? body : null);

export const parseCustomerFile = (body: unknown) => (isCustomerFile(body) ? body : null);

export const listCustomerFiles = listOf(
  path,
  (body): body is CustomerFileListItem | ErasedListItem => isErasedItem(body) || isListItem(body),
);

export const getCustomerFile = (
  id: string,
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<CustomerFile | ErasedFile, NotFound>> =>
  send<CustomerFile | ErasedFile, NotFound>({
    path: `${path}/${encodeURIComponent(id)}`,
    getAccessToken,
    signal,
    parse: (body) => (isErasedFile(body) ? body : parseCustomerFile(body)),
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
  | { kind: 'notADraft' }
  | { kind: 'duplicateDocument'; existingId: string };

export type SubmitFailure = Exclude<SaveFailure, { kind: 'duplicateDocument' }> | { kind: 'noScreeningList' };

export const isFieldError = (value: unknown): value is FieldError =>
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
    case 'not_a_draft':
      return { kind: 'notADraft' };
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

async function readSubmitFailure(response: Response): Promise<SubmitFailure | null> {
  if (response.status === 409) {
    const body: unknown = await response.clone().json();
    if (isRecord(body) && body.code === 'no_screening_list') {
      return { kind: 'noScreeningList' };
    }
  }

  const failure = await readSaveFailure(response);
  return failure?.kind === 'duplicateDocument' ? null : failure;
}

/** The version is the one that the user saw. */
export const submitCustomerFile = (
  id: string,
  version: number,
  getAccessToken: GetAccessToken,
): Promise<ApiResult<CustomerFile, SubmitFailure>> =>
  send({
    path: `${path}/${id}/submission`,
    write: { method: 'POST', body: { version } },
    getAccessToken,
    parse: parseCustomerFile,
    readFailure: readSubmitFailure,
  });
