import { SignInRequiredError } from '../auth/AuthSession.ts';

export type ApiFailure =
  | { kind: 'signInAgain' }
  | { kind: 'notAllowed' }
  | { kind: 'tooManyRequests'; retryAfterSeconds: number | null }
  | { kind: 'error' };

export type ApiResult<T> = { kind: 'ok'; value: T } | ApiFailure;

export interface MyAccess {
  roles: string[];
  isGuest: boolean;
}

type GetAccessToken = () => Promise<string>;

/** Every failure becomes one of four outcomes. The response's own error text is never read. */
async function get<T>(
  path: string,
  getAccessToken: GetAccessToken,
  parse: (body: unknown) => T | null,
): Promise<ApiResult<T>> {
  try {
    const token = await getAccessToken();
    const response = await fetch(path, { headers: { Accept: 'application/json', Authorization: `Bearer ${token}` } });
    if (!response.ok) {
      return failureFor(response);
    }

    const value = parse(await response.json());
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

function parseMyAccess(body: unknown): MyAccess | null {
  if (typeof body !== 'object' || !body || !('roles' in body) || !('isGuest' in body)) {
    return null;
  }

  const { roles, isGuest } = body;
  return Array.isArray(roles) &&
    roles.every((role): role is string => typeof role === 'string') &&
    typeof isGuest === 'boolean'
    ? { roles, isGuest }
    : null;
}

export const getMyAccess = (getAccessToken: GetAccessToken) => get('/api/v1/me', getAccessToken, parseMyAccess);
