# VeriTier — planning baseline (v2, 2026-12-22)

Source of truth for scope, domain rules and roadmap. Changes go through a decisions delta.

## 1. Purpose and positioning
A portfolio project that shows a regulated-domain workflow end to end: data capture with privacy by design,
deterministic and explainable risk decisions, maker-checker control, a tamper-evident audit trail and a deployed,
operated system. It complements the other two apps:

| App | Architecture shown | Domain |
| --- | --- | --- |
| FinGuard | Modular monolith, vertical slices, Clean + DDD in one module, Wolverine EDA, EF writes + Dapper reads | Portfolio limits compliance |
| VestAlign | (its own Project) | Investment alignment, pgvector |
| **VeriTier** | **Hexagonal (ports and adapters), CQRS at the port level, EF Core only** | **KYC/AML onboarding, four-eyes, audit** |

## 2. Actors and roles
| Role | Can | Cannot |
| --- | --- | --- |
| Analyst | Create and edit customer files, run screening, work cases (say what each hit is; Domain dismisses or escalates), start a review of an approved file, compare the approved files with a new screening list, end the relationship with a customer, decide on Simplified and Standard files whose case was not escalated: approve, reject or request information | Decide on an Enhanced file or an escalated case; decide on a file they prepared, whose review they started or whose case they worked |
| Reviewer | Everything an analyst can, plus decide on escalated cases and Enhanced files | Decide on a file they prepared, whose review they started or whose case they worked (four-eyes) |
| Admin | Publish screening-list versions (the risk policy is code, ADR-0013), erase the data of files whose period is over and of a draft on request (ADR-0022), read the whole audit trail and check it (ADR-0018) | Change or delete audit entries (nobody can) |
| Guest (signed in, no app role) | Read the seeded synthetic data and the history of each file | Change anything |

## 3. Domain glossary
- **Customer file**: an individual's onboarding record. States: `Draft → Submitted → Approved | Rejected |
  InformationRequested` (`InformationRequested → Submitted` when somebody corrects and submits it again).
  A periodic review adds `Approved → InReview → Submitted` (ADR-0020). The end of the relationship adds `Approved | InReview |
  InformationRequested → Closed`, and an erasure `Draft | Rejected | Closed → Erased` (ADR-0022). `Rejected` and `Closed` are final: only
  the erasure follows. While its case is worked on, the file
  stays `Submitted` and the case has the state (ADR-0016).
- **Screening run**: matching the file against a **screening list version** (sanctions and PEP, synthetic). Produces
  zero or more **hits**, each with a match score and the fields that corroborate it.
- **Risk assessment**: the score and tier produced by a **risk policy version** from the file and its screening
  outcome. Stores the policy version and every factor contribution, so the decision is explainable.
- **Due-diligence tier**: Simplified (SDD), Standard (CDD), Enhanced (EDD). Drives review frequency and who may
  approve.
- **Case**: work item opened by a screening hit or by an Enhanced tier. States: `Open → InProgress →
  Dismissed | Escalated`. One per assessment. The decision belongs to the file.
- **Finding**: what a person says about one hit: false positive with a reason, confirmed match or unclear.
- **Decision**: what a second person decides on a submitted file: approve, reject or request information. It never changes and
  is based on one assessment (ADR-0017).
- **Periodic review**: the start of checking an approved file again, with a reason. It never changes (ADR-0020). Not a case, which
  is the work on the hits of a submission.
- **Comparison**: an approved file matched against a newer screening list version, with what is new since its approval. It never
  changes, and changes nothing in the file (ADR-0021).
- **Closing**: the end of the relationship with a customer, with a reason from a closed list. The period until the erasure starts with it (ADR-0022).
- **Erasure**: the removal of the values of a file and of every row that describes the person. The empty file, its audit entries and a
  record of the erasure stay (ADR-0022).
- **Audit entry**: who (user id + role), what (action, entity id, before/after state names, policy or list version),
  when (UTC). No personal values.

## 4. Domain rules (MVP)
Personal data captured (each field has a purpose)
| Field | Purpose |
| --- | --- |
| Full name (given, family) | Screening match |
| Date of birth | Screening corroboration; adult check (18+) |
| Nationality, country of residence | Screening corroboration; country risk factor |
| Document type + issuing country + keyed hash + last 4 | Duplicate detection without storing the number. The issuing country tells apart two documents with the same number (ADR-0009) |
| Occupation category (closed list) | Risk factor |
| Expected monthly volume band (closed list) | Risk factor |
| Source of funds category (closed list) | Risk factor |
| PEP self-declaration (yes/no) | Risk factor and screening cross-check |

Closed lists
- Document type: `Passport`, `NationalId`, `ResidencePermit`.
- Occupation: `Salaried`, `PublicSector`, `SelfEmployed`, `BusinessOwner`, `CashIntensiveTrade`, `Student`, `Retired`,
  `NotEmployed`.
- Expected monthly volume in USD: `Under1000`, `From1000To4999`, `From5000To19999`, `From20000`.
- Source of funds: `Salary`, `BusinessIncome`, `Savings`, `Investments`, `Pension`, `FamilySupport`, `Inheritance`,
  `PropertySale`.
- Countries: ISO 3166-1 alpha-2, plus two invented ones with codes that ISO reserves for private use: `XV` "Kelvaria
  (invented)" and `XY` "Zefronia (invented)".

There is one file per document, until the file is erased. A saved draft is complete and valid.

There are no free-text personal fields and no notes in the MVP (ADR-0017).

Screening
- Names are normalized (case fold, diacritics removed, punctuation and honorifics stripped, tokens sorted) and
  compared in Domain, without a database extension. The higher of two scores counts: Jaro–Winkler over the sorted text,
  and the average of the best token pairs, where every pair needs 0.80 (ADR-0012). Threshold per list version: 0.88.
- A list entry gives at most one hit, with its best name; between equal scores the one with the higher sorted text. The newest list version is the active one.
- A hit is **strong** when the name score passes the threshold and date of birth or nationality also matches;
  **weak** when only the name matches. Any hit opens a case.
- Each run stores the list version and the version of the matching rule it used. A new list version does not change past runs.
- The oldest edition of the source that is not published is offered, so every installation publishes them in the same order.

Risk scoring
- Deterministic weighted factors (occupation, volume band, source of funds, a volume that does not fit the occupation,
  country risk, living outside the country of nationality, PEP status, screening outcome), from a versioned policy; the
  assessment stores every contribution. The policy is code, and its numbers are demo values (ADR-0013).
- Real countries are not ranked. The two invented ones carry the country risk: `XV` increased, `XY` high.
- Rules that raise the tier whatever the score, and never lower it: a declared PEP, a country of high risk or
  a strong hit → **Enhanced**; a weak hit → at least **Standard**. A match that a person confirms does not score the file
  again: a confirmed sanctions match can only be rejected, and a confirmed PEP is reviewed as Enhanced (ADR-0017).
- Tier from score bands: < 30 SDD, 30–59 CDD, ≥ 60 EDD.
- Review frequency: EDD 12 months, CDD 24, SDD 36, and 12 for a confirmed PEP at any tier. `nextReviewOn` is stored on
  approval, from its date in UTC.
- Submitting needs a published list. It screens, assesses and records the file in one transaction, and nobody can edit or
  withdraw the file afterwards, unless a decision asks for information.

Cases (ADR-0016)
- An assessment with a hit or an Enhanced tier opens one case, in the transaction of the submission.
- An analyst or a reviewer starts it, and it is finished in one step with a finding for every hit. It is dismissed only when
  every hit is a false positive and the tier is not Enhanced; everything else is escalated to a reviewer.
- A false positive needs a reason from a closed list: `DifferentName`, `DifferentDateOfBirth`, `DifferentNationality`. It is
  refused when the value is the same or when the list does not have it.
- A case never changes the tier.

Decisions and four-eyes (ADR-0004, ADR-0017)
- A submitted file whose case is finished, or that needs none, can be approved, rejected or sent back for information.
- A **preparer** is anyone who created, edited or submitted the file or started a review of it. Nobody decides on a file that they prepared or on which
  they worked any case, whatever their role and the tier.
- SDD and CDD files whose case was not escalated: an analyst or a reviewer may decide. EDD files and escalated cases: only a
  reviewer.
- A confirmed sanctions match can only be rejected. An unclear hit needs the statement that it is another person, before an
  approval.
- A rejection and a request for information have a reason from a closed list. Rejection: `ConfirmedSanctionsMatch`, `RiskTooHigh`,
  `InformationNotReliable`. Request: `Identity`, `Document`, `Residence`, `OccupationAndFunds`.
- A request for information sends the file back to be edited and submitted again, with a new assessment.
- Every state change writes one audit entry in the same transaction.

Periodic reviews (ADR-0020)
- A file is due when its next review date is today or earlier, in UTC. Nothing runs in the background: the queue compares dates.
- An analyst or a reviewer starts the review. The reason is `Due` from the due date on, and `CircumstancesChanged` or
  `RequestedEarly` before it. While the file has new hits it is `NewScreeningList`, and only that.
- The file can then be edited, and is submitted again, also without a change, with a new run, assessment and decision.
- The tier stays until the new submission and the date until the new decision. A review cannot be cancelled.
- Whoever starts a review never decides on that file again. When a reviewer is needed and none is left, the way out is another
  account with the role Reviewer.

Approved files and a new list (ADR-0021)
- After a publication an analyst or a reviewer compares the approved files with the active list, 50 for each request. Every file gets a
  record and an audit entry, also without news.
- A hit is known only when it was a hit of the approval and its entry has the same content. Every other hit is new: a new entry, a
  changed one, or an unchanged one that was no hit.
- New hits ask for a review. A person starts it, or a later comparison without new hits ends the alert. The end of the relationship ends it
  too, without a review, after a warning (ADR-0022).
- A comparison changes nothing in the file, and whoever runs it is not a preparer.

Audit trail
- Append-only table; triggers reject UPDATE, DELETE and TRUNCATE. Each entry stores the previous entry's SHA-256 and its
  own, both over the canonical form (hash chain, ADR-0010).
- The entry of a submission has the list version, the policy version and a hash of the run and the assessment (ADR-0014).
  The entry of a finished case has a hash of the case and its findings (ADR-0016), the entry of a decision one of the
  decision (ADR-0017), the entry of a started review one of the review (ADR-0020) and the entry of a comparison one of the comparison
  (ADR-0021). The entries of a closing and of an erasure have one of theirs (ADR-0022).
- An Admin checks the trail against the rest of the database, in one snapshot (ADR-0018). The result has the head, the last sequence
  and its hash. Kept outside the system, it proves later that no entry up to it was removed.
- The check does not see a change of the personal or declared data of a file, of its creation time or its version, or of a published list.
- Everyone signed in reads the history of a file, without user ids and hashes. Only an Admin reads the whole trail.

Finding files (ADR-0019)
- The lists of files, cases and decisions take a name, filters from closed lists and an order by time, and the first page has the total.
- Every word that was typed starts a word of the full name, in any order, without regard to case or accents.
- The name travels only in the body of a request, and the web app keeps it only in memory.
- "Decisions" shows the files that wait for one, or those that were approved, rejected or sent back.

Retention and erasure (ADR-0022)
- An analyst or a reviewer ends the relationship with a customer whose file is approved, in review or sent back for information. Reasons:
  `CustomerRequest`, `NoAnswer`, `EndedByUs`.
- The periods are code with a version: 7 days after a rejection or a closing, and 30 days after the last change of a draft. They are demo
  values, not legal advice. Days are counted in UTC, and a file in any other state is never due.
- An admin starts the erasure, and nothing runs in the background. A draft can be erased at once when the customer asks for it.
- A file whose rows do not agree with the audit trail is refused, because an erasure would remove the proof.
- The fingerprint of the document goes too, so the same person can start again.
- Backups keep a copy for about 8 days.

## 5. Non-functional requirements
- Privacy rules of the Project instructions, enforced by a capturing-logger test and an endpoint-policy test.
- API memory within 512m on the VPS; p95 under 300 ms for queue queries with the seed size (measure, do not guess).
  Measured on 2026-12-23 with the 200 demo files, one request after another, Release build on a development machine: the
  list has a p50 of 1.4 ms and a p95 of 2.0 ms; with a filter, at most 1.4 and 2.2 ms. Not a load test.
  The audit check on a database of 20,000 files that is in use: 246 MiB at most for one check, 418 MiB for checks without a pause
  (ADR-0018).
  With 20,000 files the first page of each list has a p95 of at most 62 ms without criteria and 130 ms with a name (ADR-0019).
  The queue of reviews: 12 and 129 ms (ADR-0020), and 15 ms together with its numbers about the active list (ADR-0021).
  Comparing 18,000 approved files: 130 s in requests of 0.5 s (p95), and each commit holds the audit lock for 6 ms (p95) (ADR-0021).
  Erasing 5,000 of 20,000 files: 169 s in requests of 1.0 s (p95), and each commit holds the audit lock for 6 ms (p95) (ADR-0022).
- Short outages of the database (ADR-0026), measured on 2026-12-24 before and after. Stopped: a 500, mostly after 15 s, is now a 503 within 2.0 s. Hanging:
  no answer in 45 s is now a 503 after at most 15.0 s, and `/health` answers after 3.0 s. A page says it after 0.2 to 2.4 s instead of about 15 s, and goes
  on by itself 1.1 to 7.3 s after the database is back. Before, somebody had to select "Try again".
- Customer data is not cached anywhere.
- Rate limits on by default: 300 requests a minute for each signed-in user, from a measured session (ADR-0019), and 20 for each
  anonymous address; request size limits; ProblemDetails without personal values.
- Accessibility: keyboard navigation and labelled form controls in the SPA (checked by an axe test in E2E).
- Seed tool: deterministic (fixed random seed), produces 200 customers, 40 of them with a known hit (ADR-0015).
  70 of them open a case. `scripts/demo.ps1` adds a fixed story of 60 days to them, in a database that is gone afterwards.

## 6. Architecture decisions taken (with rejected options)
| Topic | Decision | Rejected and why |
| --- | --- | --- |
| Style | Hexagonal, one non-modular monolith | Vertical slices (already shown in FinGuard); Clean Architecture (near-identical layering, less explicit about adapters); modular monolith (one bounded context does not need modules) |
| Why hexagonal fits | KYC has real external dependencies that the MVP simulates: screening lists, identity verification, document storage, clock. Ports let the synthetic adapter be swapped for a vendor adapter without touching Domain or Application | — |
| Driving ports | Use-case classes, one per use case, called by endpoints | `IUseCase` interfaces per use case (ceremony with one implementation); a mediator library (indirection without need) |
| Read side | CQRS at the port level: query ports return read models, implemented with EF Core `AsNoTracking` projections | EF writes + Dapper reads as in FinGuard (no new skill shown, two mapping styles, the same tenant-filter-style hazard for role filters); one model for reads and writes (couples screens to aggregates) |
| When Dapper | Only for a query whose ADR shows a measured need (likely candidates: dashboard aggregates, audit export) | Dapper by default |
| Messaging | None: audit and side effects in the same transaction. Nothing runs in the background: a person starts reviews, comparisons and erasures (ADR-0020 to ADR-0022) | Wolverine/outbox (no cross-process consumers) |
| Matching | Deterministic similarity in Domain | `pg_trgm` or `fuzzystrmatch` (needs the platform bootstrap to create an extension; harder to unit test) |
| Document numbers | Keyed hash (HMAC-SHA256, key from env) + last 4 | Encryption at rest with Data Protection (key management and backup of keys on the VPS for no MVP gain) |
| Description of the api | OpenAPI generated from the code, kept in `docs/api/openapi.json` and compared with the real answers by the tests; Scalar in Development only (ADR-0023) | A document by hand; showing it in production; a generated client |
| Loading data in the web app | One hook, without a library for server state and without a cache (ADR-0024) | TanStack Query: its defaults are the opposite of what is decided for customer data |
| Repeated requests | Safe because of versions and unique keys (ADR-0025) | `Idempotency-Key`: one more place with traces of customers |

## 7. Roadmap
| Phase | Goal | Exit gate |
| --- | --- | --- |
| 0 | Scope, ADRs 0001–0005, open questions answered, Entra roles and redirect URIs ready | Decisions delta merged with Brief #01 |
| 1 | Deployable walking skeleton: Briefs #01–#04, then first deploy (`add-app.md` Part B) | `verify-release` passes on `veritier.marcosoria.dev`; backup, freshness, restore drill and monitor done |
| 2 | Onboarding + screening + risk scoring | A seeded file goes Draft → Submitted → assessed with tier and hits, all audited. Met on 2026-12-23: `PhaseGateTests` and `e2e/seeded/phaseGate.spec.ts` |
| 3 | Cases, four-eyes decisions, audit timeline and hash-chain check | Reviewer approves an EDD file; self-approval refused (API + E2E). Met on 2026-12-23: `PhaseGateTests` and `e2e/seeded/phaseGate.spec.ts` |
| 4 | Periodic review queue (done in Brief #14), re-screening on a new list version (done in Brief #15), retention and erasure (done in Brief #16) | Erasure test proves personal fields are gone and the audit chain still verifies. Met on 2026-12-24: `Gate_CustomerWithEveryKindOfRow_LeavesNothingThatLeadsToThem` in `ErasureTests` |
| 5 | Polish: README, videos, OpenAPI with Scalar in Development (done in Brief #17), what the user sees during a short loss of the database (done in Brief #17), an environment for the demo and a manual smoke (Brief #18), release `v1.0.0` | Release tagged; videos linked. Met when `v1.0.0` is tagged on the merge of Part B of Brief #18, which links both videos |

## 8. Phase 0 answers
| # | Question | Answer | Rejected |
| --- | --- | --- | --- |
| 1 | Demo access | Any signed-up visitor is a read-only guest over the shared synthetic data. The owner holds the working roles and shows the flows in videos, recorded in a throwaway environment (`scripts/demo.ps1`) because production keeps every file that is submitted | Per-visitor sandbox (a workspace key on every table, close to multi-tenancy); shared writable data with a nightly reset (vandalism, a reset job, backups of junk) |
| 2 | Where roles live | Entra app roles `Analyst`, `Reviewer`, `Admin` on "VeriTier API", read from the access token's `roles` claim. **Guest is the absence of a role**, not an app role | Role table in the app database (the app would own user administration); a `Guest` app role (each new sign-up would need an assignment) |
| 3 | Uploaded documents | None in the MVP; document metadata only | Files in the database or R2 (size, scanning and retention work for no MVP gain) |
