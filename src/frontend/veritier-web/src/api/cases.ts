import {
  isBoolean,
  isDate,
  isId,
  isOptional,
  isRecord,
  isText,
  isTexts,
  isTime,
  isWhole,
  send,
  type ApiResult,
  type GetAccessToken,
  type NotFound,
} from './client.ts';
import { isFieldError, type FieldError } from './customerFiles.ts';

const path = '/api/v1/cases';

export interface ReviewCaseListItem {
  id: string;
  customerFileId: string;
  status: string;
  /** Of the file, which has its own states. */
  fileStatus: string;
  givenName: string;
  familyName: string;
  tier: string;
  points: number;
  strongHits: number;
  weakHits: number;
  openedAt: string;
}

export interface ReviewCasePage {
  items: ReviewCaseListItem[];
  /** The cursor of the next page; null on the last one. */
  next: string | null;
}

/** A hit with what the list says about its entry. */
export interface ReviewCaseHit {
  reference: string;
  kind: string;
  name: string;
  isMainName: boolean;
  /** Null when the list does not have it. */
  dateOfBirth: string | null;
  /** Empty when the list has none. */
  nationalities: string[];
  score: number;
  /** The whole names are equal. A score of 1 alone does not say it. */
  sameName: boolean;
  sameDateOfBirth: boolean;
  sameNationality: boolean;
  strength: string;
  /** Null until the case is finished. */
  finding: string | null;
  reason: string | null;
}

export interface ReviewCase {
  id: string;
  customerFileId: string;
  status: string;
  fileStatus: string;
  /** The file was submitted again after this case. */
  isEarlierSubmission: boolean;
  version: number;
  openedAt: string;
  startedAt: string | null;
  startedByYou: boolean;
  finishedAt: string | null;
  finishedByYou: boolean;
  tier: string;
  points: number;
  /** Null when the file may have other values now than the ones that were screened. */
  customer: { givenName: string; familyName: string; dateOfBirth: string; nationality: string } | null;
  hits: ReviewCaseHit[];
}

const isListItem = (body: unknown): body is ReviewCaseListItem =>
  isRecord(body) &&
  isId(body.id) &&
  isId(body.customerFileId) &&
  isText(body.status) &&
  isText(body.fileStatus) &&
  isText(body.givenName) &&
  isText(body.familyName) &&
  isText(body.tier) &&
  isWhole(body.points) &&
  isWhole(body.strongHits) &&
  isWhole(body.weakHits) &&
  isTime(body.openedAt);

function parsePage(body: unknown): ReviewCasePage | null {
  if (!isRecord(body)) {
    return null;
  }

  const { items, next } = body;
  return Array.isArray(items) && items.every(isListItem) && (next === null || isId(next)) ? { items, next } : null;
}

const isHit = (hit: unknown): hit is ReviewCaseHit =>
  isRecord(hit) &&
  isText(hit.reference) &&
  isText(hit.kind) &&
  isText(hit.name) &&
  isBoolean(hit.isMainName) &&
  isOptional(hit.dateOfBirth, isDate) &&
  isTexts(hit.nationalities) &&
  typeof hit.score === 'number' &&
  isBoolean(hit.sameName) &&
  isBoolean(hit.sameDateOfBirth) &&
  isBoolean(hit.sameNationality) &&
  isText(hit.strength) &&
  isOptional(hit.finding, isText) &&
  isOptional(hit.reason, isText);

const isCustomer = (body: unknown) =>
  isRecord(body) &&
  isText(body.givenName) &&
  isText(body.familyName) &&
  isDate(body.dateOfBirth) &&
  isText(body.nationality);

const isReviewCase = (body: unknown): body is ReviewCase =>
  isRecord(body) &&
  isId(body.id) &&
  isId(body.customerFileId) &&
  isText(body.status) &&
  isText(body.fileStatus) &&
  isBoolean(body.isEarlierSubmission) &&
  isWhole(body.version) &&
  isTime(body.openedAt) &&
  isOptional(body.startedAt, isTime) &&
  isBoolean(body.startedByYou) &&
  isOptional(body.finishedAt, isTime) &&
  isBoolean(body.finishedByYou) &&
  isText(body.tier) &&
  isWhole(body.points) &&
  isOptional(body.customer, isCustomer) &&
  Array.isArray(body.hits) &&
  body.hits.every(isHit);

const readNotFound = (response: Response): Promise<NotFound | null> =>
  Promise.resolve(response.status === 404 ? { kind: 'notFound' } : null);

/** Oldest first. Without a status every case comes. */
export const listCases = (
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
  after?: string,
  status?: string,
): Promise<ApiResult<ReviewCasePage>> => {
  const search = new URLSearchParams({ ...(status && { status }), ...(after && { after }) }).toString();
  return send({ path: search ? `${path}?${search}` : path, getAccessToken, signal, parse: parsePage });
};

export const getCase = (
  id: string,
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<ReviewCase, NotFound>> =>
  send<ReviewCase, NotFound>({
    path: `${path}/${encodeURIComponent(id)}`,
    getAccessToken,
    signal,
    parse: (body) => (isReviewCase(body) ? body : null),
    readFailure: readNotFound,
  });

/** The newest case of a file. Most files have none. */
export const getCaseOfFile = (
  fileId: string,
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<ReviewCaseListItem, NotFound>> =>
  send<ReviewCaseListItem, NotFound>({
    path: `/api/v1/customer-files/${encodeURIComponent(fileId)}/case`,
    getAccessToken,
    signal,
    parse: (body) => (isListItem(body) ? body : null),
    readFailure: readNotFound,
  });

export type WorkFailure =
  | NotFound
  /** Somebody else started or finished the case. */
  | { kind: 'changed' }
  | { kind: 'invalidFields'; errors: FieldError[] };

async function readWorkFailure(response: Response): Promise<WorkFailure | null> {
  if (![400, 404, 409].includes(response.status)) {
    return null;
  }

  const body: unknown = await response.json();
  if (!isRecord(body)) {
    return null;
  }

  const { code, errors } = body;
  switch (code) {
    case 'case_not_found':
      return { kind: 'notFound' };
    case 'stale_version':
    case 'case_not_open':
    case 'case_not_in_progress':
      return { kind: 'changed' };
    case 'invalid_fields':
      return Array.isArray(errors) && errors.length > 0 && errors.every(isFieldError)
        ? { kind: 'invalidFields', errors: errors.map(({ field, code }) => ({ field, code })) }
        : null;
    default:
      return null;
  }
}

/** The new status. */
const work = (action: string, id: string, body: object, getAccessToken: GetAccessToken) =>
  send<string, WorkFailure>({
    path: `${path}/${id}/${action}`,
    write: { method: 'POST', body },
    getAccessToken,
    parse: (answer) => (isRecord(answer) && isText(answer.status) ? answer.status : null),
    readFailure: readWorkFailure,
  });

/** The version is the one that the user saw. */
export const startCase = (id: string, version: number, getAccessToken: GetAccessToken) =>
  work('start', id, { version }, getAccessToken);

export interface Finding {
  reference: string;
  finding: string;
  /** Only for a false positive. */
  reason?: string;
}

/** Ends the work. The api decides how: the caller only says what each hit is. */
export const finishCase = (id: string, version: number, findings: Finding[], getAccessToken: GetAccessToken) =>
  work('findings', id, { version, findings }, getAccessToken);
