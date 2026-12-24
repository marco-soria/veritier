import {
  isDate,
  isId,
  isOptional,
  isRecord,
  isText,
  isWhole,
  send,
  type ApiResult,
  type GetAccessToken,
  type NotFound,
} from './client.ts';
import { parseCustomerFile, parseErasedFile, type CustomerFile, type ErasedFile } from './customerFiles.ts';

const path = '/api/v1/retention';

export interface RetentionPeriod {
  basis: string;
  days: number;
  /** How many files are due now. */
  due: number;
}

export interface DueFile {
  id: string;
  status: string;
  /** The first day on which it could be erased, in UTC: yyyy-MM-dd. */
  dueOn: string;
}

export interface RetentionStatus {
  policyVersion: number;
  periods: RetentionPeriod[];
  due: number;
  /** The first ones that a run erases. */
  files: DueFile[];
  /** The database still has to clean up after an earlier erasure. */
  isCleanupPending: boolean;
}

/** What one request did, and how many files are due after it. */
export interface ErasureProgress {
  erased: number;
  /** The ids of the files that do not agree with the audit trail. They stay due. */
  refused: string[];
  /** Null when the run has come to its end. */
  next: string | null;
  left: number;
  isCleanupPending: boolean;
}

const isPeriod = (body: unknown): body is RetentionPeriod =>
  isRecord(body) && isText(body.basis) && isWhole(body.days) && isWhole(body.due);

const isDueFile = (body: unknown): body is DueFile =>
  isRecord(body) && isId(body.id) && isText(body.status) && isDate(body.dueOn);

const isStatus = (body: unknown): body is RetentionStatus & Record<string, unknown> =>
  isRecord(body) &&
  isWhole(body.policyVersion) &&
  Array.isArray(body.periods) &&
  body.periods.every(isPeriod) &&
  isWhole(body.due) &&
  Array.isArray(body.files) &&
  body.files.every(isDueFile) &&
  typeof body.isCleanupPending === 'boolean';

const isProgress = (body: unknown): body is ErasureProgress & Record<string, unknown> =>
  isRecord(body) &&
  isWhole(body.erased) &&
  Array.isArray(body.refused) &&
  body.refused.every(isId) &&
  isOptional(body.next, isText) &&
  isWhole(body.left) &&
  typeof body.isCleanupPending === 'boolean';

export const getRetention = (
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<RetentionStatus>> =>
  send({ path, getAccessToken, signal, parse: (body) => (isStatus(body) ? body : null) });

/** Erases the next files that are due. Pass the cursor of the last answer, or null to begin. */
export const eraseDueFiles = (
  after: string | null,
  getAccessToken: GetAccessToken,
): Promise<ApiResult<ErasureProgress>> =>
  send({
    path: `${path}/erasures`,
    write: { method: 'POST', body: { after } },
    getAccessToken,
    parse: (body) => (isProgress(body) ? body : null),
  });

export type FinalStepFailure =
  | NotFound
  | { kind: 'staleVersion' }
  /** The file is not in a state that allows it any more. */
  | { kind: 'notPossible' }
  | { kind: 'trailMismatch' };

const failures = new Map<unknown, FinalStepFailure>([
  ['customer_file_not_found', { kind: 'notFound' }],
  ['stale_version', { kind: 'staleVersion' }],
  ['not_closable', { kind: 'notPossible' }],
  ['not_erasable', { kind: 'notPossible' }],
  ['trail_mismatch', { kind: 'trailMismatch' }],
]);

async function readFailure(response: Response): Promise<FinalStepFailure | null> {
  if (![404, 409].includes(response.status)) {
    return null;
  }

  const body: unknown = await response.json();
  return (isRecord(body) && failures.get(body.code)) || null;
}

/** The version is the one that the user saw, here and below. */
export const endRelationship = (
  id: string,
  input: { version: number; reason: string },
  getAccessToken: GetAccessToken,
): Promise<ApiResult<CustomerFile, FinalStepFailure>> =>
  send({
    path: `/api/v1/customer-files/${id}/closure`,
    write: { method: 'POST', body: input },
    getAccessToken,
    parse: parseCustomerFile,
    readFailure,
  });

/** Of a draft, because the customer asked for it. */
export const eraseDraft = (
  id: string,
  version: number,
  getAccessToken: GetAccessToken,
): Promise<ApiResult<ErasedFile, FinalStepFailure>> =>
  send({
    path: `/api/v1/customer-files/${id}/erasure`,
    write: { method: 'POST', body: { version } },
    getAccessToken,
    parse: parseErasedFile,
    readFailure,
  });
