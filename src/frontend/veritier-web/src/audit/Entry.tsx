import { Link } from 'react-router';
import type { AuditEntry } from '../api/audit.ts';
import { Time } from '../components/Time.tsx';
import { labelFor } from '../customerFiles/labels.ts';
import { linkTo } from './links.ts';

interface EntryProps {
  entry: AuditEntry;
  /** In the whole trail: the place of the entry, and what it is about. */
  isFull?: boolean;
  /** False for an erased file: the pages of its cases are gone. */
  hasCases?: boolean;
}

export function Entry({ entry, isFull = false, hasCases = true }: EntryProps) {
  const { sequence, time, action, listVersion, policyVersion, subject, subjectId, hash } = entry;
  const status = newStatus(entry);
  // The page of the file is already open.
  const hasPage = isFull || (subject !== 'CustomerFile' && (hasCases || subject !== 'ReviewCase'));
  const link = hasPage ? linkTo(subject, subjectId) : null;
  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[3fr_2fr]">
      <span className="min-w-0">
        {isFull && <span className="text-ink-muted">Entry {sequence}: </span>}
        <strong>{action === null ? 'Unknown action' : labelFor('auditAction', action)}</strong> {author(entry)}
      </span>
      <span className="text-ink-muted">
        <Time value={time} />
      </span>
      {action === null && <span className="sm:col-span-2">This entry was changed, or written by a newer release.</span>}
      {status && <span className="sm:col-span-2">New status: {status}</span>}
      {(listVersion !== null || policyVersion !== null) && (
        <span className="sm:col-span-2">
          {[
            listVersion !== null && `Screening list version ${listVersion.toString()}`,
            policyVersion !== null && `Risk policy version ${policyVersion.toString()}`,
          ]
            .filter((text) => text !== false)
            .join('. ')}
        </span>
      )}
      {link && (
        <span>
          <Link to={link.to}>{link.text}</Link>
        </span>
      )}
      {hash !== null && (
        <details className="min-w-0 sm:col-span-2">
          <summary className="cursor-pointer text-ink-muted">Hash of entry {sequence}</summary>
          <code className="break-all">{hash}</code>
        </details>
      )}
    </li>
  );
}

const people = new Map([
  ['You', 'you'],
  ['System', 'the system'],
]);

const author = ({ by, roles }: AuditEntry) =>
  `by ${people.get(by) ?? 'somebody else'}${roles.length > 0 ? ` (${roles.join(', ')})` : ''}`;

/** Null when the entry left it as it was, and for a list, which has no states. */
function newStatus({ subject, stateBefore, stateAfter }: AuditEntry): string | null {
  if (stateAfter === null || stateAfter === stateBefore) {
    return null;
  }

  switch (subject) {
    case 'CustomerFile':
      return labelFor('status', stateAfter);
    case 'ReviewCase':
      return labelFor('reviewCaseStatus', stateAfter);
    default:
      return null;
  }
}
