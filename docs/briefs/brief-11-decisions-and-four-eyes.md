# Brief #11 — Decisions and four-eyes control

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-11-decisions-and-four-eyes.md and execute it. Present your plan first and wait for my approval.`

## Goal
A submitted file gets a decision: approved, rejected or sent back for information. Nobody decides on a file that they
prepared or whose case they worked, and an Enhanced or escalated file needs a reviewer. The page says who can decide and why
not. An approved file gets its next review date. Every decision is audited.

This is the second of three slices of Phase 3. Brief #12 brings the audit timeline, the check that an Admin runs and the exit
gate.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 2 to 4, and ADR-0004, ADR-0010, ADR-0013, ADR-0014 and ADR-0016.
- `main` is at `969e4bd`. It is in production and knows the file states `InformationRequested`, `Approved` and `Rejected`,
  which nothing writes yet (VT-D-108).
- Production has 181 submitted files and 71 cases. One case is dismissed, and one is escalated with a confirmed match. The
  owner has four accounts, one for each role and a guest. The demo files were prepared by users without an account.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | A decision belongs to the **file**: `Approve`, `Reject` or `RequestInformation`. It is stored as a record that never changes, linked to the assessment it was based on | Deciding on the case: a file without a case needs a decision too |
| 2 | The case keeps its four states. Its unused values `Approved` and `Rejected` are removed, because no release has written them. The queue of cases shows the state of the file beside each one | The same state in two aggregates, which ADR-0016 already refused |
| 3 | **One Domain rule answers "what can this user do with this file, and why not?"** The command enforces it and a query shows it, so the page repeats no rule | Rules in the page, or only in the authorization policy |
| 4 | Two refusals of four-eyes: the user is a preparer of the file, or worked on **any** of its cases. They apply to the three decisions and to every role | Only checking who submitted it |
| 5 | A confirmed **sanctions** match leaves only `Reject` | Asking for a reason to approve it anyway |
| 6 | A confirmed **PEP** match sets the review of the Enhanced tier, 12 months, whatever the tier. The tier and the points do not change | Scoring the file again: a second assessment without a new screening |
| 7 | A file with an `Unclear` finding can be approved only when the reviewer states that those hits are other people. The statement is stored with the decision | Never approving it: an entry without data would block its customer for ever |
| 8 | Reasons are closed lists. **There are no notes**: this closes the question that ADR-0016 left open | Free text: personal data that Phase 4 would have to erase |
| 9 | A request for information sends the file back to be edited and submitted again. That makes a new run, a new assessment and, if needed, a new case. Earlier ones stay | Changing the assessment or the case of the earlier submission |

## The rule
A decision needs all of these. The first one that fails is the answer.

| Check | Code | Status |
| --- | --- | --- |
| The version is the current one | `stale_version` | 409 |
| The file is `Submitted` | `not_submitted` | 409 |
| Its newest assessment has a finished case, or needs none | `case_not_finished` | 409 |
| The user did not prepare the file | `prepared_by_you` | 403 |
| The user did not work on any of its cases | `worked_by_you` | 403 |
| The user is a reviewer, when the tier is Enhanced or the case is escalated | `needs_reviewer` | 403 |
| There is no confirmed sanctions match, except to reject | `sanctions_match` | 409 |

If a case is needed and missing, it counts as not finished. An Analyst or a Reviewer can decide on the other files. An Admin
without one of those roles, and a guest, cannot decide at all.

Reasons:
- `Reject`: `ConfirmedSanctionsMatch` (required when there is one, and refused when there is none), `RiskTooHigh`,
  `InformationNotReliable`.
- `RequestInformation`, what has to be checked: `Identity`, `Document`, `Residence`, `OccupationAndFunds`.
- `Approve`: no reason. With an unclear finding, the statement of decision 7.

The next review date is the date of the approval in UTC plus the months of the tier (36, 24 or 12), or 12 by decision 6.

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint.
- No new packages. Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `969e4bd` or later and the tree is clean except for this brief. Create `feat/decisions`.
2. Every place that treats "not a draft" as "cannot change": edit, submit, the api codes, the web, the seed and `open-cases`.
   What each must do with `InformationRequested`, `Approved` and `Rejected`.
3. Which development identities the tests need to show every refusal, and whether they exist.
4. What the page shows while a file waits for information: its tier belongs to the earlier submission.
5. The plan of PostgreSQL for the queue of task 3 with 200 and with 20,000 files, and whether an index is worth it.
6. Anything in this brief that contradicts an ADR, a rule file or the code.

## Tasks
### 0. Two weak tests, in a commit of their own
- `phaseGate.spec.ts` needs drafts that `customerFiles.spec.ts` creates. It must create or count on its own.
- Some tests look for their file among the newest 50 while another creates 105. They must not depend on that.

### 1. Domain and storage
- The rule as one pure function over the file, its newest assessment and run, the list version, its cases and the user. It
  returns the decisions that are possible, and a failure for each one that is not.
- `CustomerFile` learns to be approved, rejected and sent back. `Draft` and `InformationRequested` can be edited and
  submitted; an edit keeps the state. The file keeps its next review date.
- A table for the decisions: id, file, assessment, kind, reason, statement, who, when, next review date. The migration only
  adds. No path updates or deletes a decision.

### 2. Audit
- Three actions: `CustomerFileApproved`, `CustomerFileRejected`, `InformationRequested`, with the file as entity and its
  states. Each entry has an evidence hash over `veritier-decision-evidence-v1`, with every column of the decision.
- `AuditCheck` and an ADR get these steps:
  - the evidence of every decision, in both directions;
  - the state and the review date of each file against its newest decision and submission;
  - **four-eyes, proven from the trail alone**: before each decision there is no entry by the same user that created, edited or
    submitted that file, or started or finished one of its cases.

### 3. Api
| Endpoint | Who | What |
| --- | --- | --- |
| `GET /api/v1/customer-files/waiting?tier=&after=` | Signed in | Submitted files that can get a decision now, the oldest submission first, in pages |
| `GET /api/v1/customer-files/{id}/decision-options` | Signed in | What the caller can decide now, and the code of the refusal for the rest |
| `POST /api/v1/customer-files/{id}/decisions` | Analyst, Reviewer | Body: version, kind, reason, statement |
| `GET /api/v1/customer-files/{id}/decisions` | Signed in | The decisions of the file, newest first: "by you" or not, never a user id |

- A policy of its own, `DecideFiles`. It checks the role only; the rest is the rule in Domain.
- The titles for a file that cannot be edited or submitted become neutral, because it may not be a matter of drafts any more.
  The codes stay.

### 4. Web
- "Decisions" in the navigation: the queue, with the tier filter in the address.
- The file page has a section "Decision": what is possible, or in one sentence why this user cannot decide. A guest reads the
  same facts without a form.
- The confirmation uses `TwoSteps` and says what happens next: the next review date, that a rejection is final, or that the
  file goes back to be corrected.
- A file that waits for information says what was asked, offers "Edit" and "Submit again", and says that its tier is from the
  earlier submission. The page lists earlier decisions.
- The case page links to the decision when the case is finished, and says when the case belongs to an earlier submission.
- The filters now offer the three states.

### 5. Documents
- ADR-0017 "Decisions" (decisions 1 to 9, the rule and the evidence). It extends ADR-0004 and ADR-0016. The ADR index,
  baseline sections 2 to 4, rule files, `README.md` and the decisions delta. VT-R-017 is closed: a file can be corrected.
- `docs/runbooks/release.md`: once a decision is written, `969e4bd0147b1796b6a84fa0abe9aa66f0343a99` is the oldest safe
  rollback, measured by running it on a database with the three states.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | The rule as a table: role, tier, state of the case, preparer, worker, kinds of finding. Every refusal and their order |
| Unit | Each reason by decision; the statement when a finding is unclear; review dates, with a leap day and the end of a month |
| Unit | The canonical form of the evidence, with a pinned hash, and that a change of any field changes it |
| Integration | Each decision saves the file, the decision and the entry, or nothing. Two decisions at once (`Database.RaceAsync`): one wins and the other gets a 409 |
| Integration | The whole round: request, edit, submit again, a new case, approve. Whoever worked on the **first** case still cannot decide |
| Integration | A decision against an edit or a new submission at the same moment |
| Integration | The whole check on a seeded database with every kind of decision. It finds a changed reason, decider, date and state, and a decision by somebody who prepared the file |
| Api | Each endpoint for guest, Analyst, Reviewer and Admin only; the options and the command never disagree, over many combinations; no user id in any answer |
| Migration | `969e4bd` on the new database: it reads files in the three states, refuses to edit them, and creates and submits others |
| Privacy | No name, date of birth or nationality in logs or addresses |
| Vitest and E2E | A reviewer approves an Enhanced file; **the person who prepared it is refused, in the page and by the api**; a rejection; the whole round of a request for information; the guest; axe in both themes; 320 px |

## Acceptance
- All suites, both smokes and the format checks pass. `scripts/e2e.ps1` passes with 1, with 2 and with the default number of
  workers. Report the counts.
- Screenshots of the queue, each possible decision with its confirmation, each refusal for a person, a file that waits for
  information, an approved and a rejected file, in both themes and at 1280 and 375 px, in
  `D:\dev\projects\veritier-review\brief-11`. Stop there for the owner's review, **before** the documentation commit.

## Out of scope
The audit timeline and the check that an Admin runs (Brief #12); the queue of periodic reviews, screening again, retention and
erasure (Phase 4); undoing a decision; notes; assignment; notifications; deciding on several files at once.

## Commit plan
1. `docs: add brief 11`
2. `test: remove the data that E2E tests borrow from each other`
3. `feat: decide on a customer file under four-eyes control`
4. `feat: expose decisions through the api`
5. `feat: add the decision queue and the decision section`
6. `docs: record decisions and four-eyes control`

## PR
Title: `feat: decide on customer files under four-eyes control`

Write the body to `.git/veritier-pr-body-11.md` from the template. Owner's commands:
```powershell
git push -u origin feat/decisions
gh pr create --base main --head feat/decisions --title "feat: decide on customer files under four-eyes control" --body-file .git/veritier-pr-body-11.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/decisions
```

## Owner steps after the merge
1. The deploy ends with `RESULT: PASS (8/8)`. Run the `veritier` backup job by hand: a decision cannot be undone.
2. As the analyst: the file whose case you dismissed says that you worked on its case and cannot decide. Approve a Simplified
   demo file.
3. As the reviewer: approve the file of the dismissed case. In the escalated one, a confirmed sanctions match offers only the
   rejection. Ask for information on another file.
4. As the analyst: correct that file and submit it again.
5. As the admin and as the guest: read all of them, without any action.

## Report back
Preflight results; test counts; the screenshots' path; IDs assigned; deviations; anything not verified. End with the
Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #11"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| A decision belongs to the file, never changes and is based on one assessment | ADR-0017 |
| One Domain rule says what a user can decide and why not; the command and the page use it | ADR-0017 |
| Preparers of the file and workers of any of its cases never decide on it, at any tier | ADR-0017; extends ADR-0004 |
| A confirmed sanctions match can only be rejected | Completes the rule of ADR-0013 |
| A confirmed PEP match sets a review every 12 months and does not change the tier | Refines baseline section 4 |
| An unclear finding needs the reviewer's statement before an approval | ADR-0017 |
| There are no notes in the MVP | Closes the open point of ADR-0016 |
| The case has no states `Approved` and `Rejected` | Supersedes part of VT-D-108 |
| A file can be corrected and submitted again after a request for information | Closes VT-R-017 |
| E2E tests do not borrow data from other files | |

| Risk | Mitigation |
| --- | --- |
| A decision made by mistake cannot be undone | Two steps that say what happens; a rejected customer needs an owner's decision in Phase 4 |
| With one reviewer account, a file that this account prepared and that needs a reviewer cannot be decided | The page says why; the owner does not prepare files with it |
