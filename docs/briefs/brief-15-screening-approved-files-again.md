# Brief #15 — Screening approved files again

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-15-screening-approved-files-again.md and execute it. Present your plan first and wait for my approval.`

## Goal
A customer who was clean yesterday can be on the list of today. When a new screening list is published, somebody compares every
approved file with it. What was found is recorded for each file. A file with something new is shown in "Reviews", and a person starts
its review with the reason `NewScreeningList`.

It is the second of three slices of Phase 4. Brief #16 brings retention and erasure.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 2 to 5, and ADR-0012 to ADR-0018 and ADR-0020.
- `main` is at `3d2ab1f`. Production has list version 1 (edition `2026-12`, 240 entries), 203 files, 4 of them approved, one review and
  474 audit entries. No second edition exists.
- Release `3d2ab1f` knows the reason `NewScreeningList` and refuses it (VT-D-145).
- `ScreeningRun` belongs to an assessment today: the evidence covers both, and the check expects every run through its assessment.
- VT-R-025 has to be decided before another edition is published. Decision 8 does it.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | **An analyst or a reviewer runs it, from the web.** Publishing stays with the admin and changes no file. Nothing runs in the background (VT-D-147): the page says how many approved files were not compared with the active list yet | Inside the publication: one commit for all files would hold the audit lock. A job at night. A console command on the server: a daily task of an analyst needs no access to it |
| 2 | One request compares a **limited number of files** and says how many are left; the page repeats it until none is. Each file has its own commit, so an interrupted run is completed by the next | One long request |
| 3 | **Every file gets a record and an audit entry, also without news:** that it was compared is what an auditor asks for | Only the files with news |
| 4 | A record never changes. It has the approved assessment, the list version, the hits, how many are new, who and when. One for each assessment and list version | Changing the run or the assessment of the approval |
| 5 | **A hit is known only when a person judged that same entry:** its reference was a hit of the approved assessment, and the entry has the same content in both list versions (kind, names, date of birth, nationalities). Every other hit is new. The comparison is always with the approval, never with the last run | Comparing references only: an entry that gained a date of birth can make a dismissal wrong |
| 6 | **It changes nothing in the file:** not its state, tier, date or version. A machine found something, and a person starts the review. Who runs it judges nothing, so they **do not become a preparer** | Starting the reviews by itself: one person would be the preparer of all of them and could never decide on any |
| 7 | While the newest record of an approved file has new hits, `NewScreeningList` is the **only** reason to start its review, also when the date has come: the review keeps that date anyway. Without new hits it is refused | Offering all reasons: the history would hide why |
| 8 | **Matching rule version 2:** between names of one entry with the same score, the one with the higher sorted text wins, then the first. It closes VT-R-025. Past runs keep version 1 | Living with it: a dismissal with `DifferentName` would be accepted for an equal name |
| 9 | A person who is no longer on the list changes nothing until the next review | Lowering a tier without a person |
| 10 | The source has its editions **in order**, and the oldest one that is not published is offered. So a new installation can publish `2026-12`, load the same demo data and then publish the next one | Replacing the embedded file: the planted demo customers, the runbooks and the tests depend on the entries of `2026-12` |

An alert has one way out: the review. It ends in a new submission against the active list, so the present rules for cases and four eyes
apply. There is no shortcut to dismiss one.

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint.
- No new packages. Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `3d2ab1f` or later and the tree is clean except for this brief. Create `feat/screen-approved-files-again`.
2. **Storage.** Whether the new record owns a `ScreeningRun` or has hits of its own. Say what each option does to the evidence, to the
   check, to the queries that read runs, and to release `3d2ab1f` on that database. Recommend one.
3. **Rule version 2.** How many results change over the demo data and over `MatchingMeasurement`. It must change no score of a name,
   only which name is kept.
4. **The seeder with two versions.** It plants from the active list, and its choice depends on the number and order of the entries. A
   second run after the next edition was published must still add nothing. Propose the smallest change.
5. **The page of an approved file and `review-options`:** what they must load to name the new hits, and the race between a comparison,
   a decision and the start of a review of one file.
6. **Files that were submitted before the publication and approved after it.** By decision 1 they count as not compared. Confirm that
   nothing hides them, and say what "Decisions" shows today about the age of the list.
7. What release `3d2ab1f` does with the new audit action: history, lists, the check, a commit. Whether a part to deploy first is needed
   (VT-D-084). I expect that it is not.
8. The number of files for one request, with a measurement: a request stays under one second on the development machine.
9. Anything in this brief that contradicts an ADR, a rule file or the code.

## Tasks
### 1. Domain, storage and audit
- Rule version 2 and what decides that a hit is known, both in Domain. The table only adds, with a unique index on the assessment and
  the list version.
- The action `ApprovedFileScreened`: the file as entity, its state before and after, the list version, and an evidence hash over a new
  format with every column and every hit.
- `ReviewRule` gets the new hits as one more input. It stays the only copy of the rule.
- The check: the evidence in both directions and who and when. The state of the files, the preparers and four eyes do not change.

### 2. The next edition
- `Editions/2026-12-24.json`, with that date. It has the entries of `2026-12` except for: 6 removed, 6 changed, 12 added. A script makes it
  from the earlier edition, always the same, and a test pins its hash. The syllables are invented, as before.
- Two changes are planted for the demo, both on approved files of production:
  - `SAN-0019` (Grenumedran Zorurix) gains the nationality of the demo customer with that name: a known entry that changed, now a strong hit.
  - A new PEP entry has the name of the demo customer Blorihask Jaskihask, with another date of birth and without a nationality: a new
    weak hit.
- No entry that a demo customer was planted from is removed. Report which demo customers get another result, by reference only.

### 3. Api
| Endpoint | Who | What |
| --- | --- | --- |
| `GET /api/v1/reviews/screening` | Signed in | The active list version, how many approved files were not compared with it, and how many have new hits |
| `POST /api/v1/reviews/screening` | Analyst, Reviewer | Body: the list version that the user saw. Compares the next files; answers how many, how many with new hits, and how many are left. 409 when another version is active |

- The queue gets the status `NewHits`. `review-options` has the new hits of the file. No answer has a user id, and no log a name.

### 4. Web
- **"Reviews"** says at the top how many approved files were not compared with the active list and offers "Compare them now", with its
  progress in words. It can be left and continued. Who can only read sees the number without the button. Then it says how many files have
  new hits, with a link to that filter. A row says "New hits on list version 2", never only with a colour.
- **The page of an approved file** says when it was compared last and with which version. New hits are shown as in "Screening", with what is
  new about each: a new entry, or an entry that changed. The confirmation of the start is the present one.
- **After publishing**, the message says that the approved files were not compared yet and links to "Reviews".
- The history shows "Compared with a new list".

### 5. Documents
- ADR-0021 "Screening approved files again" (decisions 1 to 7, 9 and 10, the evidence), the tie-break in ADR-0012, the note of ADR-0016 on
  VT-R-025, the reason in ADR-0020, the steps of ADR-0018, the index, baseline sections 2 to 5 and 7, rule files, `README.md`, the decisions
  delta.
- `docs/runbooks/release.md`: what release `3d2ab1f` does on a database with comparisons and with a review that such a comparison started,
  **measured**, and which release is the oldest safe rollback from then on.
- `docs/runbooks/demo-data.md`: the numbers with both editions.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | The tie-break as a table, in both orders of the names, and that no score changes |
| Unit | Known or new as a table: the same entry; each field changed alone; a new entry; an entry that was removed; one that was removed and came back |
| Unit | `ReviewRule` with and without new hits, on the day before, the day and the day after the date |
| Unit | The evidence with a pinned hash, and that a change of any field or hit changes it |
| Integration | Publish, compare, start the review, submit, work the case, decide. The file, its tier and its date do not change until the submission |
| Integration | Several requests until none is left; one interrupted half way; two people at once: one record and one entry for each file |
| Integration | Only approved files are compared; one approved after the publication is; a third version compares again, and alerts again while nobody reviewed it |
| Integration | Who ran the comparison can decide on the file later; who started the review cannot |
| Integration | The audit check stays clean through all of it, and finds a changed hit, count, person and time, and a deleted record |
| Integration | The seeder: the same 200 customers with one edition and with two, and nothing added by a second run |
| Api | Each endpoint for guest, Analyst, Reviewer and Admin; a stale list version is a 409 |
| Rollback | Release `3d2ab1f` on this database |
| Privacy | No name of a customer or an entry in a log, an address or an error |
| Vitest and E2E | The admin publishes, the analyst compares and starts the review of one new hit, another person decides; the guest; axe in both themes; 320 px |

## Acceptance
- All suites, both smokes and the format checks pass. `scripts/e2e.ps1` passes with 1, with 2 and with the default number of workers.
  Report the counts.
- With 20,000 files, 18,000 of them approved: the time of one request and of the whole run, the time that each commit holds the audit lock,
  and the p95 of "Reviews" with its numbers at the top, which stays under 300 ms.
- Screenshots in `D:\dev\projects\veritier-review\brief-15`, in both themes and at 1280 and 375 px: "Reviews" before, during and after the
  comparison; the filter of new hits; a file with a new entry and one with a changed entry; a file without news; the message after
  publishing. **Stop there for the owner's review, before the documentation commit.**

## Out of scope
Retention and erasure (Brief #16); submitted files, which a person still decides on; a new list for rejected files; notifications; dismissing
a new hit without a review; starting several reviews at once; uploading a list; changing the threshold.

## Commit plan
1. `docs: add brief 15`
2. `feat: prefer the equal name between names with one score`
3. `feat: compare approved files with a new list`
4. `feat: offer the next edition of the screening list`
5. `feat: expose the comparison through the api`
6. `feat: show and run the comparison in the web app`
7. `docs: record the screening of approved files`

## PR
Write the body to `.git/veritier-pr-body-15.md` from the template. Owner's commands:
```powershell
git push -u origin feat/screen-approved-files-again
gh pr create --base main --head feat/screen-approved-files-again --title "feat: screen approved files again on a new list" --body-file .git/veritier-pr-body-15.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/screen-approved-files-again
```

## Owner steps after the merge
1. The deploy ends with `RESULT: PASS (8/8)`. Run the `veritier` backup job by hand: a publication cannot be undone.
2. As the admin: publish edition `2026-12-24`. It becomes version 2.
3. As the analyst: "Reviews" says that 4 approved files were not compared. Compare them. Two have new hits.
4. As the analyst: open both files, start the review of Blorihask Jaskihask and submit it. Work its case.
5. As the reviewer: decide on it.
6. As the admin: run the audit check with the kept head, and keep a new one.
7. As the guest: read "Reviews" and the history.

## Report back
Preflight results; test counts; the measurements; the screenshots' path; IDs assigned; deviations; anything not verified. End with the
Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #15"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| Approved files are compared with a new list by an analyst or a reviewer, in short requests, with a record and an audit entry for each file | ADR-0021 |
| A hit is new unless the approval was based on the same reference with the same content | ADR-0021 |
| A comparison changes nothing in the file, and who runs it is not a preparer | ADR-0021; extends ADR-0004 |
| New hits make `NewScreeningList` the only reason of a review | Changes ADR-0020 |
| Matching rule version 2: between equal scores the higher sorted text wins | ADR-0012; closes VT-R-025 |
| The source has its editions in order, and the oldest one that is not published is offered | Changes ADR-0012 |
| Which release is the oldest safe rollback | `docs/runbooks/release.md`, measured |

| Risk | Mitigation |
| --- | --- |
| Nobody is told that a list was published and files wait for the comparison | "Reviews" and the message after publishing say it |
| A file that was submitted before a publication is decided with hits of the earlier list | It counts as not compared once it is approved |
| A weak hit needs a whole review to be dismissed | The threshold and the number of new hits are measured |
