import type { ReviewCaseHit } from '../api/cases.ts';
import { labelFor } from '../customerFiles/labels.ts';

/** What a hit is, with the reason of a false positive. Nothing while the case is not finished. */
export function Finding({ hit }: { hit: ReviewCaseHit }) {
  return (
    hit.finding !== null && (
      <>
        <strong>{labelFor('hitFinding', hit.finding)}</strong>
        {hit.reason !== null && `, because of a ${labelFor('falsePositiveReason', hit.reason).toLowerCase()}`}.
      </>
    )
  );
}
