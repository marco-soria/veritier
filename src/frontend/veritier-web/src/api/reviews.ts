import { isHit, type Hit } from './assessments.ts';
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
import { parseCustomerFile, type CustomerFile } from './customerFiles.ts';
import { listOf } from './lists.ts';

const path = '/api/v1/customer-files';

/** An approved file, or one in review. */
export interface ReviewFile {
  id: string;
  givenName: string;
  familyName: string;
  tier: string;
  /** What the newest approval gave: yyyy-MM-dd. */
  dueOn: string;
  /** Counted by the api, in UTC. Zero is today, and below zero the file is overdue. */
  daysUntilDue: number;
  /** Null unless the file is in review. */
  startedAt: string | null;
  /** The list version that new hits were found on. Null without any. */
  newHitsOnList: number | null;
}

export interface CurrentReview {
  reason: string;
  dueOn: string;
  startedAt: string;
  byYou: boolean;
}

/** Whether the signed-in user can start a review, or the code of why not. The api has the only copy of the rule. */
export interface ReviewOptions {
  refusal: string | null;
  /** Empty when the user cannot start one. */
  reasons: string[];
  /** Only of an approved file. */
  daysUntilDue: number | null;
  /** The user is a reviewer, and what is known of the file needs another one after them. */
  leavesItToAnotherReviewer: boolean;
  /** Only of a file in review. */
  current: CurrentReview | null;
  /** Only of an approved file: what is known from the lists that are newer than its approval. */
  comparison: ListComparison | null;
}

export interface NewHit extends Hit {
  /** What is new since the approval. */
  novelty: string;
}

export interface ListComparison {
  /** The active list version, when the file was not compared with it yet. */
  notComparedWith: number | null;
  /** Null when the file was never compared since its approval. */
  newest: { listId: string; listNumber: number; comparedAt: string; newHits: NewHit[] } | null;
}

/** Two numbers about the approved files. They are not parts of one total: a file can be in both. */
export interface ComparisonStatus {
  /** The active list version. Null before the first one. */
  listNumber: number | null;
  notCompared: number;
  withNewHits: number;
}

/** What one request did, and how many files are left. */
export interface ComparisonProgress {
  listNumber: number;
  compared: number;
  withNewHits: number;
  left: number;
}

const isReviewFile = (body: unknown): body is ReviewFile =>
  isRecord(body) &&
  isId(body.id) &&
  isText(body.givenName) &&
  isText(body.familyName) &&
  isText(body.tier) &&
  isDate(body.dueOn) &&
  isWhole(body.daysUntilDue) &&
  isOptional(body.startedAt, isTime) &&
  isOptional(body.newHitsOnList, isWhole);

const isCurrent = (body: unknown): body is CurrentReview =>
  isRecord(body) && isText(body.reason) && isDate(body.dueOn) && isTime(body.startedAt) && isBoolean(body.byYou);

const isNewHit = (hit: unknown) => isRecord(hit) && isHit(hit) && isText(hit.novelty);

const isComparison = (body: unknown): body is ListComparison =>
  isRecord(body) &&
  isOptional(body.notComparedWith, isWhole) &&
  isOptional(
    body.newest,
    (newest) =>
      isRecord(newest) &&
      isId(newest.listId) &&
      isWhole(newest.listNumber) &&
      isTime(newest.comparedAt) &&
      Array.isArray(newest.newHits) &&
      newest.newHits.every(isNewHit),
  );

const isOptions = (body: unknown): body is ReviewOptions & Record<string, unknown> =>
  isRecord(body) &&
  isOptional(body.refusal, isText) &&
  isTexts(body.reasons) &&
  isOptional(body.daysUntilDue, isWhole) &&
  isBoolean(body.leavesItToAnotherReviewer) &&
  isOptional(body.current, isCurrent) &&
  isOptional(body.comparison, isComparison);

/** A date and the id of a file, because many files can have the same date. */
const isCursor = (value: unknown): value is string =>
  isText(value) && isDate(value.slice(0, 10)) && value[10] === '_' && isId(value.slice(11));

export const listReviewFiles = listOf('/api/v1/reviews', isReviewFile, isCursor);

export const getReviewOptions = (id: string, getAccessToken: GetAccessToken, signal?: AbortSignal) =>
  send<ReviewOptions, NotFound>({
    path: `${path}/${encodeURIComponent(id)}/review-options`,
    getAccessToken,
    signal,
    parse: (body) => (isOptions(body) ? body : null),
    readFailure: (response) => Promise.resolve(response.status === 404 ? { kind: 'notFound' } : null),
  });

const isStatus = (body: unknown): body is ComparisonStatus & Record<string, unknown> =>
  isRecord(body) && isOptional(body.listNumber, isWhole) && isWhole(body.notCompared) && isWhole(body.withNewHits);

const isProgress = (body: unknown): body is ComparisonProgress & Record<string, unknown> =>
  isRecord(body) &&
  isWhole(body.listNumber) &&
  isWhole(body.compared) &&
  isWhole(body.withNewHits) &&
  isWhole(body.left);

export const getComparisonStatus = (
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<ComparisonStatus>> =>
  send({
    path: '/api/v1/reviews/screening',
    getAccessToken,
    signal,
    parse: (body) => (isStatus(body) ? body : null),
  });

export interface ListChanged {
  kind: 'listChanged';
}

/** Compares the next files with the active list. The version is the one that the user saw. */
export const compareApprovedFiles = (
  listNumber: number,
  getAccessToken: GetAccessToken,
): Promise<ApiResult<ComparisonProgress, ListChanged>> =>
  send<ComparisonProgress, ListChanged>({
    path: '/api/v1/reviews/screening',
    write: { method: 'POST', body: { listNumber } },
    getAccessToken,
    parse: (body) => (isProgress(body) ? body : null),
    readFailure: async (response) => {
      const body: unknown = response.status === 409 ? await response.json() : null;
      return isRecord(body) && body.code === 'list_changed' ? { kind: 'listChanged' } : null;
    },
  });

export type StartReviewFailure =
  | NotFound
  | { kind: 'staleVersion' }
  | { kind: 'notApproved' }
  /** The date came or the file was compared after the page was opened, so the reasons are others. */
  | { kind: 'invalidFields' };

const failures = new Map<unknown, StartReviewFailure>([
  ['customer_file_not_found', { kind: 'notFound' }],
  ['stale_version', { kind: 'staleVersion' }],
  ['not_approved', { kind: 'notApproved' }],
  ['invalid_fields', { kind: 'invalidFields' }],
]);

async function readStartFailure(response: Response): Promise<StartReviewFailure | null> {
  if (![400, 404, 409].includes(response.status)) {
    return null;
  }

  const body: unknown = await response.json();
  return (isRecord(body) && failures.get(body.code)) || null;
}

/** The version is the one that the user saw. */
export const startReview = (
  id: string,
  input: { version: number; reason: string },
  getAccessToken: GetAccessToken,
): Promise<ApiResult<CustomerFile, StartReviewFailure>> =>
  send({
    path: `${path}/${id}/reviews`,
    write: { method: 'POST', body: input },
    getAccessToken,
    parse: parseCustomerFile,
    readFailure: readStartFailure,
  });
