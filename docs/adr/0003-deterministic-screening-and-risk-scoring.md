# ADR-0003: Deterministic screening and risk scoring

- Status: Accepted; its comparison rule is replaced by [ADR-0012](0012-name-matching-and-screening-lists.md)
- Date: 2026-12-22

## Context
Every onboarding decision must be explainable and repeatable, including after a screening list or the risk policy
changes. The rules are in section 4 of the [baseline](../veritier-baseline.md).

## Decision
- Names are normalized and compared with Jaro–Winkler, implemented in Domain.
- Strong and weak hits are defined as in baseline section 4.
- The risk score adds weighted factors from a versioned policy.
- Every run stores its list or policy version and every contribution.
- A confirmed sanctions match is Rejected. A politically exposed person (PEP) is always Enhanced.
- The numbers marked "proposed" in the baseline stay proposals until Phase 2.

## Consequences
- Every decision can be explained and repeated.
- Boundary tables are mandatory tests for every threshold.
- There is no fuzzy index, so screening cost grows with the list size. This is acceptable for synthetic lists and will
  be measured in Phase 2.

## Rejected options
- **`pg_trgm` or `fuzzystrmatch`:** needs a platform change to create the extension.
- **AI or ML scoring:** its results are harder to explain and repeat.
