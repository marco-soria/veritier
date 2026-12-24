import {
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

export interface AuditEntry {
  sequence: number;
  time: string;
  /** You, SomebodyElse or System. */
  by: string;
  /** The ones that the person had then. */
  roles: string[];
  /** Null when the api does not know it. The same goes for the states and the subject. */
  action: string | null;
  stateBefore: string | null;
  stateAfter: string | null;
  listVersion: number | null;
  policyVersion: number | null;
  /** Only in the whole trail. */
  hash: string | null;
  subject: string | null;
  subjectId: string;
}

export interface AuditEntryPage {
  items: AuditEntry[];
  /** The cursor of the next page; null on the last one. */
  next: string | null;
}

export interface AuditGroup {
  group: string;
  failures: number;
  notChecked: number;
}

export interface AuditFailure {
  group: string;
  code: string;
  sequence: number | null;
  subject: string | null;
  subjectId: string | null;
}

export interface AuditHead {
  sequence: number;
  hash: string;
}

export interface AuditReport {
  ranAt: string;
  counts: {
    entries: number;
    files: number;
    assessments: number;
    cases: number;
    decisions: number;
    reviews: number;
    comparisons: number;
    closures: number;
    erasures: number;
  };
  groups: AuditGroup[];
  failureCount: number;
  /** The first ones. The rest is only counted. */
  failures: AuditFailure[];
  /** Null while the trail is empty. */
  head: AuditHead | null;
}

const isHash = (value: unknown) => isText(value) && /^[0-9a-f]{64}$/.test(value);

const isEntry = (body: unknown): body is AuditEntry =>
  isRecord(body) &&
  isWhole(body.sequence) &&
  isTime(body.time) &&
  isText(body.by) &&
  isTexts(body.roles) &&
  isOptional(body.action, isText) &&
  isOptional(body.stateBefore, isText) &&
  isOptional(body.stateAfter, isText) &&
  isOptional(body.listVersion, isWhole) &&
  isOptional(body.policyVersion, isWhole) &&
  isOptional(body.hash, isHash) &&
  isOptional(body.subject, isText) &&
  isId(body.subjectId);

function parsePage(body: unknown): AuditEntryPage | null {
  if (!isRecord(body)) {
    return null;
  }

  const { items, next } = body;
  return Array.isArray(items) && items.every(isEntry) && (next === null || isWhole(next))
    ? { items, next: next === null ? null : next.toString() }
    : null;
}

const isCounts = (body: unknown): body is AuditReport['counts'] =>
  isRecord(body) &&
  [
    body.entries,
    body.files,
    body.assessments,
    body.cases,
    body.decisions,
    body.reviews,
    body.comparisons,
    body.closures,
    body.erasures,
  ].every((count) => isWhole(count));

const isGroup = (body: unknown): body is AuditGroup =>
  isRecord(body) && isText(body.group) && isWhole(body.failures) && isWhole(body.notChecked);

const isFailure = (body: unknown): body is AuditFailure =>
  isRecord(body) &&
  isText(body.group) &&
  isText(body.code) &&
  isOptional(body.sequence, isWhole) &&
  isOptional(body.subject, isText) &&
  isOptional(body.subjectId, isId);

const isHead = (body: unknown): body is AuditHead => isRecord(body) && isWhole(body.sequence) && isHash(body.hash);

const isReport = (body: unknown): body is AuditReport & Record<string, unknown> =>
  isRecord(body) &&
  isTime(body.ranAt) &&
  isCounts(body.counts) &&
  Array.isArray(body.groups) &&
  body.groups.every(isGroup) &&
  isWhole(body.failureCount) &&
  Array.isArray(body.failures) &&
  body.failures.every(isFailure) &&
  isOptional(body.head, isHead);

const pageOf = (path: string, after?: string) =>
  after ? `${path}?${new URLSearchParams({ after }).toString()}` : path;

/** The history of a file and of its cases, the oldest entry first. */
export const listTimeline = (fileId: string, getAccessToken: GetAccessToken, signal?: AbortSignal, after?: string) =>
  send<AuditEntryPage, NotFound>({
    path: pageOf(`/api/v1/customer-files/${encodeURIComponent(fileId)}/timeline`, after),
    getAccessToken,
    signal,
    parse: parsePage,
    readFailure: (response) => Promise.resolve(response.status === 404 ? { kind: 'notFound' } : null),
  });

/** The whole trail, the newest entry first. */
export const listAuditEntries = (getAccessToken: GetAccessToken, signal?: AbortSignal, after?: string) =>
  send({ path: pageOf('/api/v1/audit/entries', after), getAccessToken, signal, parse: parsePage });

export type CheckFailure = { kind: 'alreadyRunning' } | { kind: 'invalidHead' };

async function readCheckFailure(response: Response): Promise<CheckFailure | null> {
  if (response.status !== 400 && response.status !== 409) {
    return null;
  }

  const body: unknown = await response.json().catch(() => null);
  switch (isRecord(body) ? body.code : null) {
    case 'check_running':
      return { kind: 'alreadyRunning' };
    case 'invalid_fields':
    case 'malformed_request':
      return { kind: 'invalidHead' };
    default:
      return null;
  }
}

/** The kept head as it was copied: the number, a space and the hash. The api says whether it is one. */
export function checkAuditTrail(
  keptHead: string | null,
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<AuditReport, CheckFailure>> {
  const [sequence = '', ...hash] = (keptHead ?? '').trim().split(/\s+/);
  return send({
    path: '/api/v1/audit/check',
    write: { method: 'POST', body: keptHead === null ? {} : { sequence, hash: hash.join(' ') } },
    getAccessToken,
    signal,
    parse: (body) => (isReport(body) ? body : null),
    readFailure: readCheckFailure,
  });
}
