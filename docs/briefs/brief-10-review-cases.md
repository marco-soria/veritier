# Brief #10 — Review cases

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-10-review-cases.md and execute it. Present your plan first and wait for my approval.`

## Goal
A submitted file with a screening hit or an Enhanced tier opens a case. An analyst finds it in a queue, compares the
customer with each hit, says what each hit is, and the case ends: dismissed, or escalated to a reviewer. Everything is
audited. Files that were submitted before this release get their cases too.

This is the first of three slices of Phase 3. Brief #11 brings the decisions (approve, reject, request information) with
four-eyes control. Brief #12 brings the audit timeline, the check of the chain and the exit gate.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 2 to 4, and ADR-0004, ADR-0010, ADR-0013, ADR-0014 and ADR-0015.
- `main` is at `bfecb01`. Production has list version 1, 202 customer files and 181 assessments: 180 come from the seed
  command and one from the owner. None has a case.
- The audit trail cannot be corrected, so cases in production are opened by a command that the owner runs once.
- `IUnitOfWork.CommitAsync` takes exactly one audit fact today. A submission that opens a case needs two.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | **One case per assessment**, opened in the commit of the submission, when the run has any hit or the tier is Enhanced. The rule lives in Domain | One case per hit (the same person would be reviewed several times); opening cases later in the background |
| 2 | States: `Open → InProgress → Dismissed` or `Escalated`. An analyst or a reviewer starts a case. Anyone with one of those roles can finish it, so nobody blocks a case by being away | An assignment with an owner and a handover |
| 3 | The case is finished in **one request with a finding for every hit**: `FalsePositive`, `ConfirmedMatch` or `Unclear` | Saving hit by hit: half-finished states and an audit entry for each click |
| 4 | **Domain derives the outcome**: `Dismissed` only when every hit is a false positive and the tier is not Enhanced. Everything else is `Escalated`. The caller cannot choose it | A "dismiss" and an "escalate" action, where a wrong one must be refused |
| 5 | A false positive needs a reason from a closed list: `DifferentName`, `DifferentDateOfBirth`, `DifferentNationality`. The last two are refused when the run says that the value is the same. When no reason fits, the finding is `Unclear` | Free text now: it can hold personal data, and Phase 4 would have to erase it. Notes are decided in Brief #11 |
| 6 | The case never changes the tier or the assessment. A false positive on an Enhanced file still goes to a reviewer | Lowering the tier after the review: a second score without a policy |
| 7 | The file stays `Submitted` while its case is worked. The file page and the case show the state of the case. `UnderReview` leaves the baseline | The same state in two aggregates, which have to be kept equal |
| 8 | A command, `open-cases [--dry-run]`, opens the missing cases through a use case, with real times and a fixed system user without roles | A migration that writes audit entries (the hashes are computed in Domain); doing it at every start (a surprise) |
| 9 | This release **learns** the values that Brief #11 writes, and never writes them: file states `InformationRequested`, `Approved`, `Rejected`, and case states `Approved`, `Rejected` (VT-D-084) | One more release only for that |
| 10 | The existing controls are enough, so shadcn/ui is not added here | A dialog: `TwoSteps` already asks for the confirmation |

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint. The owner runs the command in
  production.
- No new packages. Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `bfecb01` or later and the tree is clean except for this brief. Create `feat/review-cases`.
2. How `CommitAsync` can take one or more facts, never none, and still append them in order under one lock.
3. Every place that lists the file states or reacts to them (Domain, api, web, tests), and what each does with the new ones.
4. How many cases the 200 demo files open, split by "with hits" and "Enhanced without hits".
5. Which part of ADR-0014 assumes that every evidence hash belongs to an assessment. Step 4 of its check does.
6. Anything in this brief that contradicts an ADR, a rule file or the code.

## Tasks
### 1. Domain and storage
- `ReviewCase` in `Domain/Cases`: id, file, assessment, state, version, opened, started and finished with the time, who
  started and who finished, and one finding per hit (reference, finding, reason). Table `review_cases` and a table for the
  findings. A unique index on the assessment. The migration only adds.
- `HasWorked(userId)`: true for whoever started or finished the case. Brief #11 needs it for four-eyes.
- Findings must name every hit of the run once, and nothing else. A case without hits (Enhanced by points, by country or by
  a declared PEP) is finished with an empty list, and is escalated.
- Refused transitions are failures with a stable code: not open, not in progress, stale version.

### 2. Audit
- Three actions: `ReviewCaseOpened`, `ReviewCaseStarted`, `ReviewCaseFinished`, with the case as entity and its states.
  A submission writes its own entry and then the one of the opened case, in one transaction.
- The entry of a finished case has an evidence hash over a new canonical form, `veritier-case-evidence-v1`: the ids of the
  case, the file and the assessment, the outcome, who started and finished it and when, the number of findings, and each
  finding in the order of its reference. The audit format stays at 2.
- Write in the ADR how to check it, in both directions, as ADR-0014 does. The check of ADR-0014 selects entries by action.
  Add a step: every assessment that needs a case has one, and no other has.

### 3. Api
| Endpoint | Who | What |
| --- | --- | --- |
| `GET /api/v1/cases?status=&after=` | Signed in | The queue, **oldest first**, in pages |
| `GET /api/v1/cases/{id}` | Signed in | The case, its file and, for each hit, the values to compare: name, date of birth and nationality of the customer and of the entry, the score, the kind of list, the strength |
| `GET /api/v1/customer-files/{id}/case` | Signed in | The newest case of the file, or a 404 |
| `POST /api/v1/cases/{id}/start` | Analyst, Reviewer | Body: the version |
| `POST /api/v1/cases/{id}/findings` | Analyst, Reviewer | Body: the version and the findings. Finishes the case |

- A policy of its own, `WorkCases`. An Admin without another role only reads.
- User ids never leave the api. The case says only whether **you** started or finished it.

### 4. The command `open-cases`
- It goes over the submitted files whose newest assessment needs a case and has none, one commit each. A second run opens
  nothing, and one that stopped half way is completed. A race with a submission is not an error.
- The dry run writes nothing. The output has counts and file ids only: checked, opened, already there, not needed. The same
  exit codes as `seed`. The seed command also reports how many cases its files opened.

### 5. Web
- "Cases" in the navigation. The queue has a status filter in the address, starts with the open ones, and says when it is
  empty. It works by keyboard, at 320 px and in both themes.
- The case page: why the case exists, the customer and each entry side by side with "same" or "different" in words, never by
  colour alone, and the explanation of the tier. A value that the list does not have says so and is not "different".
- Starting says first: **whoever works on a case cannot decide on it later**. A reviewer has to know that before starting.
- Finishing uses `TwoSteps` and says what will happen, dismissed or sent to a reviewer, before the confirmation. It cannot be
  undone. Every failure keeps what was chosen.
- The file page shows the state of its case with a link. Guests see everything and no action.
- The values of decision 9 have labels. A filter offers only the states that this release can produce.

### 6. Documents
- ADR-0016 "Review cases" (decisions 1 to 9 and the evidence), ADR-0014 (step 4 and a link), the ADR index, baseline
  (glossary, sections 2 and 4), rule files, `README.md`, the decisions delta.
- `docs/runbooks/open-cases.md`: the owner's steps, as below, with the expected output.
- `docs/runbooks/release.md`: what the release before this one does with a database that has cases, measured by running it.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | When a case is needed, for each kind of hit and tier; every transition, allowed and refused; the outcome as a table of findings by tier; missing, repeated and unknown references; each reason against what the run says |
| Unit | The canonical form of the case evidence, with a pinned hash, and that a change of any field changes it |
| Integration | A submission saves file, case and both entries, or nothing; one without a need for a case writes one entry |
| Integration | Two starts and two finishes at once (`Database.RaceAsync`): one wins and the other gets a 409 |
| Integration | The command: dry run, first run, second run, after an interruption, and at the same time as a submission |
| Integration | The whole check on a seeded database with finished cases: chain, evidence of assessments and of cases in both directions, tier copies, and no missing case. A changed finding, outcome or worker is found |
| Api | Each endpoint for guest, Analyst, Reviewer and Admin only; no user id in any answer |
| Migration | The release before this one, on the new database, still creates and submits. The command then opens the case that it did not |
| Privacy | No name, date of birth or nationality in logs, addresses or the output of the command |
| Vitest and E2E | The queue, a dismissed weak hit, an escalated strong hit, an Enhanced case without hits, and the guest; axe in both themes; 320 px |
| Compose smoke | `docker exec` runs `open-cases --dry-run` in the real image |

## Acceptance
- All suites, both smokes and the format checks pass. `scripts/e2e.ps1` passes three times in a row. Report the counts.
- The outputs of a dry run, a first run and a second run on a database seeded by the release **before** this one, as in
  production.
- Screenshots of the queue, a case with a weak hit, one with a strong hit, one without hits, the confirmation and the file
  page, in both themes and at 1280 and 375 px, in `D:\dev\projects\veritier-review\brief-10`. Stop there for the owner's
  review, **before** the documentation commit.

## Out of scope
Approving, rejecting and requesting information; notes; four-eyes checks on a decision (only `HasWorked` is prepared); the
review date; the tier of a confirmed PEP match and the rejection of a confirmed sanctions match (Brief #11); the audit
timeline and the check that an Admin runs (Brief #12); assignment, due dates, notifications and charts.

## Commit plan
1. `docs: add brief 10`
2. `feat: open a review case when a file needs one`
3. `feat: work on review cases through the api`
4. `feat: add the open-cases command`
5. `feat: add the case queue and the case page`
6. `docs: record review cases`

## PR
Title: `feat: open and work on review cases`

Write the body to `.git/veritier-pr-body-10.md` from the template. Owner's commands:
```powershell
git push -u origin feat/review-cases
gh pr create --base main --head feat/review-cases --title "feat: open and work on review cases" --body-file .git/veritier-pr-body-10.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/review-cases
```

## Owner steps after the merge
1. The deploy ends with `RESULT: PASS (8/8)`.
2. Run the `veritier` backup job by hand in Dokploy: the audit trail cannot be corrected.
3. On the VPS, a dry run, and then the real one:
   ```bash
   API=$(sudo docker ps -q --filter name=veritier --filter label=com.docker.compose.service=api)
   sudo docker exec "$API" dotnet VeriTier.Api.dll open-cases --dry-run; echo "exit code $?"
   sudo docker exec "$API" dotnet VeriTier.Api.dll open-cases; echo "exit code $?"
   ```
4. In the browser, as an analyst: dismiss a case with a weak hit and escalate one with a strong hit. As a guest: read both.
   Do not start cases with the reviewer's account, because it could not decide on them in Brief #11.

## Report back
Preflight results; test counts; the three outputs of the command; the screenshots' path; IDs assigned; deviations; anything
not verified. End with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #10"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| One case per assessment with a hit or an Enhanced tier, opened with the submission | ADR-0016 |
| A case is finished in one step with a finding for every hit, and Domain derives the outcome | ADR-0016 |
| Reasons are a closed list; there is no free text yet | ADR-0016 |
| The file has no state `UnderReview`: the case has the state of the review | Changes baseline sections 3 and 4 |
| A commit takes one or more audit facts | Extends ADR-0010 |
| Finished cases have an evidence hash of their own; audit format 2 stays | Extends ADR-0014 |
| This release knows the states that Brief #11 writes | Applies VT-D-084 |
| Cases of earlier submissions are opened by a command, by a system user, at the real time | ADR-0016 |

| Risk | Mitigation |
| --- | --- |
| A release before this one opens no cases, so a rollback can leave files without one | The command opens them, and the check finds them; `docs/runbooks/release.md` |
| A reviewer who starts a case by mistake cannot decide on it | The page says so before starting |
