# Brief #14 — Periodic reviews

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-14-periodic-reviews.md and execute it. Present your plan first and wait for my approval.`

## Goal
An approval is not for ever. A queue shows which approved files have to be reviewed and when. Somebody starts the review, checks
or corrects the data and submits the file again. It is then screened, scored and decided once more, with everything that
Phase 3 built, and gets its next review date.

It is the first of three slices of Phase 4. Brief #15 screens approved files again when a new list is published. Brief #16
brings retention and erasure.

## Two parts, two pull requests
- **Part A**, small, merged and deployed first: every layer knows the state `InReview`, and nothing writes it (VT-D-084).
- **Part B**: everything else.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 2 to 5, and ADR-0004, ADR-0013, ADR-0016, ADR-0017, ADR-0018 and ADR-0019.
- `main` is at `b6ed467`. Production has 203 files, 4 of them approved. Their next reviews are between December 2027 and December
  2029, so **nothing is due yet**. Times are never invented (ADR-0015), so the demo needs a review that starts early.
- A file that was sent back can already be edited and submitted again, with a new run, assessment and case. A review uses the same
  path.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | Starting a review moves the file from `Approved` to `InReview`. There it can be edited and submitted like a file that was sent back | Reusing `InformationRequested`: nobody asked for anything, and the history would say something false. A separate flag beside `Approved`: two states to keep equal |
| 2 | **Submitting without a change is allowed**, and says that the data was checked. The list and the policy can be newer, so the result can be another one | Asking for a change that does not exist |
| 3 | A review is a record that never changes: the file, the assessment that it reviews, the reason, the date on which it was due, who and when. One for each assessment | Only an audit entry: the reason would have no place |
| 4 | Reasons are a closed list. `Due` only from the due date on, and it is the only one then. Before it: `CircumstancesChanged` or `RequestedEarly`. `NewScreeningList` is known and not written yet (Brief #15) | Free text (VT-D-116) |
| 5 | **Whoever starts a review is a preparer** and never decides on that file. An analyst or a reviewer can start it | Letting a reviewer start and decide: one person would do both |
| 6 | The file keeps its tier and its next review date until the new decision. The page says that they are from the earlier approval | Clearing them: the queue would lose what is late |
| 7 | A review cannot be cancelled. A mistake ends by submitting the same data | A second way out of the state |
| 8 | A file is due when its date is today or earlier, **in UTC**, as ADR-0017 counts it. Nothing runs in the background: the queue compares dates when somebody reads it | A job that changes states at midnight |
| 9 | A rejection after a review is final, like any other. The relationship ends there, and Brief #16 counts its retention from it | A state "closed" without a use |

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint.
- No new packages. Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan of both parts and wait)
1. `main` is up to date at `b6ed467` or later and the tree is clean except for this brief. Create `feat/in-review-status`.
2. What release `b6ed467` does today with a file in the state `InReview`: list, detail, edit, submit, the three lists, a case page and
   the audit check. That is the reason for Part A.
3. Every place that reacts to a state of a file, in Domain, api, SQL, web and tests, and what each must do with `InReview`. The page of
   a case must not show the customer's values then, as for a file that was sent back (ADR-0017, point 8).
4. How the queue is paged. It is ordered by the next review date, and the cursors of ADR-0019 are ids. Propose a cursor for a date and
   an id that cannot give an error 500.
5. How the steps "State of the files", "Preparers" and "Four eyes" of the audit check change, and what an old release says about a
   database with reviews.
6. Whether a file can be left without anybody who may decide on it, now that preparers add up over the years, and what the page says
   then.
7. Anything in this brief that contradicts an ADR, a rule file or the code.

## Part A — `feat/in-review-status`
- Domain, api, SQL, web and closed lists know `InReview`. It can be read, it has a label, and it cannot be edited, submitted or
  decided on. No filter offers it. A case page hides the customer's values.
- Tests with a row in that state: every list, the detail, the history, the commands (409) and the check.
- No migration. Decisions delta: one line. PR title: `feat: know files that are in review`.

## Part B — `feat/periodic-reviews`
### 1. Domain, storage and audit
- `FileReview` with its reason and the rule of decision 4. `CustomerFile` starts a review and becomes editable. The table only adds, with
  a unique index on the assessment.
- The action `ReviewStarted`, with the file as entity, its states, and an evidence hash over `veritier-review-evidence-v1` with every
  column of the review.
- The check: the evidence in both directions; the state of a file with a review; the starter among the preparers; four eyes. New
  codes only where a present one would say something false.

### 2. Api
| Endpoint | Who | What |
| --- | --- | --- |
| `GET /api/v1/reviews`, `POST /api/v1/reviews/search` | Signed in | Approved files and files in review, the earliest date first. Filters: status (`Overdue`, `Within90Days`, `Later`, `InReview`), tier; name, order and total as in ADR-0019 |
| `GET /api/v1/customer-files/{id}/review-options` | Signed in | Whether the caller can start a review now, with which reasons, or why not |
| `POST /api/v1/customer-files/{id}/reviews` | Analyst, Reviewer | Body: the version and the reason |

- One rule in Domain answers the options and the command, as `DecisionRule` does.

### 3. Web
- "Reviews" in the navigation: the shared list of ADR-0019. Each row has the name, the tier, the date in words ("Overdue since",
  "Due on", "In review since") and never only a colour. When nothing is due, the page says when the next one is.
- The page of an approved file has the date and "Start the review". The confirmation uses `TwoSteps` and says that the file goes back to
  be checked, that this cannot be cancelled, and that **whoever starts it cannot decide on it**. A reviewer reads the last one in the
  words that the case page uses.
- A file in review says at the top why and since when, offers "Edit" and "Submit again", and says that the tier and the date belong to
  the earlier approval.
- The history shows the review. The status filter of the files offers "In review".

### 4. Documents
- ADR-0020 "Periodic reviews" (decisions 1 to 9, the evidence, the cursor), the steps of ADR-0018, the ADR index, baseline sections 2, 3, 4
  and 7, rule files, `README.md`, the decisions delta.
- `docs/runbooks/release.md`: once a review was started, the release of Part A is the oldest safe rollback, **measured** by running it on a
  database with files in review.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | The rule as a table: each state, role, reason, and the day before, the day and the day after the date in UTC |
| Unit | The evidence with a pinned hash, and that a change of any field changes it |
| Integration | Starting saves the file, the review and the entry, or nothing. Two starts at once: one wins, the other gets a 409 |
| Integration | The whole round with a clock that moves: approve, wait until the date, start, submit without a change, decide; the next date counts from the new approval. The same with a change that raises the tier and opens a case, and with a rejection |
| Integration | Whoever started the review is refused on that file, also after the next approval |
| Integration | The queue: each filter, the borders of its dates, both orders, several pages with equal dates, a wrong cursor |
| Integration | The audit check stays clean through all of it, and finds a changed reason, starter, date and a deleted review |
| Api | Each endpoint for guest, Analyst, Reviewer and Admin; the options and the command never disagree; no user id in any answer |
| Rollback | The release of Part A on a database of Part B |
| Privacy | The search text and the customer's values in no log, address or error |
| Vitest and E2E | An early review from the queue to a new approval by another person; the starter is refused; the guest; axe in both themes; 320 px |

## Acceptance
- All suites, both smokes and the format checks pass. `scripts/e2e.ps1` passes with 1, with 2 and with the default number of workers.
  Report the counts, for each part.
- Part B: the p95 of the queue with 20,000 files, and screenshots of the queue with files of each status and without any due, an
  approved file, both confirmations, a file in review and its history, in both themes and at 1280 and 375 px, in
  `D:\dev\projects\veritier-review\brief-14`. Stop there for the owner's review, **before** the documentation commit.

## Out of scope
Screening again (Brief #15); retention and erasure (Brief #16); reminders and emails; assigning reviews; starting several at once;
cancelling a review; changing the months of the policy.

## Commit plan
Part A:
1. `docs: add brief 14`
2. `feat: know files that are in review`

Part B:
1. `feat: start a periodic review of an approved file`
2. `feat: expose the review queue through the api`
3. `feat: add the review queue and the start of a review`
4. `docs: record periodic reviews`

## PRs
Write the bodies to `.git/veritier-pr-body-14a.md` and `.git/veritier-pr-body-14b.md` from the template. Owner's commands for Part A:
```powershell
git push -u origin feat/in-review-status
gh pr create --base main --head feat/in-review-status --title "feat: know files that are in review" --body-file .git/veritier-pr-body-14a.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/in-review-status
```
Part B starts only when the owner says that Part A is deployed. Its commands:
```powershell
git push -u origin feat/periodic-reviews
gh pr create --base main --head feat/periodic-reviews --title "feat: review approved files periodically" --body-file .git/veritier-pr-body-14b.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/periodic-reviews
```

## Owner steps after Part B
1. The deploy ends with `RESULT: PASS (8/8)`. Run the `veritier` backup job by hand: a review cannot be cancelled.
2. "Reviews": four approved files, none due, and the date of the next one.
3. As the analyst: start an early review of Blorihask Jaskihask, submit it without a change, and see that you cannot decide.
4. As the reviewer: approve it. The next review counts from today.
5. As the admin: run the audit check with the kept head, and keep a new one.
6. As the guest: read the queue and the history.

## Report back
Preflight results; test counts; the measurement; the screenshots' path; IDs assigned; deviations; anything not verified. End each part
with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #14"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| The state `InReview` is known one release before it is written | Part A; applies VT-D-084 |
| An approved file is reviewed by starting a review, which sends it through submission, screening, scoring and decision again | ADR-0020 |
| A review can start early, with a reason from a closed list; from the due date on the reason is `Due` | ADR-0020 |
| Whoever starts a review is a preparer | ADR-0020; extends ADR-0017 |
| Nothing runs in the background: a file is due by comparing its date, in UTC, when somebody reads | ADR-0020 |
| The release of Part A is the oldest safe rollback once a review was started | `docs/runbooks/release.md`, measured |

| Risk | Mitigation |
| --- | --- |
| Preparers add up over the years, so few people may be left to decide on an old file | The page says why; what preflight 6 finds |
| Nobody is told that a file is overdue | The queue starts with the latest ones; notifications are out of scope |
