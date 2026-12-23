# Brief #08 — Risk policy and Submit

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-08-risk-policy-and-submit.md and execute it. Present your plan first and wait for my approval.`

## Goal
An analyst submits a draft. In one transaction the file is screened against the active list, scored by a versioned risk
policy, given a due-diligence tier and recorded in the audit trail. Everyone signed in can see why: every point, every
rule and every hit. This is the core of the product.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 2–5 and ADR-0003, ADR-0004, ADR-0010 and ADR-0012.
- `main` is at `186d86a`. Production has list version 1 published and one draft with invented data.
- Cases, approvals and the states after `Submitted` are Phase 3. Nobody can correct a submitted file until then.

## Two pull requests
A release before this one cannot read the status `Submitted`: after the first submission, a rollback would break the list
and the detail of customer files. So the status is taught first and used second.

- **Part A**, small, merged and deployed first: every layer knows `Submitted`, and nothing creates it.
- **Part B**: everything else.

## The policy, version 1
The numbers are **demo values**, not legal advice. Points are added; there is no maximum.

| Factor | Points |
| --- | --- |
| Occupation | Salaried 0, Retired 0, PublicSector 5, Student 5, NotEmployed 10, SelfEmployed 10, BusinessOwner 15, CashIntensiveTrade 25 |
| Expected monthly volume | Under1000 0, From1000To4999 5, From5000To19999 15, From20000 30 |
| Source of funds | Salary 0, Pension 0, Savings 5, BusinessIncome 10, Investments 10, FamilySupport 10, Inheritance 15, PropertySale 15 |
| Volume does not fit the occupation | 15 when Student or NotEmployed declares From5000To19999 or more |
| Country risk | The highest of nationality, residence and issuing country: standard 0, increased 15, high 30 |
| Lives outside the country of nationality | 5 |
| PEP self-declaration | 30 |
| Screening | No hit 0, only weak hits 15, any strong hit 35 |

| Tier | Points | Review every |
| --- | --- | --- |
| Simplified | under 30 | 36 months |
| Standard | 30 to 59 | 24 months |
| Enhanced | 60 or more | 12 months |

Rules that raise the tier whatever the points. They never lower it:
- **Enhanced:** declared PEP; a country of high risk; any strong hit.
- **At least Standard:** any weak hit.

A confirmed sanctions match is Rejected (ADR-0003). Confirming is a person's decision, so that rule arrives with cases in
Phase 3. A strong sanctions hit is Enhanced until then.

Examples, which are also tests: retired, under 1,000, pension → 0, Simplified. Self-employed, 5,000–19,999, business
income → 35, Standard. Cash-intensive trade, 20,000 or more, business income → 65, Enhanced. Not employed, 20,000 or more,
inheritance → 70, Enhanced.

**Countries.** Every real country is standard. Ranking real countries would need a real list that changes during the year,
which is out of scope, and invented rankings would be offensive. Two invented countries carry the risk instead, with codes
that ISO 3166 reserves for private use: `XV` "Kelvaria (invented)", increased, and `XY` "Zefronia (invented)", high.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | The policy is code in Domain with a version number. A change is a pull request with its boundary tests | An editor or a publishing step for Admins, as the baseline said: published versions are already shown with the lists, and weights deserve a review. This changes the baseline |
| 2 | An assessment stores the policy version, every contribution (factor, value, points), every rule that applied, the points and the tier | Recomputing it when it is shown |
| 3 | A screening run stores the list version, the matching rule version and the threshold. A hit stores the entry's reference, which of its names matched, both scores and what corroborates it. **Names are not copied**; a read joins the list, which never changes | Copying names, one more place to erase in Phase 4 |
| 4 | Runs and assessments are separate from the customer file, which keeps only its current tier and points | One large aggregate; Phase 4 adds more runs per file |
| 5 | Submit carries the version the user saw. The file must be a draft and a list must be published | |
| 6 | Whoever submits becomes a preparer, and the file also records who submitted it and when | A separate rule for submitters: nobody approves work they had a part in |
| 7 | **Audit format version 2** for every new entry: the fields of version 1 plus list version, policy version and an *evidence hash*, all optional. The table gets a format column with default 1, so old entries still verify and an older release can still write | Leaving the versions out of the audit trail, which the baseline asks for |
| 8 | The evidence hash is the SHA-256 of the canonical form of the run and the assessment. If someone changes a score or a hit in the database, the chain shows it | Trusting the tables |
| 9 | A name with nothing to compare is refused when a file is saved, and again at Submit, as `invalid` on the name fields | A 500 at Submit |

## Privacy
- Names, hits and contributions never reach logs, traces, exceptions, URLs or titles.
- The evidence and the audit entry hold codes, numbers and references, never a name, a date of birth or a document.

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint. The owner does that.
- No new packages. Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `186d86a` or later and the tree is clean except for this brief.
2. Reproduce the rollback problem: the current build with a file whose status is `Submitted`. Name every read that fails.
3. Which code reads audit entries by their fields, and what the format column needs there.
4. That `XV` and `XY` collide with nothing in Domain, the list edition or `Intl.DisplayNames`.
5. Anything in this brief that contradicts an ADR, a rule file or the code.

## Part A — `feat/submitted-status`
- `CustomerFileStatus.Submitted` in Domain and in the web app's lists and labels.
- Editing a file that is not a draft is refused: 409 `not_a_draft`. The web app hides "Edit" and explains it on the edit page.
- Tests: reads and refusals with a `Submitted` row inserted by SQL.
- `docs/runbooks/release.md`: once a file has been submitted, roll back only to this release or a later one.
- One decision. PR title: `feat: recognize submitted customer files`. Body in `.git/veritier-pr-body-08a.md`.
- Then stop with a Close-out. The owner merges and deploys it.

## Part B — `feat/risk-policy-and-submit`
### 1. Domain
- `RiskPolicy` version 1 and its assessment; `CustomerFile.Submit`; screening run and evidence; audit format 2.
- Contributions keep the order of the policy, zeros included, so that the explanation is complete.

### 2. Application and Persistence
- Use cases `SubmitCustomerFile`, `GetAssessment` and `GetRiskPolicy`. Failures: not found, stale version, not a draft, no
  published list, invalid fields.
- Additive migration `RunsAndAssessments`. New columns of existing tables are nullable or have a default, because an older
  release writes to them.
- File, run, hits, assessment and audit entry are saved together or not at all.

### 3. Api
| Endpoint | Policy | Answers |
| --- | --- | --- |
| `POST /api/v1/customer-files/{id}/submission` | Analyst or Reviewer | 200 with the file; 404; 409 `stale_version`, `not_a_draft`, `no_screening_list`; 400 |
| `GET /api/v1/customer-files/{id}/assessment` | `SignedIn` | 200: tier, points, contributions, rules, run and hits; 404 for a draft |
| `GET /api/v1/risk-policy` | `SignedIn` | 200: the current policy, factor by factor |

The file's detail and list items gain tier and points, empty for a draft.

### 4. Screens
- **Detail of a draft:** "Submit", for Analyst and Reviewer, in two steps. The second one says that the file cannot be
  edited or withdrawn afterwards.
- **Detail of a submitted file:** the tier and the points first, then why:
  - the rules that raised the tier, in plain words;
  - a table of contributions with their points and the total;
  - the hits: name on the list, kind, strong or weak, score, whether the main or another name matched, and what
    corroborates it, with a link to the list version. "No hits" is said in words.
- **List:** the tier of each file.
- **`/risk-policy`:** the policy in readable tables, marked as demo values, linked from the result.
- A tier is always text, never colour alone. Tables have headers and work at 320 px. No new colours unless they are tokens
  with their contrast in ADR-0011.

### 5. Documents
- ADR-0013 "Risk policy and submission": the policy, the country choice, what is stored and why the policy is code.
- ADR-0014 "Audit format 2 and evidence". ADR-0010 points to it.
- Baseline sections 2 and 4, rule files, `README.md` status, the decisions delta.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | Every value of every factor has its points, and a new value without points fails the build or a test |
| Unit | Boundaries: 29, 30, 59 and 60 points; the examples above; the inconsistency rule at each volume |
| Unit | Each raising rule, alone and together, and that none lowers a tier |
| Unit | Country risk from each of the three fields |
| Unit | Audit: **both golden vectors**. Version 1 is untouched; changing any field of version 2 or of the evidence changes the hash |
| Integration | Submit saves everything or nothing: failures injected in the run, the hits, the assessment and the audit entry |
| Integration | Two submissions at once, and an edit against a submission: one wins, the other gets its conflict |
| Integration | A chain with entries of both formats verifies from the stored rows, and a changed score no longer matches its evidence |
| Integration | The release of Part A creates and edits files on the new schema after a submission |
| Api | Every endpoint against no token, guest, Analyst, Reviewer and Admin |
| Privacy | The capturing test covers submission with strong and weak hits and every refusal; no name in the evidence or the audit |
| Vitest and E2E | An analyst submits a file that matches a list entry and sees Enhanced with its hit; a clean one is Simplified; a submitted file cannot be edited; a guest reads the result; axe in both themes; 320 px |

## Acceptance
- All suites, both smokes and the format checks pass; report the counts.
- Time of a submission against the 240 entries, with the audit lock's share of it.
- Screenshots of the result with hits, the clean result, the submit step and the policy, in both themes and at 1280 and
  375 px, in `D:\dev\projects\veritier-review\brief-08`, **before** the documentation commit.

## Out of scope
Cases, dismissing or confirming hits, approval, rejection, `UnderReview`, asking for information, re-screening, the audit
timeline and the chain-check endpoint, a policy editor, more policy versions, a filter by tier, and the seed tool.

## Commit plan for Part B
1. `feat: assess the risk of a customer with a versioned policy`
2. `feat: add audit format 2 with an evidence hash`
3. `feat: submit a customer file in one transaction`
4. `feat: expose submission, assessments and the risk policy`
5. `feat: submit files and explain their tier in the web app`
6. `docs: record the risk policy, submission and audit format 2`

This brief goes in the first commit of Part A, `docs: add brief 08`.

## PR of Part B
Title: `feat: submit customer files with screening and an explained risk tier`

Body in `.git/veritier-pr-body-08b.md`. Give the owner's push, PR and after-merge commands for both parts, as in the
earlier briefs.

## Owner steps after Part B
1. The deploy ends with `RESULT: PASS (8/8)`.
2. As an analyst, create a file that matches a list entry on purpose, submit it and check the explanation.
3. As a guest, read the result and the policy.

## Report back
Preflight results; test counts; both golden vectors; timings; the screenshots' path; IDs assigned; deviations; anything
not verified. End each part with the Close-out block.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #08"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| Releases learn a stored value before any release writes it | Part A; extends VT-D-079 to every closed list |
| Risk policy version 1: factors, points, bands and the rules that raise a tier | ADR-0013; demo values |
| The policy is code, changed by pull request | ADR-0013; changes baseline section 2 |
| Real countries are not ranked; two invented ones carry the country risk | ADR-0013 |
| Submitting makes a preparer | Extends VT-D-066 |
| Runs keep references, not names | ADR-0013 |
| Audit format 2: list and policy versions and an evidence hash | ADR-0014; extends VT-D-067 |

| Risk | Mitigation |
| --- | --- |
| A file submitted by mistake cannot be corrected until Phase 3 | The second step says so; all data is synthetic |
| The weights are not calibrated against real outcomes | Demo values, labelled as such on the page and in ADR-0013 |
