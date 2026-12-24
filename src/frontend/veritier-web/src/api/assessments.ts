import {
  isId,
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

export interface Contribution {
  factor: string;
  value: string;
  /** The fields that caused a country risk. */
  causes: string[];
  points: number;
}

export interface Hit {
  reference: string;
  kind: string;
  name: string;
  isMainName: boolean;
  sameDateOfBirth: boolean;
  sameNationality: boolean;
  score: number;
  strength: string;
}

export interface Assessment {
  policyVersion: number;
  tier: string;
  points: number;
  assessedAt: string;
  contributions: Contribution[];
  rules: string[];
  run: { listId: string; listNumber: number; ruleVersion: number; threshold: number; hits: Hit[] };
}

export interface RiskPolicy {
  version: number;
  factors: { factor: string; values: { value: string; points: number }[] }[];
  tiers: { tier: string; fromPoints: number; reviewEveryMonths: number }[];
  rules: { rule: string; lowestTier: string }[];
  /** The ones that are not standard. */
  countries: { code: string; risk: string }[];
}

const isBoolean = (value: unknown): value is boolean => typeof value === 'boolean';

/** An array whose items are records that pass the check. */
const isListOf = (value: unknown, check: (item: Record<string, unknown>) => boolean): boolean =>
  Array.isArray(value) && value.every((item) => isRecord(item) && check(item));

export const isHit = (hit: Record<string, unknown>) =>
  isText(hit.reference) &&
  isText(hit.kind) &&
  isText(hit.name) &&
  isBoolean(hit.isMainName) &&
  isBoolean(hit.sameDateOfBirth) &&
  isBoolean(hit.sameNationality) &&
  typeof hit.score === 'number' &&
  isText(hit.strength);

const isAssessment = (body: unknown): body is Assessment =>
  isRecord(body) &&
  isWhole(body.policyVersion) &&
  isText(body.tier) &&
  isWhole(body.points) &&
  isTime(body.assessedAt) &&
  isListOf(
    body.contributions,
    (item) => isText(item.factor) && isText(item.value) && isTexts(item.causes) && isWhole(item.points),
  ) &&
  isTexts(body.rules) &&
  isRecord(body.run) &&
  isId(body.run.listId) &&
  isWhole(body.run.listNumber) &&
  isWhole(body.run.ruleVersion) &&
  typeof body.run.threshold === 'number' &&
  isListOf(body.run.hits, isHit);

const isRiskPolicy = (body: unknown): body is RiskPolicy =>
  isRecord(body) &&
  isWhole(body.version) &&
  isListOf(
    body.factors,
    ({ factor, values }) => isText(factor) && isListOf(values, (item) => isText(item.value) && isWhole(item.points)),
  ) &&
  isListOf(body.tiers, (item) => isText(item.tier) && isWhole(item.fromPoints) && isWhole(item.reviewEveryMonths)) &&
  isListOf(body.rules, (item) => isText(item.rule) && isText(item.lowestTier)) &&
  isListOf(body.countries, (item) => isText(item.code) && isText(item.risk));

/** Why a submitted file has its tier. A draft has none. */
export const getAssessment = (
  fileId: string,
  getAccessToken: GetAccessToken,
  signal?: AbortSignal,
): Promise<ApiResult<Assessment, NotFound>> =>
  send<Assessment, NotFound>({
    path: `/api/v1/customer-files/${encodeURIComponent(fileId)}/assessment`,
    getAccessToken,
    signal,
    parse: (body) => (isAssessment(body) ? body : null),
    readFailure: (response) => Promise.resolve(response.status === 404 ? { kind: 'notFound' } : null),
  });

export const getRiskPolicy = (getAccessToken: GetAccessToken, signal?: AbortSignal): Promise<ApiResult<RiskPolicy>> =>
  send({
    path: '/api/v1/risk-policy',
    getAccessToken,
    signal,
    parse: (body) => (isRiskPolicy(body) ? body : null),
  });
