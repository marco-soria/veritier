# Architecture decision records

ADRs are binding. To change one, write a new ADR that supersedes it and set the old one's status to
`Superseded by ADR-nnnn`.

| ADR | Title | Status |
| --- | --- | --- |
| [0001](0001-hexagonal-architecture.md) | Hexagonal architecture in one monolith | Accepted |
| [0002](0002-cqrs-with-ef-core-and-no-messaging.md) | CQRS at the port level with EF Core, and no messaging | Accepted; two exceptions, in 0017 and 0018 |
| [0003](0003-deterministic-screening-and-risk-scoring.md) | Deterministic screening and risk scoring | Accepted; comparison rule replaced by 0012 |
| [0004](0004-four-eyes-and-tamper-evident-audit.md) | Four-eyes control and tamper-evident audit | Accepted; the rule in 0017, the check in 0018 |
| [0005](0005-identity-roles-and-demo-access.md) | Identity, roles and demo access | Accepted |
| [0006](0006-deployment-shape-and-request-trust.md) | Deployment shape and request trust | Accepted |
| [0007](0007-spa-sign-in-and-runtime-configuration.md) | SPA sign-in and runtime configuration | Accepted; reviewed on 2026-12-23 |
| [0008](0008-build-once-and-publish-by-digest.md) | Build once and publish by digest | Accepted |
| [0009](0009-document-fingerprints.md) | Document fingerprints | Accepted |
| [0010](0010-appending-to-the-audit-chain.md) | Appending to the audit chain | Accepted; format 2 in 0014, several facts in one commit in 0016, the head in 0018, a condition under the lock in 0021 |
| [0011](0011-styling-and-themes.md) | Styling and themes | Accepted; final buttons since Brief #17 |
| [0012](0012-name-matching-and-screening-lists.md) | Name matching and screening lists | Accepted; the editions of the source in 0021 |
| [0013](0013-risk-policy-and-submission.md) | Risk policy and submission | Accepted |
| [0014](0014-audit-format-2-and-evidence.md) | Audit format 2 and evidence | Accepted; evidence of cases in 0016, of decisions in 0017, of reviews in 0020, of comparisons in 0021, of closings and erasures in 0022, the check in 0018 |
| [0015](0015-demo-data.md) | Demo data | Accepted; past dates only in the throwaway demo since Brief #18, what an erasure means for it in 0022 |
| [0016](0016-review-cases.md) | Review cases | Accepted; decisions in 0017, the check in 0018 |
| [0017](0017-decisions-and-four-eyes.md) | Decisions and four-eyes | Accepted; the check in 0018, the list of decisions in 0019, preparers by a review in 0020, the end of a rejected file in 0022 |
| [0018](0018-checking-the-audit-trail.md) | Checking the audit trail | Accepted; steps for reviews from 0020, for comparisons from 0021, for closings and erasures from 0022 |
| [0019](0019-finding-files.md) | Finding files | Accepted; the queue of reviews and its cursor in 0020 |
| [0020](0020-periodic-reviews.md) | Periodic reviews | Accepted; the reason `NewScreeningList` in 0021, the end during a review in 0022 |
| [0021](0021-screening-approved-files-again.md) | Screening approved files again | Accepted; a third end of an alert in 0022 |
| [0022](0022-retention-and-erasure.md) | Retention and erasure | Accepted |
| [0023](0023-description-of-the-api.md) | The description of the api | Accepted |
| [0024](0024-loading-data-in-the-web-app.md) | Loading data in the web app | Accepted; repeating a read in 0026 |
| [0025](0025-repeating-a-request.md) | Repeating a request | Accepted |
| [0026](0026-short-outages.md) | Short outages | Accepted |

## Template
Name the file `nnnn-short-title.md`, keep it to one page and add it to the index.

```markdown
# ADR-nnnn: Title

- Status: Proposed | Accepted | Superseded by ADR-nnnn
- Date: YYYY-MM-DD

## Context
The problem and the constraints that matter.

## Decision
What we do.

## Consequences
What becomes easier, what becomes harder and what must follow.

## Rejected options
Each option and why it lost.
```
