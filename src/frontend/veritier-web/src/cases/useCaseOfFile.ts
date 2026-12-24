import { useCallback, useState } from 'react';
import { getCase, getCaseOfFile, type ReviewCaseHit, type ReviewCaseListItem } from '../api/cases.ts';
import type { ApiFailure, GetAccessToken } from '../api/client.ts';
import type { CustomerFile } from '../api/customerFiles.ts';
import { useLoad } from '../api/useLoad.ts';

export interface CaseFacts {
  kind: 'ok';
  /** Null when the file has no case. */
  item: ReviewCaseListItem | null;
  /** Of the finished case of a file that waited for a decision when the page opened. Null when there is none. */
  hits: { kind: 'ok'; value: ReviewCaseHit[] | null } | ApiFailure;
}

const noHits = { kind: 'ok', value: null } as const;

/** Later work cannot change these, so the hits are complete. */
const finished = ['Dismissed', 'Escalated'];

/**
 * The newest case of a file, asked for once for the whole page. A decision changes neither the case nor its hits, so they stay
 * after one: give the component another key when the file has another case.
 */
export function useCaseOfFile({ id, status: currentStatus }: CustomerFile) {
  const [status] = useState(currentStatus);
  const load = useCallback(
    async (getAccessToken: GetAccessToken, signal: AbortSignal): Promise<CaseFacts | ApiFailure> => {
      if (status === 'Draft') {
        return { kind: 'ok', item: null, hits: noHits };
      }

      const found = await getCaseOfFile(id, getAccessToken, signal);
      if (found.kind !== 'ok') {
        return found.kind === 'notFound' ? { kind: 'ok', item: null, hits: noHits } : found;
      }

      const item = found.value;
      return {
        kind: 'ok',
        item,
        hits:
          status === 'Submitted' && finished.includes(item.status)
            ? await loadHits(item.id, getAccessToken, signal)
            : noHits,
      };
    },
    [id, status],
  );
  const [result, reload] = useLoad(load);
  return [result, reload] as const;
}

async function loadHits(caseId: string, getAccessToken: GetAccessToken, signal: AbortSignal) {
  const reviewCase = await getCase(caseId, getAccessToken, signal);
  if (reviewCase.kind === 'ok') {
    return { kind: 'ok' as const, value: reviewCase.value.hits };
  }
  return reviewCase.kind === 'notFound' ? { kind: 'error' as const } : reviewCase;
}
