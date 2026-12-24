# ADR-0018: Checking the audit trail

- Status: Accepted
- Date: 2026-12-23

## Context
The trail is only worth something if somebody can check it. The steps were spread over ADR-0014, ADR-0016 and ADR-0017 and
existed only in the tests. ADR-0010 names a gap: entries removed from the end do not show in the chain alone. The api has
512 MiB, and files are created while a check runs.

## Decision
1. **The steps are pure functions in Domain,** `AuditCheck.Run`, over one snapshot. `CheckAuditTrail` loads it and runs them. The
   tests use the same code; pinned hashes and tests that tamper with a real database are the independent proof.
2. **One snapshot:** a repeatable read, read-only transaction. A write during the check is not in it, and waits for nothing.
3. **An Admin runs it, one at a time in the process.** A second one gets 409 `check_running`. The result is shown and not
   stored, and the run writes no entry.
4. **It is the second and last query that loads aggregates** (ADR-0002), because the evidence is computed from them. It reads 1,000
   rows at a time and keeps of each only what it compares.
5. **A row that cannot be read is always a failure.** SQL finds such values first, because EF Core would write them to the log.
   The groups that needed the row count it as "not checked", and blame no other row. A missing run, assessment or list is
   treated in the same way. A count of "not checked" never comes without a failure; the page does not rely on that.
6. **An unknown action still takes part in the chain,** because its hash covers the stored text. After a rollback it can come from a
   newer release, so the page says "changed, or written by a newer release".
7. **The head** is the sequence and the hash of the last entry. Kept outside the system and given to a later check, it proves that
   this entry is still in place. The page offers it only when everything matches: otherwise it would confirm a trail that
   already has a problem. The api always returns it.
8. **An answer has codes, ids and sequences, never a value.** At most 100 failures are listed, those of the kept head first.

| Who | What |
| --- | --- |
| Everyone signed in | The history of a file and its cases, `GET /api/v1/customer-files/{id}/timeline` |
| Admin (`ReadAudit`) | The whole trail, `GET /api/v1/audit/entries`, and the check, `POST /api/v1/audit/check` |

An entry says "you", "somebody else" or "the system", and the roles of that moment. **The history has no hash.** The hash covers the
user id, and almost every other field that it covers is in the answer. With a list of ids, a guest could compute the hash for each
one and learn who "somebody else" is. Only the Admin, who reads the whole trail, gets it.

The history does not depend on the check. The file of a case comes from the case, so a case that was moved is missing from the
history of its file, and the check reports it.

## The steps
This list replaces those of ADR-0014, ADR-0016 and ADR-0017. ADR-0020 added the reviews on 2026-12-24, and
ADR-0021 the comparisons and ADR-0022 the closings and erasures on the same day.

1. **Stored values.** Every value of a closed list, every country and every time can be read: `unreadable_value`.
2. **Chain.** Sequences have no gap and each entry has the hash of the one before (`chain_broken`). Each hash is the one of the stored
   fields, in the format of the entry (`entry_changed`). Only submissions, finished cases, decisions, started
   reviews, comparisons, closings and erasures have evidence (`unexpected_evidence`).
3. **Assessments.** Each one has its run, its list and an entry with its evidence, and each submission has one:
   `run_missing`, `list_missing`, `assessment_changed`, `submission_unmatched`, `assessment_missing`. The tier and the points on the
   file are those of its newest assessment: `tier_copy_differs`.
4. **Cases.** Every assessment that needs a case has one, and no other has: `case_missing`, `case_not_needed`. It belongs to the file of
   its assessment and is still stored: `case_moved`, `case_deleted`. A finished case has an entry with its evidence, and the
   other way round: `case_changed`, `case_end_unmatched`. The status, the opening, the start, the end and the outcome are those
   of its entries: `case_state_differs`, `case_opening_differs`, `case_start_differs`, `case_end_differs`,
   `case_outcome_differs`.
5. **Decisions.** Each one has an entry with its evidence, and the other way round: `decision_changed`, `decision_unmatched`. The person
   and the time are those of the entry: `decider_differs`.
6. **Reviews.** Each one has an entry with its evidence, and the other way round: `review_changed`, `review_unmatched`. The person and
   the time are those of the entry: `starter_differs`.
7. **Comparisons.** Each one has an entry with its evidence, and the other way round: `comparison_changed`, `comparison_unmatched`. The
   person and the time are those of the entry: `comparer_differs`. A comparison changes nothing in the file, so no other step uses it.
8. **Closings.** Each one has an entry with its evidence, and the other way round: `closure_changed`, `closure_unmatched`. The person and the
   time are those of the entry: `closer_differs`.
9. **Erasures.** Each record has an entry with its evidence, and the other way round: `erasure_changed`, `erasure_unmatched`. The person and the
   time are those of the entry: `eraser_differs`. The counts and the case ids fit the entries: `erasure_counts_differ`. No row and no value of the
   file is left: `erased_rows_left`, `erased_values_left`. No other file is without its values: `erasure_missing`. **Steps 3 to 8 leave an
   erased file out,** because what they compare is gone.
10. **State of the files.** It follows from the newest assessment, the decision on it, the review of it, the closing and the erasure, and
   equals the last entry: `file_state_differs`. The time of the last change is the one of the last entry that changed the file:
   `update_time_differs`. The period until the erasure starts there. The next review is the one of the last decision on
   the file, unless it was erased: `next_review_differs`. A file with entries is stored:
   `file_missing`.
11. **Preparers.** Who prepared a file or started a review of it, who submitted it and when are those of its entries: `preparers_differ`,
   `submission_differs`. A deleted preparer would let a person decide on their own work.
12. **Four eyes.** Nobody who prepared a file or worked on one of its cases decided on it later: `four_eyes_broken`. An entry of a case does
   not name the file. The link counts only when the evidence of the submission and of the finished case covers it, or the record of an
   erasure has the case; otherwise it is `four_eyes_unproven`.
13. **Kept head,** when one is given. The entry is there with the same hash: `head_missing`, `head_changed`.

A stored row accounts for one entry, so a copied entry is found too.

Before an erasure the same steps run on the rows and entries of one file. Only the link between neighbouring entries is left out there.

## What it does not prove
- A change of the personal or declared data of a file, of its creation time or of its version.
- A change of the entries of a published screening list.
- What an erased file had: its earlier evidence has nothing left to compare with (ADR-0022).
- Entries removed from the end together with their rows, or a whole chain written again, unless a head was kept where that person
  cannot change it.

## Measurement
On 2026-12-23, on a development machine: the api image of this change (Release) with 512 MiB and 4 CPUs, PostgreSQL 18 in memory, and
four clients that write and four that read, each with a pause of 20 ms. The database started with 20,000 files and 77,001 entries and
grew during the runs. The memory is the peak of the whole container. Not a load test.

| Case | Peak | Time of a check |
| --- | --- | --- |
| No check | 163 and 167 MiB | |
| One check, three runs, 20,712 to 22,637 files | 222 to 246 MiB | 1.7 to 1.9 s |
| Checks without a pause for 15 to 20 s, four runs, 24,851 to 32,387 files | 347 to 418 MiB | 1.1 to 1.5 s (median) |
| 200 files at the start, 2,154 at the end, checks without a pause | 215 MiB | 0.08 s (median) |

- Reading everything at once peaked at 501 MiB. No run was stopped for memory.
- Writes in the same run, without and with checks: 4.3 and 4.3 ms (p50), 10.6 and 7.4 ms (p95), 13.5 and 10.7 ms (p99), 21.4 and 17.6 ms at
  most. In an earlier run the slowest write went from 17.4 to 29.0 ms. Writes do not wait for a check.
- The history of a file took 8 to 13 ms in the database without an index, with 77,001 entries, and 0.12 ms with
  `ix_audit_entries_entity_id_sequence`, which takes 3 MB.

## Consequences
- An Admin finds a change made behind the back of the application, and knows what the check cannot say.
- `ReviewCase.IsNeeded` is evaluated again for old assessments. If that rule changes, it needs a version that the assessment stores;
  otherwise old files would look wrong (VT-R-028).
- The memory grows with the number of rows. With many more than measured here, the check has to be designed again.
- A new table or stored value that explains a decision needs its step here.

## Rejected options
- **Reading table by table:** a write in between would look like tampering.
- **A schedule:** it would be the first background work, for something that a person starts in one click.
- **An entry for each run:** the check would change what it checks.
- **Signing or publishing the head:** keys and a service for no MVP gain.
- **Hiding the history from guests:** they could not see what the product is about.
- **A keyed hash for the actor:** a new audit format, when leaving the hash out is enough.
