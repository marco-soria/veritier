import { SignInRequiredError, type AuthSession } from '../auth/AuthSession.ts';

export type ApiFailure =
  | { kind: 'signInAgain' }
  | { kind: 'notAllowed' }
  | { kind: 'tooManyRequests'; retryAfterSeconds: number | null }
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
  /** Null when the shape is wrong. */
  parse: (body: unknown) => T | null;
  /** The outcomes that only this request has. Null for a failure that every request can have. */
  readFailure?: (response: Response) => Promise<F | null>;
}

/** Every failure becomes one of the outcomes. The response's own error text is never read. */
export async function send<T, F = never>(request: ApiRequest<T, F>): Promise<ApiResult<T, F>> {
  const { write } = request;
  try {
    // A save never leaves the page by itself: the form still holds what the user typed.
    const token = await (write ? request.getAccessToken({ redirect: false }) : request.getAccessToken());
    const response = await fetch(request.path, {
      headers: {
        Accept: 'application/json',
        Authorization: `Bearer ${token}`,
        ...(write && { 'Content-Type': 'application/json' }),
      },
      ...(write && { method: write.method, body: JSON.stringify(write.body) }),
      signal: request.signal ?? null,
    });
    if (!response.ok) {
      return (await request.readFailure?.(response)) ?? failureFor(response);
    }

    const value = request.parse(await response.json());
    return value === null ? { kind: 'error' } : { kind: 'ok', value };
  } catch (error) {
    return { kind: error instanceof SignInRequiredError ? 'signInAgain' : 'error' };
  }
}

function failureFor(response: Response): ApiFailure {
  switch (response.status) {
    case 401:
      return { kind: 'signInAgain' };
    case 403:
      return { kind: 'notAllowed' };
    case 429: {
      const seconds = Number(response.headers.get('Retry-After'));
      return { kind: 'tooManyRequests', retryAfterSeconds: Number.isInteger(seconds) && seconds > 0 ? seconds : null };
    }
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
