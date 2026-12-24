import { useCallback } from 'react';
import type { ApiFailure, GetAccessToken } from '../api/client.ts';
import type { CustomerFile } from '../api/customerFiles.ts';
import { getReviewOptions, type ReviewOptions } from '../api/reviews.ts';
import { useLoad } from '../api/useLoad.ts';

type Result = { kind: 'ok'; value: ReviewOptions } | ApiFailure;

/** Asked for only when the file is approved or in review. Null while loading, and for any other file. */
export function useReviewOptions({ id, status, version }: CustomerFile): [Result | null, reload: () => void] {
  const isNeeded = status === 'Approved' || status === 'InReview';
  const load = useCallback(
    async (
      getAccessToken: GetAccessToken,
      signal: AbortSignal,
    ): Promise<{ version: number; result: Result } | null> => {
      if (!isNeeded) {
        return null;
      }

      const result = await getReviewOptions(id, getAccessToken, signal);
      return { version, result: result.kind === 'notFound' ? { kind: 'error' } : result };
    },
    [id, isNeeded, version],
  );
  const [loaded, reload] = useLoad(load);
  // The start of a review makes another version: what was loaded before is not shown under it.
  return [loaded?.version === version ? loaded.result : null, reload];
}
