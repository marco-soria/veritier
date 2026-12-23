# ADR-0013: Risk policy and submission

- Status: Accepted
- Date: 2026-12-23

## Context
ADR-0003 asks for weighted factors from a versioned policy and a stored explanation. It leaves open where the policy
lives, what is stored, and how a draft becomes an assessed file.

## Decision
**Policy.** `RiskPolicy` in Domain is code with a version number. A change of a weight, a band or a rule raises the
version, in a pull request with its boundary tests. The numbers of version 1 are **demo values, not legal advice**; the
page `/risk-policy` shows them all and says so.
- Eight factors add points, without a maximum: occupation, volume, source of funds, a volume that does not fit the
  occupation, country risk, living outside the country of nationality, declared PEP and screening.
- Simplified is under 30 points, Standard 30 to 59 and Enhanced 60 or more, with a review every 36, 24 and 12 months.
- Rules set a lowest tier, whatever the points: Enhanced for a declared PEP, a country of high risk or a strong hit;
  Standard for a weak hit. A rule never lowers a tier.
- A strong sanctions hit is Enhanced for now. Rejecting needs a person who confirms it, which comes with cases.

**Countries.** Country risk is the highest of nationality, residence and issuing country. Every real country is standard.
Two invented ones carry the risk: `XV` is increased and `XY` is high.

**Submission.** `SubmitCustomerFile` takes a draft and the version that the user saw. It screens the file against the
active list, assesses it and saves the file, the run, its hits, the assessment and the audit entry in one commit, or
nothing. It is refused without a published list and for a name with nothing to compare; saving refuses such a name too.
Whoever submits becomes a preparer, and the file records who and when.

**What is stored.** Nothing is computed again when it is shown.
- The run has the list version, the matching rule version and the threshold. A hit has the reference of the entry, which
  of its names matched, both scores and what corroborates it. It has no name: a read joins the list, which never changes.
- The assessment has the policy version, the points, the tier, every rule that applied and one contribution per factor,
  zeros included. The contribution of the country has the risk and the fields that caused it, never the country.
- The file keeps a copy of its current tier and points. Runs and assessments are separate, because a file will have more.

## Consequences
- One submission against the 240 entries takes 13 ms (median of 100, one after another; 95 % under 16 ms). It holds the
  audit lock for 5 ms of them (95 % within 6 ms), because everything is computed before the commit. Measured on
  2026-12-23 over HTTP on a development machine, with a Debug build and PostgreSQL logging every statement.
- Nobody can correct a submitted file until Phase 3.
- The weights are not calibrated against real outcomes.
- A new policy version does not change past assessments. Its page shows only the current version.

## Rejected options
- **A policy that an Admin edits or publishes:** weights deserve a review and tests.
- **Ranking real countries:** needs a real list that changes during the year, and invented rankings would be offensive.
- **Computing the explanation when it is shown:** it would change with the code.
- **Copying the names of the hits:** one more place to erase in Phase 4.
- **One aggregate for file, runs and assessments:** it grows with every screening.
