import { Link } from 'react-router';
import type { ReviewCaseListItem } from '../api/cases.ts';
import type { ApiFailure } from '../api/client.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { labelFor } from '../customerFiles/labels.ts';

interface CaseOfFileProps {
  /** Null while loading. Without an item the file has no case. */
  result: { kind: 'ok'; item: ReviewCaseListItem | null } | ApiFailure | null;
  onRetry: () => void;
}

/** The state of the review of a submitted file. The file has its own state. */
export function CaseOfFile({ result, onRetry }: CaseOfFileProps) {
  return (
    <section className="space-y-2">
      <h2>Review case</h2>
      <LoadStatus
        result={result}
        loading="Loading the case…"
        error="The case of this file could not be loaded."
        onRetry={onRetry}
      />
      {result?.kind === 'ok' && result.item === null && <p>This file has no case.</p>}
      {result?.kind === 'ok' && result.item !== null && (
        <p>
          <strong>{labelFor('reviewCaseStatus', result.item.status)}.</strong>{' '}
          <Link to={`/cases/${result.item.id}`}>Open the case page</Link>
        </p>
      )}
    </section>
  );
}
