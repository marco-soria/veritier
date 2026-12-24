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

/** A file that waits for a decision or has one. */
export interface DecisionFile {
  id: string;
  givenName: string;
  familyName: string;
  tier: string;
  points: number;
  submittedAt: string;
  /** Null when the file needed no case. */
  caseOutcome: string | null;
  /** The newest one. Null while the file waits. */
  decision: PastDecision | null;
}

/** What the signed-in user can do with a file, or the code of why not. The api has the only copy of the rule. */
export interface DecisionOption {
  kind: string;
  refusal: string | null;
  /** Empty when the decision has no reason. */
  reasons: string[];
  needsStatement: boolean;
  /** Only for an approval. */
  nextReviewOn: string | null;
}

export interface PastDecision {
  kind: string;
  reason: string | null;
  statement: boolean;
  decidedAt: string;
  byYou: boolean;
  nextReviewOn: string | null;
}

const isOption = (body: unknown): body is DecisionOption =>
  isRecord(body) &&
  isText(body.kind) &&
  isOptional(body.refusal, isText) &&
  isTexts(body.reasons) &&
  isBoolean(body.needsStatement) &&
  isOptional(body.nextReviewOn, isDate);

const isPastDecision = (body: unknown): body is PastDecision =>
  isRecord(body) &&
  isText(body.kind) &&
  isOptional(body.reason, isText) &&
  isBoolean(body.statement) &&
  isTime(body.decidedAt) &&
  isBoolean(body.byYou) &&
  isOptional(body.nextReviewOn, isDate);

const isDecisionFile = (body: unknown): body is DecisionFile =>
  isRecord(body) &&
  isId(body.id) &&
  isText(body.givenName) &&
  isText(body.familyName) &&
  isText(body.tier) &&
  isWhole(body.points) &&
  isTime(body.submittedAt) &&
  isOptional(body.caseOutcome, isText) &&
  isOptional(body.decision, isPastDecision);

/** The time that the order goes by, and the id of the file. */
const isCursor = (value: unknown): value is string =>
  isText(value) && isTime(value.slice(0, 27)) && value[27] === '_' && isId(value.slice(28));

export const listDecisionFiles = listOf('/api/v1/decisions', isDecisionFile, isCursor);

const ofFile = <T>(
  id: string,
  what: string,
  parse: (body: unknown) => T | null,
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
) =>
  send<T, NotFound>({
    path: `${path}/${encodeURIComponent(id)}/${what}`,
    getAccessToken,
    signal,
    parse,
    readFailure: (response) => Promise.resolve(response.status === 404 ? { kind: 'notFound' } : null),
  });

export const getDecisionOptions = (id: string, getAccessToken: GetAccessToken, signal?: AbortSignal) =>
  ofFile(
    id,
    'decision-options',
    (body) => (isRecord(body) && Array.isArray(body.options) && body.options.every(isOption) ? body.options : null),
    getAccessToken,
    signal,
  );

/** Newest first. */
export const listDecisions = (id: string, getAccessToken: GetAccessToken, signal?: AbortSignal) =>
  ofFile(
    id,
    'decisions',
    (body) => (isRecord(body) && Array.isArray(body.items) && body.items.every(isPastDecision) ? body.items : null),
    getAccessToken,
    signal,
  );

export interface DecisionInput {
  /** The one that the user saw. */
  version: number;
  kind: string;
  reason?: string;
  statement?: boolean;
}

export type DecideFailure =
  | NotFound
  | { kind: 'staleVersion' }
  | { kind: 'invalidFields' }
  /** The api refused it for this user or this file. The code is one of an option's. */
  | { kind: 'refused'; code: string };

async function readDecideFailure(response: Response): Promise<DecideFailure | null> {
  if (![400, 403, 404, 409].includes(response.status)) {
    return null;
  }

  // The answer of an authorization policy has no body.
  const body: unknown = await response.json().catch(() => null);
  const code = isRecord(body) ? body.code : null;
  switch (code) {
    case 'customer_file_not_found':
      return { kind: 'notFound' };
    case 'stale_version':
      return { kind: 'staleVersion' };
    case 'invalid_fields':
      return { kind: 'invalidFields' };
    default:
      return isText(code) && [403, 409].includes(response.status) ? { kind: 'refused', code } : null;
  }
}

export const decide = (
  id: string,
  input: DecisionInput,
  getAccessToken: GetAccessToken,
): Promise<ApiResult<CustomerFile, DecideFailure>> =>
  send({
    path: `${path}/${id}/decisions`,
    write: { method: 'POST', body: input },
    getAccessToken,
    parse: parseCustomerFile,
    readFailure: readDecideFailure,
  });
