# Brief #12 — Audit timeline, audit check and the Phase 3 exit gate

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-12-audit-timeline-and-check.md and execute it. Present your plan first and wait for my approval.`

## Goal
Everyone can read the history of a customer file. An Admin can read the whole audit trail and check it with one button: the
page says whether anything was changed behind the back of the application, what, and what the check cannot prove. This closes
Phase 3.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 2, 4, 5 and 7, and ADR-0002, ADR-0004, ADR-0010, ADR-0014, ADR-0016 and
  ADR-0017.
- `main` is at `934e066`. Production has 202 customer files with cases, decisions and entries of four accounts, two demo users
  and the system user.
- The eleven steps of the check exist only in the tests, in `AuditCheck.cs`. They move into the product.
- ADR-0010 names a gap: deleting entries from the **end** of the trail is not visible in the chain alone.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | The steps are pure functions in Domain over loaded rows. One use case, `CheckAuditTrail`, loads and runs them. The tests use the same code | A second copy in the tests. The pinned hashes and the tests that tamper with rows are the independent proof |
| 2 | The check reads **one snapshot** of the database (a repeatable read transaction, read-only) | Reading table by table: a write in between would look like tampering |
| 3 | It runs when an Admin asks, one at a time in the process. The result is shown and not stored | A schedule (Phase 4 has the first background work); an audit entry for each run, which would change what it checks |
| 4 | The result has the **head**: the last sequence and its hash. An Admin can keep it outside the system and give it to a later check, which then proves that this entry is still in place | Signing or publishing the head automatically: keys and a service for no MVP gain |
| 5 | A new step compares the preparers, the submitter and the time of submission of each file with its entries. A deleted preparer would let a person decide on their own work | Trusting that table |
| 6 | The timeline of a file is for everyone signed in: it has no personal data. The whole trail and the check are for the Admin | Hiding the timeline from guests, who then could not see what the product is about |
| 7 | An entry says "you", "somebody else" or "the system", and the roles that the person had. Never a user id | Names from Entra, which the application does not store |
| 8 | Sign-in stays in `sessionStorage`, so a new tab asks for it (ADR-0007). Reviewed after a remark of the owner | `localStorage`: tokens would outlive the tab, and two accounts could not be open side by side in the demo |

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint.
- No new packages. Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `934e066` or later and the tree is clean except for this brief. Create `feat/audit-timeline-and-check`.
2. What the check does today with a stored value that it cannot read, such as an unknown status or an invalid country. It must
   report it as a failure, not end with a 500.
3. Memory and time of the check with 200 and with 20,000 files, in the image with its 512 MiB limit. Decide from that whether
   the rows have to be read in parts.
4. How a file and its cases give one timeline in the order of the trail, and which index that needs.
5. Which facts no step covers, to write them down honestly. At least: the personal values of a file, the entries of a
   published list, and whoever rebuilds the whole chain.
6. Anything in this brief that contradicts an ADR, a rule file or the code.

## Tasks
### 1. The check
- Move the steps to Domain, grouped as: chain, assessments, cases, decisions, state of the files, preparers, four-eyes, head.
  Each failure has a stable code and the id of its row or its sequence, and never a value of the customer.
- The result: when it ran, how many entries, files, assessments, cases and decisions it read, each group with its number of
  failures, at most 100 failures in detail, and the head.
- A group that needs an earlier one still runs when that one fails.
- A second request while one runs is refused with a code of its own. A cancelled request stops the work.

### 2. Api
| Endpoint | Who | What |
| --- | --- | --- |
| `GET /api/v1/customer-files/{id}/timeline?after=` | Signed in | The entries of the file and of its cases, oldest first, in pages |
| `GET /api/v1/audit/entries?after=` | Admin | The whole trail, newest first, in pages |
| `POST /api/v1/audit/check` | Admin | Runs the check. Optional body: the sequence and the hash of a kept head |

- A policy of its own, `ReadAudit`.
- An entry has: sequence, time, who by decision 7, roles, action, states, versions of list and policy, the hash, and the ids to
  link to a file, a case or a list.

### 3. Web
- The file page has a section "History" in plain words: "Submitted by somebody else (Analyst)", with the time and the version
  of the list and the policy.
- "Audit" in the navigation, for an Admin only. The page has the check first and the trail below it.
- The result says in one sentence that everything matches or how many problems there are, then each group in words, never by
  colour alone, and the failures with links.
- The head can be copied. A form takes a kept head and says whether it still matches.
- The page says what the check does **not** prove (preflight 5).
- `TwoSteps` is not needed: nothing changes.

### 4. The exit gate of Phase 3
- On the seeded database, end to end: an analyst finishes a case of an Enhanced file; the same analyst is refused; a reviewer
  approves it; the history shows it; an Admin runs the check without a failure.
- By the api: whoever prepared a file is refused, and the check stays clean after every kind of decision.

### 5. Documents
- ADR-0018 "Checking the audit trail": the steps in one numbered list that replaces the three partial ones, the snapshot, the
  head, who can read what, and the limits. ADR-0002 gets the second and last exception for loading aggregates in a query.
- Baseline sections 2, 4 and 7 (Phase 3 met, with its proof), rule files, `README.md`, the decisions delta. VT-R-019 is closed.
- ADR-0007 gets the review of decision 8.
- `docs/runbooks/audit-check.md`: how the owner runs it after a restore, a rollback or a doubt, where to keep the head, and what
  to do with a failure: change nothing, take a backup, and look for the cause.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | Each step with a correct set and with one change of each kind that it must find |
| Unit | A head that matches, one that was changed, and one beyond the end because entries were deleted |
| Integration | Tampering straight in the database, one by one: an entry, its order, the last entries, a score, a tier copy, a finding, a decision, a review date, a deleted preparer, a moved case. Each gives its own code, and nothing else fails without a reason |
| Integration | Files are created, submitted and decided **while** the check runs, many times: never a false failure |
| Integration | A value that cannot be read; a second check at the same time; a cancelled one |
| Integration | The timeline: a file with two submissions and two cases, in the right order, without entries of other files |
| Api | Each endpoint for guest, Analyst, Reviewer and Admin; no user id and no value of a customer in any answer |
| Privacy | Nothing of a customer in logs, addresses or failures |
| Vitest and E2E | The history as each role; the page of the Admin with and without failures; the kept head; the gate; axe in both themes; 320 px |
| Measurement | The time and the memory of preflight 3, with the final code |

## Acceptance
- All suites, both smokes and the format checks pass. `scripts/e2e.ps1` passes three times with 2 workers and once with 1 and with
  the default. Report the counts.
- Screenshots of the history of a file with two submissions, the audit page before a check, with a clean result, with failures of
  several groups, and with a kept head that matches and one that does not, in both themes and at 1280 and 375 px, in
  `D:\dev\projects\veritier-review\brief-12`. Stop there for the owner's review, **before** the documentation commit.

## Out of scope
Repairing anything; exporting the trail; filters and search in the trail; scheduled checks and alerts; signing the head;
covering personal values with a hash (Phase 4 erases them); the review queue, screening again, retention and erasure (Phase 4).

## Commit plan
1. `docs: add brief 12`
2. `feat: check the audit trail in one snapshot`
3. `feat: expose the audit trail and the history of a file`
4. `feat: add the history section and the audit page`
5. `test: prove the Phase 3 gate on a seeded database`
6. `docs: record the audit check and the end of Phase 3`

## PR
Title: `feat: add the file history, the audit check and the Phase 3 gate`

Write the body to `.git/veritier-pr-body-12.md` from the template. Owner's commands:
```powershell
git push -u origin feat/audit-timeline-and-check
gh pr create --base main --head feat/audit-timeline-and-check --title "feat: add the file history, the audit check and the Phase 3 gate" --body-file .git/veritier-pr-body-12.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/audit-timeline-and-check
```

## Owner steps after the merge
1. The deploy ends with `RESULT: PASS (8/8)`.
2. As the admin: open "Audit" and run the check. It must end without a failure.
3. Copy the head and keep it outside the system, with its date.
4. As the analyst: create a file. As the admin: check again with the kept head. It must match, and the new head is another one.
5. As the guest: open the file that was sent back and approved, and read its history. "Audit" is not in the navigation.
6. Repeat the restore drill with `DB=veritier`: the database has three new tables with real rows.

## Report back
Preflight results; test counts; the measurement; the screenshots' path; IDs assigned; deviations; anything not verified. End with
the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #12"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| The check of the audit trail is part of the product, reads one snapshot and is run by an Admin | ADR-0018 |
| The head of the trail can be kept outside the system and proves later that no entry was removed | ADR-0018; reduces the gap named in ADR-0010 |
| The preparers and the submission data of a file are checked against its entries | ADR-0018 |
| Everyone signed in reads the history of a file; only an Admin reads the whole trail | ADR-0018 |
| `CheckAuditTrail` is the second and last query that loads aggregates | An exception to ADR-0002 |
| Sign-in stays in `sessionStorage` | ADR-0007, reviewed |
| The exit gate of Phase 3 is met | With the tests that prove it |

| Risk | Mitigation |
| --- | --- |
| The check cannot see a change of the personal values of a file or of a published list | The page and ADR-0018 say so |
| Whoever controls the database and the kept heads can rebuild the trail unseen | Keep the head where the database owner cannot change it |
