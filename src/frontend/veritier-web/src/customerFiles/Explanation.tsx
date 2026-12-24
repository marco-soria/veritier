import { useCallback } from 'react';
import { Link } from 'react-router';
import { getAssessment, type Assessment, type Contribution, type Hit } from '../api/assessments.ts';
import type { GetAccessToken } from '../api/client.ts';
import { useLoad } from '../api/useLoad.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Time } from '../components/Time.tsx';
import { Table } from '../components/ui/Table.tsx';
import { labelFor, valueLabel } from './labels.ts';

interface ExplanationProps {
  fileId: string;
  /** False on a page that shows the hits itself. */
  hasHits?: boolean;
}

/** Why a submitted file has its tier: the rules, every point and every hit. */
export function Explanation({ fileId, hasHits = true }: ExplanationProps) {
  const load = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal) => getAssessment(fileId, getAccessToken, signal),
    [fileId],
  );
  const [result, reload] = useLoad(load);

  return (
    <>
      <LoadStatus
        result={result?.kind === 'notFound' ? { kind: 'error' } : result}
        loading="Loading the explanation…"
        error="The explanation of the tier could not be loaded."
        onRetry={reload}
      />
      {result?.kind === 'ok' && <Reasons assessment={result.value} hasHits={hasHits} />}
    </>
  );
}

function Reasons({ assessment, hasHits }: { assessment: Assessment; hasHits: boolean }) {
  const { contributions, points, rules, run, policyVersion, assessedAt } = assessment;
  return (
    <>
      {rules.length > 0 ? (
        <>
          <p>Whatever the points, the tier cannot be lower because:</p>
          <ul className="list-disc space-y-1 pl-6">
            {rules.map((rule) => (
              <li key={rule}>{labelFor('tierRule', rule)}</li>
            ))}
          </ul>
        </>
      ) : (
        <p>Only the points decided the tier. No rule raised it.</p>
      )}
      <Table
        caption="Points by factor"
        head={['Factor', 'Value', 'Points']}
        rows={contributions.map((item) => ({
          key: item.factor,
          cells: [labelFor('riskFactor', item.factor), <Value key="value" item={item} />, item.points],
        }))}
        foot={['Total', '', points]}
      />
      <p className="text-ink-muted">
        Assessed <Time value={assessedAt} /> with <Link to="/risk-policy">risk policy version {policyVersion}</Link>.
        Its numbers are demo values.
      </p>
      <h2>Screening</h2>
      <p>
        Compared with <Link to={`/screening-lists/${run.listId}`}>screening list version {run.listNumber}</Link>. A name
        that scores {run.threshold.toFixed(4)} or more is a hit (matching rule {run.ruleVersion}).
      </p>
      {hasHits && run.hits.length === 0 && <p>No hits. No name on the list is close enough.</p>}
      {hasHits && run.hits.length > 0 && (
        <ul className="divide-y divide-line border-y border-line">
          {run.hits.map((hit) => (
            <HitRow key={hit.reference} hit={hit} />
          ))}
        </ul>
      )}
    </>
  );
}

function Value({ item }: { item: Contribution }) {
  return (
    <>
      {valueLabel(item.factor, item.value)}
      {item.causes.length > 0 && (
        <span className="block text-ink-muted">
          Because of: {item.causes.map((cause) => labelFor('countryField', cause)).join(', ')}
        </span>
      )}
    </>
  );
}

interface HitRowProps {
  hit: Hit;
  /** What is new about it, when that is the question. */
  novelty?: string;
}

export function HitRow({ hit, novelty }: HitRowProps) {
  const corroboration = [
    hit.sameDateOfBirth && 'the same date of birth',
    hit.sameNationality && 'the same nationality',
  ].filter((text) => text !== false);

  return (
    <li className="grid gap-x-4 gap-y-1 py-3 sm:grid-cols-[3fr_2fr]">
      <span className="min-w-0 wrap-break-word">
        <strong>{hit.name}</strong>
        <span className="block text-ink-muted">
          {hit.isMainName ? 'Main name' : 'Another name'} of {hit.reference}
        </span>
      </span>
      <span>
        {labelFor('hitStrength', hit.strength)}, score {hit.score.toFixed(4)}
        <span className="block text-ink-muted">{labelFor('screeningEntryKind', hit.kind)}</span>
      </span>
      <span className="sm:col-span-2">
        {corroboration.length > 0
          ? `Corroborated by ${corroboration.join(' and ')}.`
          : 'Only the name matches: neither the date of birth nor the nationality corroborates it.'}
      </span>
      {novelty && <strong className="sm:col-span-2">{labelFor('hitNovelty', novelty)}.</strong>}
    </li>
  );
}
