import { useCallback } from 'react';
import { getCase, getCaseOfFile, type ReviewCaseHit } from '../api/cases.ts';
import type { ApiFailure, GetAccessToken } from '../api/client.ts';
import type { CustomerFile } from '../api/customerFiles.ts';
import { getDecisionOptions, listDecisions, type DecisionOption, type PastDecision } from '../api/decisions.ts';
import { useLoad } from '../api/useLoad.ts';

export interface DecisionFacts {
  kind: 'ok';
  options: DecisionOption[];
  /** Newest first. */
  decisions: PastDecision[];
  /** Of the finished case of a file that waits for a decision. Null when there is none. */
  hits: ReviewCaseHit[] | null;
}

/** Everything that a decision needs, or a failure: nobody decides without seeing the findings. A draft has nothing yet. */
export function useDecisionFacts({ id, status }: CustomerFile) {
  const load = useCallback(
    async (getAccessToken: GetAccessToken, signal: AbortSignal): Promise<DecisionFacts | ApiFailure> => {
      if (status === 'Draft') {
        return { kind: 'ok', options: [], decisions: [], hits: null };
      }

      const [options, decisions, hits] = await Promise.all([
        getDecisionOptions(id, getAccessToken, signal),
        listDecisions(id, getAccessToken, signal),
        status === 'Submitted' ? loadHits(id, getAccessToken, signal) : null,
      ]);
      for (const result of [options, decisions, hits]) {
        if (result && result.kind !== 'ok') {
          return result.kind === 'notFound' ? { kind: 'error' } : result;
        }
      }

      return options.kind === 'ok' && decisions.kind === 'ok'
        ? {
            kind: 'ok',
            options: options.value,
            decisions: decisions.value,
            hits: hits?.kind === 'ok' ? hits.value : null,
          }
        : { kind: 'error' };
    },
    [id, status],
  );
  return useLoad(load);
}

async function loadHits(fileId: string, getAccessToken: GetAccessToken, signal: AbortSignal) {
  const found = await getCaseOfFile(fileId, getAccessToken, signal);
  if (found.kind === 'notFound') {
    return { kind: 'ok' as const, value: null };
  }
  if (found.kind !== 'ok') {
    return found;
  }

  const reviewCase = await getCase(found.value.id, getAccessToken, signal);
  return reviewCase.kind === 'ok'
    ? { kind: 'ok' as const, value: reviewCase.value.finishedAt === null ? null : reviewCase.value.hits }
    : reviewCase;
}
