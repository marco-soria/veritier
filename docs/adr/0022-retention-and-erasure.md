# ADR-0022: Retention and erasure

- Status: Accepted
- Date: 2026-12-24

## Context
Personal data must not stay for ever, and the records of a decision must not go too early. In the EU, customer records are kept for five
years after the end of the relationship and the personal data is then deleted:
[Article 77 of Regulation (EU) 2024/1624](https://eur-lex.europa.eu/legal-content/EN/TXT/HTML/?uri=OJ:L_202401624), which applies from
10 July 2027, and until then
[Article 40 of Directive (EU) 2015/849](https://eur-lex.europa.eu/eli/dir/2015/849/oj/eng), as national law has it. Both texts were read on
2026-12-24. This demo has much shorter periods and is no legal advice.

The audit trail is append-only (ADR-0004), and ADR-0014 warns that whoever knows the ids and the times could find the values behind an
evidence hash by trying them.

## Decision
1. **An analyst or a reviewer ends the relationship** with a customer whose file is `Approved`, `InReview` or `InformationRequested`. The reason
   is from a closed list: `CustomerRequest`, `NoAnswer`, `EndedByUs`. `Closed` is final. The confirmation warns when a review ends without a decision
   and when nobody reviewed new hits. It does not refuse: a relationship can end at any time.
2. **The periods are policy in code, with a version,** like the risk policy. Version 1: 7 days after a rejection, 7 after a closing and 30 after the
   last change of a draft.
3. **A file is due when the day of its last change plus the period is today or earlier, in UTC.** In any other state it is never due.
4. **Nothing runs in the background.** An admin sees what is due on "Retention" and starts it. One request erases 25 files at most, each with
   its own commit. The answer has a cursor, and the run ends when there is none: refused files stay due.
5. **A draft can be erased at once when the customer asks for it.** Nothing was decided on it. Every other file waits for its period.
6. **An erasure removes the values and every row that describes the person.** The table below has them all.
7. **What stays** is the audit entries, the empty file (id, state, times, version, preparers) and one record of the erasure.
8. **An erasure never hides a change.** Before it, the steps of the audit check compare the rows of that file with the trail. If one fails,
   nothing is erased and the answer says so.
9. **After it, the check proves what can still be proven** (ADR-0018): the chain, the evidence of the erasure, that nothing is left, that the counts
   fit the entries, and four eyes with the kept case ids. The earlier evidence of that file cannot be compared any more, and the page says so.
10. **The fingerprint of the document goes too.** The same person can start again after the erasure and not before.

| Who | What |
| --- | --- |
| Analyst, Reviewer (`CloseFiles`) | `POST /api/v1/customer-files/{id}/closure`, with the version and the reason |
| Admin (`RunRetention`) | `GET /api/v1/retention`, `POST /api/v1/retention/erasures`, and `POST /api/v1/customer-files/{id}/erasure` for a draft on request |

### What an erasure does

| Where | What |
| --- | --- |
| `customer_files`: person, document with its fingerprint, declared data, tier, points, next review date | Null. A check in the database keeps every file whole or erased |
| `screening_runs`, `screening_run_hits`, `risk_assessments`, `risk_contributions` | Deleted. A hit and the published list lead to the person, and a contribution has the occupation |
| `review_cases`, `review_case_findings`, `customer_file_decisions`, `file_reviews`, `file_comparisons`, `file_comparison_hits`, `file_closures` | Deleted |
| `customer_file_preparers` | Stays: ids of the staff, not of the customer |
| `audit_entries` | Stay. They have no personal value |
| `file_erasures` | New: basis, the day the period started, policy version, who, when, the number of assessments, decisions, reviews and comparisons, and the ids of the removed cases, because the entries of a case do not name the file |
| `pg_stats` | Cleared or computed again, see below |
| Logs, traces | Never had a value |

The record has no number of hits or findings: that would still say something about the person, and no entry can confirm it.

### Why the hashes that stay open nothing
Each evidence covers the id of a removed row that no entry, record or answer of the api has. The ids are random (74 bits), so nobody can try
the values.

| Evidence of | Ids that are gone |
| --- | --- |
| A submission | The run and the assessment |
| A finished case | The assessment. The id of the case stays |
| A decision, a review, a comparison | Its own id and the assessment |
| A closing | Its own id |

The cursor of "Decisions" had the id of an assessment or a decision, so an address that somebody kept could have opened the evidence. It now
has a time and the id of the file. `Api_EveryAnswer_NeverHasTheIdOfARowThatAnErasureRemoves` checks every answer.

### Who else works on the file at that moment
The check runs before the audit lock. The condition under the lock (ADR-0021) is that the last entry about the file and its cases is still the one
that was checked. Every commit on a file writes an entry, so this covers an edit, a closing, a comparison and a second admin. **Direct SQL
between the check and the commit is not covered:** it writes no entry, and the erasure removes its result with the rest.

### Traces in the database
A deleted row stays in its table and indexes until a vacuum. The statistics of PostgreSQL hold values too, and `ANALYZE` leaves those of a table that
became empty as they were. So after its commits a request clears the statistics of the empty tables with `pg_clear_attribute_stats` and runs
`VACUUM (ANALYZE, INDEX_CLEANUP ON)` on the tables that it touched. By itself PostgreSQL skips the indexes when few rows are dead, and one
erasure is that case. The role of the api needs to own the tables, and it does, because it creates them.

The cleanup is outside the transactions. When it fails, the erasure is still a success, a log line without values says so, "Retention" shows it, and
the next erasure does it again. The mark compares the time of the last vacuum of each table with the newest erasure. Its limits:

- **A cleanup cannot remove dead rows that an older snapshot still sees,** such as that of an audit check or a backup, and the mark does not show it. The
  next cleanup removes them.
- **A crash can hide a pending cleanup.** If the api stops between the commit of an erasure and its cleanup while another cleanup is finishing,
  the time of that one is later than the erasure, and the mark says that all is done. The next erasure repairs it.
- **This is not wiping a disk.** Bytes can stay in the data files and in the WAL until PostgreSQL writes over them. Backups keep a copy for about 8
  days (INF-D-015 in `marcosoria-infra`), and nobody can change them.

## Measurement
On 2026-12-24, on a development machine, Release build, one request after another. 20,000 files with a true trail, 5,000 of them due: 3,000
closed, 200 closed with a hit and 1,800 drafts. Not a load test. The test is `RetentionMeasurement`. 201 requests, none refused:

| What | With the cleanup | Without |
| --- | --- | --- |
| One request of 25 files, p50, p95, max | 826, 997, 1,421 ms | 736, 982, 1,256 ms |
| The audit lock, held by one commit, p50, p95, max | 3.2, 6.3, 25.0 ms | 3.1, 6.5, 12.9 ms |
| The whole run | 169 s | 153 s |
| Dead rows afterwards | 0 | 16,632 |
| The audit check afterwards, p50, max | 491, 566 ms | 521, 610 ms |
| The slowest list afterwards, p95 | 9.1 ms | 10.1 ms |

The cleanup adds about 90 ms to a request and stays there. A run makes about 71 requests a minute, with a limit of 300.

## Consequences
- The gate of Phase 4 is `Gate_CustomerWithEveryKindOfRow_LeavesNothingThatLeadsToThem`. It takes the tables and columns to search from the
  catalog, so a table that is added later is searched too.
- Once a file was closed or erased, `44c942c3a4b5dfd9a1c3ce8a0cdde85ffb8b3ca6` is the oldest safe rollback.
  [release.md](../runbooks/release.md) has what was measured.
- **Ending a relationship ends an alert of new hits without a review** (VT-R-039). The trail keeps the comparison and the closing until the
  erasure, and only the entries after it.
- After a restore, erased data is back, and the page finds only a part of it by itself (VT-R-040). [retention.md](../runbooks/retention.md) says what
  to do.
- Neither a closing nor an erasure can be undone.
- A new table that says something about a customer has to be added to the erasure and to its cleanup. The gate fails only when the file of
  the test has a row in it.
- The audit check compares the time of the last change of a file with its last entry, because the period starts there: `update_time_differs`.

## Rejected options
- **Only nulling the columns:** the hits lead back to the person.
- **Deleting the file too:** the entries would be about nothing.
- **Keeping cases and decisions "without personal data":** their evidence covers the id of the assessment, and keeping it would open the hashes.
- **Keeping a hash of who was rejected:** personal data without an end.
- **Erasing whatever is there:** it would remove the proof of a manipulation.
- **Erasing any file on request:** the records of a decision have to be kept for their period.
- **Erasing approved files directly:** the period starts when the relationship ends.
- **Refusing to end a relationship with new hits:** a customer who leaves cannot be kept as one.
- **Periods in the settings:** a typing error would erase too early, without a review or a test.
- **A job at night:** something that cannot be undone, without a person.
- **Waiting for autovacuum:** with a few hundred files it can take months.
- **A table for pending cleanups:** PostgreSQL has the time of the last vacuum, and the next erasure closes the small gap.
