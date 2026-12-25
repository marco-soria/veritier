import { describe, expect, it } from 'vitest';
import { answers, assessment, fileId, riskPolicy } from '../testSupport.tsx';
import { getAssessment, getRiskPolicy } from './assessments.ts';

const token = () => Promise.resolve('synthetic-token');
const [contribution] = assessment.contributions;
const [hit] = assessment.run.hits;

describe('getAssessment', () => {
  it('returns the assessment, and knows a file without one', async () => {
    const fetchMock = answers(Response.json(assessment), Response.json({ traceId: 'synthetic' }, { status: 404 }));

    expect(await getAssessment(fileId, token)).toEqual({ kind: 'ok', value: assessment });
    expect(await getAssessment(fileId, token)).toEqual({ kind: 'notFound' });
    expect(fetchMock.mock.calls[0]?.[0]).toBe(`/api/v1/customer-files/${fileId}/assessment`);
  });

  const shapes: unknown[] = [
    null,
    ...Object.keys(assessment).map((key) => ({ ...assessment, [key]: undefined })),
    ...Object.keys(contribution ?? {}).map((key) => ({
      ...assessment,
      contributions: [{ ...contribution, [key]: undefined }],
    })),
    ...Object.keys(assessment.run).map((key) => ({ ...assessment, run: { ...assessment.run, [key]: undefined } })),
    ...Object.keys(hit ?? {}).map((key) => ({
      ...assessment,
      run: { ...assessment.run, hits: [{ ...hit, [key]: undefined }] },
    })),
    // It becomes part of an address.
    { ...assessment, run: { ...assessment.run, listId: '../me' } },
  ];

  it.each(shapes.map((body) => ({ body })))('refuses the shape %#', async ({ body }) => {
    answers(Response.json(body));

    expect(await getAssessment(fileId, token)).toEqual({ kind: 'error' });
  });
});

describe('getRiskPolicy', () => {
  it('returns the policy', async () => {
    answers(Response.json(riskPolicy));

    expect(await getRiskPolicy(token)).toEqual({ kind: 'ok', value: riskPolicy });
  });

  const shapes: unknown[] = [
    [],
    ...Object.keys(riskPolicy).map((key) => ({ ...riskPolicy, [key]: undefined })),
    { ...riskPolicy, factors: [{ factor: 'Occupation', values: [{ value: 'Retired' }] }] },
    { ...riskPolicy, tiers: [{ tier: 'Standard', fromPoints: 30 }] },
    { ...riskPolicy, rules: [{ rule: 'WeakHit' }] },
    { ...riskPolicy, countries: ['XY'] },
  ];

  it.each(shapes.map((body) => ({ body })))('refuses the shape %#', async ({ body }) => {
    answers(Response.json(body));

    expect(await getRiskPolicy(token)).toEqual({ kind: 'error' });
  });
});
