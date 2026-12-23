import {
  isDate,
  isId,
  isRecord,
  isText,
  isTime,
  send,
  type ApiResult,
  type GetAccessToken,
  type NotFound,
} from './client.ts';

const path = '/api/v1/screening-lists';

export interface ScreeningList {
  id: string;
  number: number;
  edition: string;
  /** A calendar date: yyyy-MM-dd. */
  editionDate: string;
  entryCount: number;
  threshold: number;
  publishedAt: string;
}

export interface ScreeningEntry {
  reference: string;
  kind: string;
  name: string;
  otherNames: string[];
  dateOfBirth: string | null;
  nationalities: string[];
}

export interface ScreeningEntryPage {
  list: ScreeningList;
  items: ScreeningEntry[];
  /** The cursor of the next page; null on the last one. */
  next: string | null;
}

export interface AvailableEdition {
  edition: string;
  date: string;
  entryCount: number;
  isPublished: boolean;
}

export type PublishFailure = { kind: 'alreadyPublished' } | { kind: 'editionChanged' };

const isTexts = (value: unknown): value is string[] => Array.isArray(value) && value.every(isText);
// It becomes part of an address.
const isReference = (value: unknown): value is string => isText(value) && /^[A-Z0-9-]{1,20}$/.test(value);

const isList = (body: unknown): body is ScreeningList =>
  isRecord(body) &&
  isId(body.id) &&
  Number.isInteger(body.number) &&
  isText(body.edition) &&
  isDate(body.editionDate) &&
  Number.isInteger(body.entryCount) &&
  typeof body.threshold === 'number' &&
  isTime(body.publishedAt);

const isEntry = (body: unknown): body is ScreeningEntry =>
  isRecord(body) &&
  isReference(body.reference) &&
  isText(body.kind) &&
  isText(body.name) &&
  isTexts(body.otherNames) &&
  (body.dateOfBirth === null || isDate(body.dateOfBirth)) &&
  isTexts(body.nationalities);

const isAvailable = (body: unknown): body is AvailableEdition =>
  isRecord(body) &&
  isText(body.edition) &&
  isDate(body.date) &&
  Number.isInteger(body.entryCount) &&
  typeof body.isPublished === 'boolean';

function parsePage(body: unknown): ScreeningEntryPage | null {
  if (!isRecord(body)) {
    return null;
  }

  const { list, items, next } = body;
  return isList(list) && Array.isArray(items) && items.every(isEntry) && (next === null || isReference(next))
    ? { list, items, next }
    : null;
}

/** Newest first: the first one is the active one. */
export const listScreeningLists = (
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<ScreeningList[]>> =>
  send({
    path,
    getAccessToken,
    signal,
    parse: (body) => (Array.isArray(body) && body.every(isList) ? body : null),
  });

export const listScreeningEntries = (
  id: string,
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
  after?: string,
): Promise<ApiResult<ScreeningEntryPage, NotFound>> =>
  send<ScreeningEntryPage, NotFound>({
    path: `${path}/${encodeURIComponent(id)}/entries${after ? `?after=${after}` : ''}`,
    getAccessToken,
    signal,
    parse: parsePage,
    // An address that is not an id has no code in its 404.
    readFailure: (response) => Promise.resolve(response.status === 404 ? { kind: 'notFound' } : null),
  });

/** For an Admin. */
export const getAvailableEdition = (
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<AvailableEdition>> =>
  send({
    path: `${path}/available`,
    getAccessToken,
    signal,
    parse: (body) => (isAvailable(body) ? body : null),
  });

async function readPublishFailure(response: Response): Promise<PublishFailure | null> {
  if (response.status !== 409) {
    return null;
  }

  const body: unknown = await response.json();
  switch (isRecord(body) && body.code) {
    case 'edition_already_published':
      return { kind: 'alreadyPublished' };
    case 'edition_changed':
      return { kind: 'editionChanged' };
    default:
      return null;
  }
}

/** The edition is the one that the user saw. */
export const publishScreeningList = (
  edition: string,
  getAccessToken: GetAccessToken,
): Promise<ApiResult<ScreeningList, PublishFailure>> =>
  send({
    path,
    write: { method: 'POST', body: { edition } },
    getAccessToken,
    parse: (body) => (isList(body) ? body : null),
    readFailure: readPublishFailure,
  });
