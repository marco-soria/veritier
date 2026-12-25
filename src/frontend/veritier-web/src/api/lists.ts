import { isDate, isId, isOptional, isRecord, isWhole, send, type ApiResult, type GetAccessToken } from './client.ts';
import { isFieldError, type FieldError } from './customerFiles.ts';

export interface ListPage<T> {
  items: T[];
  /** The cursor of the next page; null on the last one. */
  next: string | null;
  /** How many match. Only on the first page. */
  total: number | null;
  /** The date of the next review. Only of the list of reviews, on the first page and when none is due. */
  nextDueOn?: string | null;
}

export interface Criteria {
  /** The start of each word of a name. It is personal, so it goes in a body and never in an address (ADR-0019). */
  text?: string | undefined;
  /** Codes of closed lists, and the order. A missing or empty one does not filter. */
  filters?: Record<string, string | undefined>;
}

export interface InvalidCriteria {
  kind: 'invalidFields';
  errors: FieldError[];
}

export type ListResult<T> = ApiResult<ListPage<T>, InvalidCriteria>;

/** Pass the cursor of the last page for the one after it, with the same criteria. */
export type LoadList<T> = (
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
  criteria?: Criteria,
  after?: string,
) => Promise<ListResult<T>>;

export const listOf =
  <T>(
    path: string,
    isItem: (body: unknown) => body is T,
    isCursor: (value: unknown) => value is string = isId,
  ): LoadList<T> =>
  (getAccessToken, signal, { text, filters = {} } = {}, after) => {
    const chosen = Object.fromEntries(Object.entries({ ...filters, after }).filter(([, value]) => value)) as Record<
      string,
      string
    >;
    const query = new URLSearchParams(chosen).toString();
    return send<ListPage<T>, InvalidCriteria>({
      ...(text
        ? { path: `${path}/search`, write: { method: 'POST', body: { ...chosen, text } }, isQuestion: true }
        : { path: query ? `${path}?${query}` : path }),
      getAccessToken,
      signal,
      parse: (body) => parsePage(body, isItem, isCursor),
      readFailure: readInvalid,
    });
  };

function parsePage<T>(
  body: unknown,
  isItem: (body: unknown) => body is T,
  isCursor: (value: unknown) => value is string,
): ListPage<T> | null {
  if (!isRecord(body)) {
    return null;
  }

  const { items, next, total, nextDueOn } = body;
  return Array.isArray(items) &&
    items.every(isItem) &&
    (next === null || isCursor(next)) &&
    isOptional(total, isWhole) &&
    (nextDueOn === undefined || isOptional(nextDueOn, isDate))
    ? {
        items,
        next,
        total: total as number | null,
        ...(nextDueOn !== undefined && { nextDueOn: nextDueOn as string | null }),
      }
    : null;
}

async function readInvalid(response: Response): Promise<InvalidCriteria | null> {
  if (response.status !== 400) {
    return null;
  }

  const body: unknown = await response.json();
  return isRecord(body) &&
    body.code === 'invalid_fields' &&
    Array.isArray(body.errors) &&
    body.errors.every(isFieldError)
    ? { kind: 'invalidFields', errors: body.errors.map(({ field, code }) => ({ field, code })) }
    : null;
}
