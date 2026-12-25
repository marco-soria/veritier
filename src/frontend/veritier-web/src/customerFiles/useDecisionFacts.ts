import { useCallback } from 'react';
import type { ReviewCaseHit } from '../api/cases.ts';
import type { ApiFailure, GetAccessToken } from '../api/client.ts';
import type { CustomerFile } from '../api/customerFiles.ts';
import { getDecisionOptions, listDecisions, type DecisionOption, type PastDecision } from '../api/decisions.ts';
import { useLoad } from '../api/useLoad.ts';
import type { CaseFacts } from '../cases/useCaseOfFile.ts';

interface Decisions {
  kind: 'ok';
  options: DecisionOption[];
  /** Newest first. */
  decisions: PastDecision[];
}

export interface DecisionFacts extends Decisions {
  /** Of the finished case of a file that waits for a decision. Null when there is none. */
  hits: ReviewCaseHit[] | null;
}

type Loaded<T> = readonly [result: T | ApiFailure | null, reload: () => void];

/** Everything that a decision needs, or a failure: nobody decides without seeing the findings. A draft has nothing yet. */
export function useDecisionFacts(
  { id, status, version }: CustomerFile,
  [reviewCase, reloadCase]: Loaded<CaseFacts>,
): Loaded<DecisionFacts> {
  const load = useCallback(
    async (getAccessToken: GetAccessToken, signal: AbortSignal) => ({
      version,
      result: await loadDecisions(id, status, getAccessToken, signal),
    }),
    [id, status, version],
  );
  const [loaded, reload] = useLoad(load);
  // A decision makes another version: what was loaded for the one before is not shown under it.
  const result = loaded?.version === version ? loaded.result : null;
  const hits = status !== 'Submitted' ? noHits : reviewCase?.kind === 'ok' ? reviewCase.hits : reviewCase;

  // Both, or the options of now could stand beside a case of before.
  const retry = () => {
    reload();
    if (status === 'Submitted') {
      reloadCase();
    }
  };
  if (result?.kind !== 'ok') {
    return [result, retry];
  }
  if (hits?.kind !== 'ok') {
    return [hits, retry];
  }

  // Somebody finished the case while the page loaded: its findings are not here, so nobody decides yet.
  const isUnfinished = status === 'Submitted' && reviewCase?.kind === 'ok' && reviewCase.item && hits.value === null;
  return isUnfinished && result.options.some(({ refusal }) => refusal === null)
    ? [{ kind: 'error' }, retry]
    : [{ ...result, hits: hits.value }, retry];
}

const noHits = { kind: 'ok', value: null } as const;

async function loadDecisions(
  id: string,
  status: string,
  getAccessToken: GetAccessToken,
  signal: AbortSignal,
): Promise<Decisions | ApiFailure> {
  if (status === 'Draft') {
    return { kind: 'ok', options: [], decisions: [] };
  }

  const [options, decisions] = await Promise.all([
    getDecisionOptions(id, getAccessToken, signal),
    listDecisions(id, getAccessToken, signal),
  ]);
  for (const result of [options, decisions]) {
    if (result.kind !== 'ok') {
      return result.kind === 'notFound' ? { kind: 'error' } : result;
    }
  }

  return options.kind === 'ok' && decisions.kind === 'ok'
    ? { kind: 'ok', options: options.value, decisions: decisions.value }
    : { kind: 'error' };
}
