import { useCallback } from 'react';
import { Link } from 'react-router';
import { getCaseOfFile } from '../api/cases.ts';
import type { GetAccessToken } from '../api/client.ts';
import { useLoad } from '../api/useLoad.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { labelFor } from '../customerFiles/labels.ts';

/** The state of the review of a submitted file. The file itself stays "Submitted". */
export function CaseOfFile({ fileId }: { fileId: string }) {
  const load = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal) => getCaseOfFile(fileId, getAccessToken, signal),
    [fileId],
  );
  const [result, reload] = useLoad(load);

  return (
    <section className="space-y-2">
      <h2>Review case</h2>
      <LoadStatus
        result={result}
        loading="Loading the case…"
        error="The case of this file could not be loaded."
        onRetry={reload}
      />
      {result?.kind === 'notFound' && <p>This file has no case.</p>}
      {result?.kind === 'ok' && (
        <p>
          <strong>{labelFor('reviewCaseStatus', result.value.status)}.</strong>{' '}
          <Link to={`/cases/${result.value.id}`}>Open the case page</Link>
        </p>
      )}
    </section>
  );
}
