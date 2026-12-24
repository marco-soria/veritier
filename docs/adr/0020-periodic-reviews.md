# ADR-0020: Periodic reviews

- Status: Accepted
- Date: 2026-12-24

## Context
An approval gives the date of the next review (ADR-0017), and nothing used it. A file that was sent back can already be corrected and
submitted again, with a new run, assessment and case. A review can use the same path. In production nothing is due before December 2027,
and times are never invented (ADR-0015), so a review must also be able to start early.

## Decision
1. **Starting a review moves the file from `Approved` to `InReview`.** There it can be edited and submitted like a file that was sent back,
   and it goes through screening, scoring, a case if needed, and a decision again.
2. **Submitting without a change is allowed.** It says that the data was checked. The list and the policy can be newer, so the result can
   differ.
3. **A review is a record that never changes:** the file, the assessment that it reviews, the reason, the date on which it was due, who
   and when. There is one for each assessment at most.
4. **The reason comes from a closed list.** From the due date on it is `Due`, and only that. Before it: `CircumstancesChanged` or
   `RequestedEarly`. `NewScreeningList` was known and refused at first, so that the release of Brief #15 could write it (VT-D-084).
   **Since [ADR-0021](0021-screening-approved-files-again.md) it is the only reason while the newest comparison of the file has new hits,**
   also from the due date on, and it is refused otherwise.
5. **An analyst or a reviewer starts it, becomes a preparer and never decides on that file again,** also not after a later approval.
6. **The tier stays until the new submission, and the date until the new decision.** The page says that they are from the earlier
   approval. Any decision ends the earlier date: an approval gives a new one, and a rejection and a request for information give none.
7. **A review cannot be cancelled.** A mistake ends by submitting the same data.
8. **Nothing runs in the background.** A file is due when its date is today or earlier, in UTC; the queue compares dates when somebody
   reads it. The code `Overdue` includes today, so its label is "Due or overdue".
9. **A rejection after a review is final,** like any other.

`ReviewRule` is the only copy of who can start a review, when and why. The command enforces it, and `review-options` shows it.

| Who | What |
| --- | --- |
| Everyone signed in | The queue, `GET /api/v1/reviews` and `POST /api/v1/reviews/search`, and `GET /api/v1/customer-files/{id}/review-options` |
| Analyst, Reviewer (`StartReviews`) | `POST /api/v1/customer-files/{id}/reviews`, with the version and the reason |

### The queue
- It has approved files and files in review. **After a new submission or a request for information during a review, the file is not in it
  any more:** it is in "Decisions" or in "Customer files", and the page says so.
- It searches, filters and counts as in ADR-0019. The filters are the tier and the status: `Overdue`, `Within90Days` (tomorrow to 90 days
  from today), `Later`, `InReview` and, since ADR-0021, `NewHits`, which says nothing about the date.
- **The order is by due date,** so the cursor is a date and an id, `yyyy-MM-dd_<id>`. It is a position, as in ADR-0019: any date and id
  give an answer, and any other text is a 400.
- The first page has `nextDueOn` only when no approved file with this name and tier is due.

### A file without a decider
Preparers add up over the years. An Enhanced file, an escalated case or a confirmed PEP needs a reviewer, and the reviewer who started
the review cannot be that one. The confirmation says before the start that another reviewer has to decide, when the earlier assessment
was Enhanced or had a confirmed PEP; otherwise it says that this can happen. **The way out is another account with the role Reviewer.**
Production has two. The page does not say this, because whoever reads it cannot create accounts.

### Evidence
The action `ReviewStarted` has the file as its entity, both states and a hash over `veritier-review-evidence-v1`, in the canonical form of
ADR-0010: the id, the file, the assessment, the reason, the due date, who and when. That is every column. ADR-0018 has the steps of the
check.

## Measurement
On 2026-12-24, on a development machine, Release build, one request after another, 200 for each row. 20,000 files are 100 copies of the
demo data, and 18,000 of them were approved or in review. Not a load test. The highest p95 of four runs, each with
other filters, in ms, with a target of 300. `SeededMeasurement` keeps two of the four:

| First page and total | Next page | Filters | Name | Name and filters |
| --- | --- | --- | --- | --- |
| 11.5 | 7.5 | 12.0 | 128.9 | 111.5 |

So the queue has no index of its own.

## Consequences
- Once a review was started, `9cda9038245b7d9e3c9a97785a80ae93e7fc9d6b` is the oldest safe rollback. Reviews wait there until the newer
  release returns. `docs/runbooks/release.md` has what was measured.
- Nobody is told that a file is due (VT-R-035). The queue starts with the earliest date.
- The history of a file is longer, and few people may be left to decide on an old one (VT-R-034).
- Retention (Brief #16) counts from a rejection after a review as from any other.

## Rejected options
- **Reusing `InformationRequested`:** nobody asked for anything, and the history would say something false.
- **A flag beside `Approved`:** two states to keep equal.
- **Only an audit entry:** the reason would have no place.
- **A reason as free text:** it can hold personal data (VT-D-116).
- **Letting the reviewer who starts it decide:** one person would do both.
- **Clearing the tier and the date at the start:** the queue would lose what is late.
- **A way to cancel:** a second way out of the state.
- **A job at midnight that changes states:** background work for a comparison of dates.
