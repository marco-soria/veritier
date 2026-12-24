# Brief #16 — Retention and erasure

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-16-retention-and-erasure.md and execute it. Present your plan first and wait for my approval.`

## Goal
Personal data is kept only as long as there is a reason. A relationship can end, a period runs from that day, and then an admin erases the
file: every personal value and everything that could lead back to the person is gone. The audit trail stays whole and still verifies.

It is the last slice of Phase 4 and closes it. Its gate: an erasure test proves that the personal fields are gone and that the audit chain
still verifies.

## Two parts, two pull requests
- **Part A**, small, merged and deployed first: every layer reads files that are `Closed` or `Erased`, and nothing writes them (VT-D-084).
- **Part B**: everything else.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 2 to 5, and ADR-0004, ADR-0009, ADR-0010, ADR-0013 to ADR-0018, ADR-0020 and ADR-0021.
- `main` is at `b2dbf42`. Production has 203 files (4 approved), 184 assessments, 72 cases, 7 decisions, 2 reviews, 4 comparisons and 485
  audit entries. Its audit check is clean.
- The personal columns of `customer_files` are required today, and `Person`, `Document` and `Risk` are never null.
- **Nulling those columns is not enough.** A hit has the reference of a list entry and says "same name, same date of birth": with the
  published list, that is the person. A contribution has the occupation and the volume.
- ADR-0014 warns that whoever knows the ids and the times could find the values behind an evidence hash by trying them. From the code, each
  evidence covers the id of at least one stored row that no audit entry names. Without that random id, nobody can try.
- Backups in R2 are kept for about 8 days (`marcosoria-infra`). They cannot be changed before that.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | **An analyst or a reviewer closes a file** that is `Approved`, `InReview` or `InformationRequested`: the relationship ended, or the customer never answered. A reason from a closed list: `CustomerRequest`, `NoAnswer`, `EndedByUs`. `Closed` is final | Erasing approved files directly: the period starts when the relationship ends. Reopening: a second way out of a final state |
| 2 | **The period is policy, in code, with a version,** like the risk policy: `RetentionPolicy` in Domain. Version 1 has **demo values, not legal advice**: 7 days after a rejection or a closing, 30 days after the last change of a draft. The page shows them and says that real rules ask for years | A setting for each installation: a typing error would erase too early, without a review or a test |
| 3 | A file is due when its day plus the period is today or earlier, in UTC. A submitted, approved, in-review or sent-back file is never due | Counting from the creation |
| 4 | **Nothing runs in the background.** An admin sees what is due and starts it. One request erases a few files, each with its own commit, as in ADR-0021 | A job at night: something that cannot be undone, without a person |
| 5 | **A draft can be erased at once when the customer asks for it:** nothing was decided on it. Any other file waits for its period, whoever asks | Erasing any file on request: the records of a decision have to be kept for the period |
| 6 | **An erasure removes the values and every row that describes the person:** `Person`, `Document` with its fingerprint, `Risk`, tier, points and next review date become null; assessments, runs, hits, contributions, cases, findings, decisions, reviews, comparisons and the closing are deleted | Only nulling the columns: hits lead back to the person. Deleting the file too: the entries would be about nothing |
| 7 | **What stays:** the audit entries, the empty file with its id, state, times and preparers, and one erasure record: the basis, the day that the period started, the policy version, who, when, how many rows of each kind were removed, and the ids of the removed cases, because the entries of a case do not name the file | Keeping decisions and cases "without personal data": their evidence covers the assessment id, so keeping it would open the hashes again |
| 8 | **An erasure never hides a change.** Just before it, the rows of that file are compared with the trail by the steps of the audit check. If one fails, nothing is erased and the answer says so | Erasing whatever is there: it would be the way to remove the proof of a manipulation |
| 9 | After it, the check proves for that file what still can be proven: the chain, the evidence of the erasure, that nothing is left, that the counts fit the entries, and four eyes with the kept case ids. The page says how many files were erased and that their earlier evidence cannot be compared any more | Counting them as "not checked": that count always means a problem (ADR-0018) |
| 10 | The fingerprint goes too. A person can start again after the erasure, and until then a second file for the same document is refused, as today | Keeping a hash of who was rejected: personal data without an end |

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint.
- No new packages. Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan of both parts and wait)
1. `main` is up to date at `b2dbf42` or later and the tree is clean except for this brief. Create `feat/know-erased-files`.
2. **Everything in the database that comes from a customer or describes one,** table by table and column by column, with what decision 6 does to
   it. Add logs, the memory of the api and what the browser keeps. Say what you would add to my list or leave out.
3. **The evidence hashes.** For each format, name the random id that is in it and in no row or entry after the erasure. If one has none, stop
   and say so.
4. **The model.** How `Person`, `Document` and `Risk` can be missing without a null check in every query: EF Core creates no instance of an
   optional dependent when all its columns are null. Check the current documentation, say what the additional check costs, and propose
   the mapping. A file that is not erased must still never be without them: say what guarantees it.
5. What release `b2dbf42` does with the columns as nullable but filled, and with a file that is `Closed` or `Erased`. That is the reason for
   Part A.
6. Every place that reacts to a state or shows a value of a file, in Domain, api, SQL, web, seeder and tests, and what each does with the two
   states.
7. **Decision 8:** the smallest way to run the steps of the check for one file, and what the condition under the lock (VT-D-155) must cover: an
   edit of a draft, a closing or a second admin at the same moment.
8. How the history of an erased file finds the entries of its removed cases, and what the page of such a case answers.
9. What stays on disk after PostgreSQL deletes a row or writes a null (dead rows, WAL, backups), for how long, and what we can honestly say.
10. **After a restore,** erased files are back. Which ones the page finds again by itself, and which ones it cannot.
11. Anything in this brief that contradicts an ADR, a rule file or the code. I expect several rules that say "never deleted".

## Part A — `feat/know-erased-files`
- The states `Closed` and `Erased` are known in Domain, api, SQL, web and closed lists. No filter offers them, and no command accepts them.
- The personal columns, the tier, the points and the date can be null. An erased file is shown as "Erased file" with the start of its id, never as an
  empty name. It is in no result of a name search, and its case pages answer 404 when the case is gone.
- A migration that only removes `NOT NULL`. A check in the database keeps the rule: the values are all there, or the state is `Erased`.
- Tests with rows in both states: every list, the detail, the history, each command (409) and a commit of another file.
- Decisions delta: one line. PR title: `feat: know files that are closed or erased`.

## Part B — `feat/retention-and-erasure`
### 1. Domain, storage and audit
- `FileClosure` with its rule and reason, `RetentionPolicy`, `FileErasure` with its basis: `RejectedPeriodOver`, `ClosedPeriodOver`,
  `DraftPeriodOver`, `DraftOnRequest`. One rule in Domain says whether a file can be erased now, and on which basis.
- The actions `CustomerFileClosed` and `CustomerFileErased`, each with an evidence hash over a new format with every column.
- The deletion is a port of its own, used by one use case. An architecture test proves that nothing else in production code deletes.
- The check learns closings and erasures, by decision 9.

### 2. Api
| Endpoint | Who | What |
| --- | --- | --- |
| `POST /api/v1/customer-files/{id}/closure` | Analyst, Reviewer | Body: the version and the reason |
| `GET /api/v1/retention` | Admin | The policy, how many files are due by basis, and the first ones with their day |
| `POST /api/v1/retention/erasures` | Admin | Erases the next files that are due and answers how many, how many were refused and how many are left |
| `POST /api/v1/customer-files/{id}/erasure` | Admin | Body: the version. Only a draft, on request |

### 3. Web
- **The page of a file** offers "End the relationship" to an analyst or a reviewer, with `TwoSteps`: it is final, and the data is erased after
  the period. A closed or rejected file says from which day it can be erased. The page of a draft offers the admin "Erase at the
  customer's request".
- **"Retention"**, only for the admin: the policy with its warning, what is due, and "Erase the 3 files that are due" with a confirmation that
  says that nothing brings the data back, and the progress as in "Reviews". Files that decision 8 refused are named, with a link to "Audit".
- **An erased file** says when it was erased and why, and shows its history. Nothing else.
- The lists, their filters and the numbers know both states. The header stays on one line for the admin at 1280 px.
- The privacy page explains retention and erasure in plain words, and that backups keep a copy for some more days.

### 4. Documents
- ADR-0022 "Retention and erasure": decisions 1 to 10, the table of preflight 2, the reasoning about the hashes, what stays on disk. It
  names the real periods with a link to an official source, checked on that day.
- The steps of ADR-0018, the warning of ADR-0014, "never deleted" in the rules and ADRs, the index, baseline sections 2 to 5 and 7,
  `README.md`, the decisions delta. Close VT-R-021 and say what is left of VT-R-026.
- `docs/runbooks/retention.md`: how to erase, what to do when a file is refused, and **what to do after a restore**.
- `docs/runbooks/release.md`: the release of Part A is the oldest safe rollback once a file was closed or erased, **measured**.
- `docs/runbooks/demo-data.md`: a second run of the seeder creates an erased demo customer again.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | The rule as a table: each state, basis and role, and the day before, the day and the day after the period in UTC |
| Unit | The evidence of a closing and of an erasure with pinned hashes, and that a change of any field changes them |
| Integration | **The gate.** A customer with a strong hit, a case, a decision, a review and a comparison is closed and erased. A search of every column of every table finds no value of theirs, no reference of their hits and no id of a removed row, except the case ids of the record. The audit check is clean, and a head from before the erasure still matches |
| Integration | The same for a rejected file, a draft that is too old and a draft on request |
| Integration | A file with one changed row is refused, nothing of it is removed, and the others go on |
| Integration | An erasure against an edit, a closing and a second admin at the same moment, each forced in both orders |
| Integration | The check finds: a row that was left or put back, a value that was written back, a changed record, a count that does not fit, and a file that was emptied without an erasure |
| Integration | The same document can be used again after the erasure and not before |
| Api | Each endpoint for guest, Analyst, Reviewer and Admin |
| Architecture | Only the erasure deletes |
| Rollback | The release of Part A on a database of Part B |
| Privacy | No value in a log, an address or an error, also when an erasure fails |
| Vitest and E2E | An analyst closes a file; the admin erases a draft on request; the clock of the test makes a file due, and the admin erases it; the guest; axe in both themes; 320 px |

## Acceptance
- All suites, both smokes and the format checks pass. `scripts/e2e.ps1` passes with 1, with 2 and with the default number of workers.
  Report the counts, for each part.
- Part B, with 20,000 files, 5,000 of them due: the time of one request, how long each commit holds the audit lock, the audit check after it,
  and the p95 of the lists, which stays under 300 ms.
- Part B: screenshots in `D:\dev\projects\veritier-review\brief-16`, in both themes and at 1280 and 375 px: ending a relationship, a closed
  file, a draft for the admin, "Retention" with files due, during, after and with a refused file, an erased file, a list with one, the audit
  result and the privacy page. **Stop there for the owner's review, before the documentation commit.**

## Out of scope
Exporting the data of a customer; correcting or erasing on request after a decision; holding a file for a legal reason; reopening a closed
file; erasing user accounts, which are in Entra; erasing from backups; reminders; other periods for each country.

## Commit plan
Part A:
1. `docs: add brief 16`
2. `feat: know files that are closed or erased`

Part B:
1. `feat: end the relationship with a customer`
2. `feat: erase files after their period`
3. `feat: expose retention through the api`
4. `feat: add the retention page and the end of a relationship`
5. `docs: record retention and erasure`

## PRs
Write the bodies to `.git/veritier-pr-body-16a.md` and `.git/veritier-pr-body-16b.md` from the template. Owner's commands for Part A:
```powershell
git push -u origin feat/know-erased-files
gh pr create --base main --head feat/know-erased-files --title "feat: know files that are closed or erased" --body-file .git/veritier-pr-body-16a.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/know-erased-files
```
Part B starts only when the owner says that Part A is deployed. Its commands:
```powershell
git push -u origin feat/retention-and-erasure
gh pr create --base main --head feat/retention-and-erasure --title "feat: erase files after their period" --body-file .git/veritier-pr-body-16b.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/retention-and-erasure
```

## Owner steps after Part B
1. The deploy ends with `RESULT: PASS (8/8)`. Run the `veritier` backup job by hand: an erasure cannot be undone.
2. As the admin: "Retention" shows the policy and nothing due.
3. As the admin: erase one demo draft at the customer's request.
4. As the analyst: end the relationship with one approved customer, not Grenumedran Zorurix, which stays as an open alert.
5. As the admin: run the audit check with the kept head, and keep a new one.
6. As the guest: read the erased and the closed file.
7. Seven days later: the closed file is due. Erase it, and check the trail again.

## Report back
Preflight results; test counts; the measurements; the screenshots' path; IDs assigned; deviations; anything not verified. End each part with
the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #16"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| The states `Closed` and `Erased` are known one release before they are written | Part A; applies VT-D-084 |
| An analyst or a reviewer ends the relationship with a customer, and that is final | ADR-0022 |
| The periods are versioned policy in code, with demo values | ADR-0022; replaces "configurable" in the baseline |
| An erasure empties the file and deletes every row that describes the person. The trail and one record stay | ADR-0022; changes ADR-0013, ADR-0016, ADR-0017, ADR-0020 and ADR-0021 |
| An erasure is refused when the file does not match the trail | ADR-0022; extends ADR-0018 |
| An admin starts it, and nothing runs in the background | ADR-0022; changes the baseline, section 6 |
| A draft can be erased at once on request, and no other file | ADR-0022 |
| The release of Part A is the oldest safe rollback once a file was closed or erased | `docs/runbooks/release.md`, measured |

| Risk | Mitigation |
| --- | --- |
| Backups keep erased data for about 8 days, and a restore brings it back | `docs/runbooks/retention.md`; the privacy page says it |
| Nobody is told that files are due | "Retention" shows them; reminders are out of scope |
| The reason of a decision and the tier are gone after an erasure | That is the purpose. The trail keeps who decided what and when |
| A rejected person can start again after the period and nobody notices | The new file is screened with the active list |
