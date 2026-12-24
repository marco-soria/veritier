import { SignInRequiredError, type AuthSession } from '../auth/AuthSession.ts';
import { askUntilAnswered } from './outage.ts';

export type ApiFailure =
  | { kind: 'signInAgain' }
  | { kind: 'notAllowed' }
  | { kind: 'tooManyRequests'; retryAfterSeconds: number | null }
  /** VeriTier cannot be reached now. Only a write ends with it, and it may have been saved. */
  | { kind: 'unavailable'; retryAfterSeconds: number | null }
  | { kind: 'error' };

export type ApiResult<T, F = never> = { kind: 'ok'; value: T } | ApiFailure | F;

export interface NotFound {
  kind: 'notFound';
}

export interface MyAccess {
  roles: string[];
  isGuest: boolean;
}

export type GetAccessToken = AuthSession['getAccessToken'];

interface ApiRequest<T, F> {
  path: string;
  getAccessToken: GetAccessToken;
  signal?: AbortSignal | undefined;
  /** Without it the request is a GET. */
  write?: { method: 'POST' | 'PUT'; body: object };
  /** A POST that only asks, as a search. Like a GET, it is repeated while VeriTier cannot be reached. */
  isQuestion?: boolean;
  /** Null when the shape is wrong. */
  parse: (body: unknown) => T | null;
  /** The outcomes that only this request has. Null for a failure that every request can have. */
  readFailure?: (response: Response) => Promise<F | null>;
}

const notInTheWay = new Set<string>([
  'ok',
  'signInAgain',
  'notAllowed',
  'tooManyRequests',
  'error',
  'notFound',
  'invalidFields',
]);

/** The writes that got no answer. */
const lost = new Set<string>();

/**
 * Every failure becomes one of the outcomes. The response's own error text is never read. A read waits until VeriTier can be reached.
 * A write is sent once (ADR-0026).
 */
export async function send<T, F extends { kind: string } = never>(request: ApiRequest<T, F>): Promise<ApiResult<T, F>> {
  const { write, isQuestion, path, signal } = request;
  if (!write || isQuestion) {
    return askUntilAnswered(() => sendOnce(request), signal);
  }

  const name = `${write.method} ${path}`;
  const answer = await sendOnce(request);
  if (answer.kind === 'unavailable') {
    lost.add(name);
    return answer;
  }
  // The api refuses a write that it did before, so the change that is in the way can be the one whose answer was lost.
  return lost.delete(name) && !notInTheWay.has(answer.kind) ? { ...(answer as F), mayBeYours: true } : answer;
}

export const mayBeYours = (failure: object) => 'mayBeYours' in failure;

async function sendOnce<T, F>(request: ApiRequest<T, F>): Promise<ApiResult<T, F>> {
  const { write } = request;
  try {
    // A save never leaves the page by itself: the form still holds what the user typed.
    const token = await (write ? request.getAccessToken({ redirect: false }) : request.getAccessToken());
    const response = await fetchOrNull(request.path, {
      headers: {
        Accept: 'application/json',
        Authorization: `Bearer ${token}`,
        ...(write && { 'Content-Type': 'application/json' }),
      },
      ...(write && { method: write.method, body: JSON.stringify(write.body) }),
      signal: request.signal ?? null,
    });
    if (
      !response ||
      [502, 503, 504].includes(response.status) ||
      (response.status === 404 && !(await isOurs(response)))
    ) {
      return { kind: 'unavailable', retryAfterSeconds: secondsToWait(response) };
    }
    if (!response.ok) {
      return (await request.readFailure?.(response)) ?? failureFor(response);
    }

    const value = request.parse(await response.json());
    return value === null ? { kind: 'error' } : { kind: 'ok', value };
  } catch (error) {
    return { kind: error instanceof SignInRequiredError ? 'signInAgain' : 'error' };
  }
}

/** Null without a connection. */
async function fetchOrNull(...request: Parameters<typeof fetch>): Promise<Response | null> {
  try {
    return await fetch(...request);
  } catch {
    return null;
  }
}

/** While the api is replaced, a proxy can answer that there is nothing here. The api always sends a problem with its trace id or a code. */
async function isOurs(response: Response): Promise<boolean> {
  const body: unknown = await response
    .clone()
    .json()
    .catch(() => null);
  return isRecord(body) && (isText(body.traceId) || isText(body.code));
}

function secondsToWait(response: Response | null): number | null {
  const seconds = Number(response?.headers.get('Retry-After'));
  return Number.isInteger(seconds) && seconds > 0 ? seconds : null;
}

function failureFor(response: Response): ApiFailure {
  switch (response.status) {
    case 401:
      return { kind: 'signInAgain' };
    case 403:
      return { kind: 'notAllowed' };
    case 429:
      return { kind: 'tooManyRequests', retryAfterSeconds: secondsToWait(response) };
    default:
      return { kind: 'error' };
  }
}

export const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === 'object' && value !== null;

export const isText = (value: unknown): value is string => typeof value === 'string';
export const isTexts = (value: unknown): value is string[] => Array.isArray(value) && value.every(isText);
export const isBoolean = (value: unknown): value is boolean => typeof value === 'boolean';
export const isOptional = (value: unknown, check: (value: unknown) => boolean) => value === null || check(value);
export const isWhole = (value: unknown): value is number => Number.isInteger(value);
// Ids become part of addresses, and dates are formatted: both must be what they claim to be.
export const isId = (value: unknown): value is string =>
  isText(value) && /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(value);
export const isTime = (value: unknown) => isText(value) && !Number.isNaN(Date.parse(value));
export const isDate = (value: unknown) => isTime(value) && /^\d{4}-\d\d-\d\d$/.test(String(value));

function parseMyAccess(body: unknown): MyAccess | null {
  if (!isRecord(body)) {
    return null;
  }

  const { roles, isGuest } = body;
  return Array.isArray(roles) &&
    roles.every((role): role is string => typeof role === 'string') &&
    typeof isGuest === 'boolean'
    ? { roles, isGuest }
    : null;
}

export const getMyAccess = (getAccessToken: GetAccessToken, signal?: AbortSignal) =>
  send({ path: '/api/v1/me', getAccessToken, signal, parse: parseMyAccess });
