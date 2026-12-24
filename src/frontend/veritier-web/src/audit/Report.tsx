import { useState } from 'react';
import { Link } from 'react-router';
import type { AuditFailure, AuditGroup, AuditHead, AuditReport } from '../api/audit.ts';
import { Time } from '../components/Time.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';
import { labelFor } from '../customerFiles/labels.ts';
import { linkTo } from './links.ts';

const count = (number: number, one: string, many = `${one}s`) => `${number.toString()} ${number === 1 ? one : many}`;

/** The result in one sentence, and what became of the kept head. */
export function ReportSummary({ report: { failureCount, failures, groups } }: { report: AuditReport }) {
  const kept = groups.find(({ group }) => group === 'Head');
  const code = failures.find(({ group }) => group === 'Head')?.code;
  return (
    <Message tone={failureCount > 0 ? 'danger' : 'info'}>
      <p className="font-semibold">
        {failureCount === 0 ? 'Everything matches.' : `The check found ${count(failureCount, 'problem')}.`}
      </p>
      {kept && (
        <p>
          {kept.failures === 0
            ? 'The kept head still matches.'
            : `The kept head does not match. ${code ? labelFor('auditFailure', code) : ''}`}
        </p>
      )}
    </Message>
  );
}

export function Report({ report }: { report: AuditReport }) {
  const { ranAt, counts, groups, failureCount, failures, head } = report;
  return (
    <>
      <p>
        Checked <Time value={ranAt} />: {count(counts.entries, 'entry', 'entries')}, {count(counts.files, 'file')},{' '}
        {count(counts.assessments, 'assessment')}, {count(counts.cases, 'case')} and{' '}
        {count(counts.decisions, 'decision')}.
      </p>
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
      {head && <Head key={head.hash} head={head} />}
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

/** What these are about is not there, so a link would lead to nothing. */
const gone = new Set(['file_missing', 'case_deleted', 'list_missing']);

function Failure({ failure: { group, code, sequence, subject, subjectId } }: { failure: AuditFailure }) {
  const link = gone.has(code) ? null : linkTo(subject, subjectId);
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
      <h3 className="font-semibold">Head of the trail</h3>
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
