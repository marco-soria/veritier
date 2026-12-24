import { useState } from 'react';
import { Link } from 'react-router';
import type { AuditFailure, AuditGroup, AuditHead, AuditReport } from '../api/audit.ts';
import { Time } from '../components/Time.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';
import { labelFor } from '../customerFiles/labels.ts';
import { linkTo } from './links.ts';

const count = (number: number, one: string, many = `${one}s`) => `${number.toString()} ${number === 1 ? one : many}`;

const rowsNotChecked = ({ groups }: AuditReport) => groups.reduce((sum, { notChecked }) => sum + notChecked, 0);

/** The api reports a problem whenever it could not check a row. The page does not count on it. */
const isClean = (report: AuditReport) => report.failureCount === 0 && rowsNotChecked(report) === 0;

/** The result in one sentence, and what became of the kept head. */
export function ReportSummary({ report }: { report: AuditReport }) {
  const kept = report.groups.find(({ group }) => group === 'Head');
  return (
    <Message tone={isClean(report) ? 'info' : 'danger'}>
      <p className="font-semibold">{resultInWords(report)}</p>
      {kept && <p>{keptHeadInWords(kept, report.failures)}</p>}
    </Message>
  );
}

function resultInWords(report: AuditReport): string {
  if (isClean(report)) {
    return 'Everything matches.';
  }

  return report.failureCount > 0
    ? `The check found ${count(report.failureCount, 'problem')}.`
    : `The check is not complete: ${count(rowsNotChecked(report), 'row')} could not be checked.`;
}

function keptHeadInWords({ failures, notChecked }: AuditGroup, details: AuditFailure[]): string {
  if (failures > 0) {
    const code = details.find(({ group }) => group === 'Head')?.code;
    return `The kept head does not match. ${code ? labelFor('auditFailure', code) : ''}`;
  }

  return notChecked > 0
    ? 'The kept head could not be compared: its entry cannot be read.'
    : 'The kept head still matches.';
}

export function Report({ report }: { report: AuditReport }) {
  const { ranAt, counts, groups, failureCount, failures, head } = report;
  return (
    <>
      <p>
        Checked <Time value={ranAt} />: {count(counts.entries, 'entry', 'entries')}, {count(counts.files, 'file')},{' '}
        {count(counts.assessments, 'assessment')}, {count(counts.cases, 'case')}, {count(counts.decisions, 'decision')},{' '}
        {count(counts.reviews, 'review')},{' '}
        {count(counts.comparisons, 'comparison with a new list', 'comparisons with a new list')} and{' '}
        {count(counts.closures, 'ended relationship')}.
      </p>
      {counts.erasures > 0 && (
        <p>
          {count(counts.erasures, 'file')} {counts.erasures === 1 ? 'was' : 'were'} erased. The entries from before are
          there, but what they say about the data cannot be compared any more, because the data is gone.
        </p>
      )}
      <h3 className="font-semibold">Result by group</h3>
      <dl className="divide-y divide-line border-y border-line">
        {groups.map((group) => (
          <div key={group.group} className="gap-4 py-2 sm:grid sm:grid-cols-[1fr_2fr]">
            <dt className="text-ink-muted">{labelFor('auditCheckGroup', group.group)}</dt>
            <dd>{groupInWords(group)}</dd>
          </div>
        ))}
      </dl>
      {failures.length > 0 && (
        <>
          <h3 className="font-semibold">Problems</h3>
          {failures.length < failureCount && (
            <p>
              The first {failures.length} of {failureCount} problems.
            </p>
          )}
          <ul className="divide-y divide-line border-y border-line">
            {failures.map((failure, index) => (
              <Failure key={index} failure={failure} />
            ))}
          </ul>
        </>
      )}
      {head && (
        <>
          <h3 className="font-semibold">Head of the trail</h3>
          {isClean(report) ? (
            <Head key={head.hash} head={head} />
          ) : (
            <p>
              A head is worth keeping only when everything matches. This one is not offered, because it would confirm a
              trail that already has a problem.
            </p>
          )}
        </>
      )}
    </>
  );
}

function groupInWords({ failures, notChecked }: AuditGroup): string {
  const parts = [
    failures > 0 && count(failures, 'problem'),
    notChecked > 0 &&
      `${count(notChecked, 'row')} could not be checked, because something they need is missing or cannot be read`,
  ].filter((text) => text !== false);
  return parts.length === 0 ? 'No problems.' : `${parts.join('. ')}.`;
}

/** What these are about is not there, or its page may not be able to open it. */
const withoutPage = new Set(['file_missing', 'case_deleted', 'list_missing', 'unreadable_value']);

function Failure({ failure: { group, code, sequence, subject, subjectId } }: { failure: AuditFailure }) {
  const link = withoutPage.has(code) ? null : linkTo(subject, subjectId);
  return (
    <li className="space-y-1 py-3">
      <p>
        <strong>{labelFor('auditCheckGroup', group)}</strong>
        {sequence !== null && `, entry ${sequence.toString()}`}
      </p>
      <p>{labelFor('auditFailure', code)}</p>
      {link ? (
        <p>
          <Link to={link.to}>{link.text}</Link>
        </p>
      ) : (
        subjectId !== null && <p className="break-all text-ink-muted">Id {subjectId}</p>
      )}
    </li>
  );
}

function Head({ head }: { head: AuditHead }) {
  const text = `${head.sequence.toString()} ${head.hash}`;
  const [copied, setCopied] = useState<boolean | null>(null);
  const copy = () => {
    // The browser can refuse, and without https there is no clipboard.
    void Promise.resolve()
      .then(() => navigator.clipboard.writeText(text))
      .then(
        () => {
          setCopied(true);
        },
        () => {
          setCopied(false);
        },
      );
  };

  return (
    <>
      <p>
        The number and the hash of the last entry. Keep it outside VeriTier, with its date. A later check can then show
        that nothing up to this entry was removed or changed.
      </p>
      <p>
        <code className="break-all">{text}</code>
      </p>
      <Button variant="secondary" onClick={copy}>
        Copy the head
      </Button>
      <p role="status">
        {copied === true && 'The head was copied.'}
        {copied === false && 'The browser did not copy it. Select the text and copy it.'}
      </p>
    </>
  );
}
