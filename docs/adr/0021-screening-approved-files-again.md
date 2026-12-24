# ADR-0021: Screening approved files again

- Status: Accepted; the end of a relationship also ends an alert ([ADR-0022](0022-retention-and-erasure.md))
- Date: 2026-12-24

## Context
A customer who was clean at the approval can be on the next screening list. Publishing a list changes no past run (ADR-0012), so
nobody would notice. The audit lock is shared by every commit (ADR-0010), and nothing runs in the background (ADR-0020). A review
already leads to a new submission, case and decision, and knows the reason `NewScreeningList`.

## Decision
1. **An analyst or a reviewer compares the approved files with the active list, from "Reviews".** Publishing stays with the Admin and
   changes no file. A file waits while neither its approval nor a comparison used the active version or a later one. So a file that was
   submitted before a publication and approved after it waits too.
2. **One request compares 50 files at most** and answers how many are left, read from the database each time. The page repeats it until
   none is. Each file has its own commit, so the next run completes one that stopped. When an answer made no progress and files are
   left, the page stops and says so.
3. **Every file gets a record and an audit entry, also without news.** The record never changes. It has its own hits, and there is one
   for each assessment and list version, by a unique index.
4. **A hit is always compared with the list version of the approval,** never with the last comparison. It is known when it was a hit of
   the approved assessment and its entry has the same content: kind, names, date of birth and nationalities. Any other hit is new:

   | Kind | The reference, in the list version of the approval |
   | --- | --- |
   | `NewEntry` | Was not there |
   | `ChangedEntry` | Was there with other content, whether it was a hit or not |
   | `UnchangedEntry` | Was there with the same content and was no hit. Only another threshold or matching rule can do this |

   An entry that was removed and came back is compared in the same way, with the version of the approval.
5. **A comparison changes nothing in the file:** not its state, tier, date or version. Whoever runs it judges nothing and **does not
   become a preparer.**
6. **New hits are an alert.** While the newest comparison of an approved file has some, `NewScreeningList` is the only reason to start
   its review, also when the date has come. Without new hits that reason is refused. Nobody can dismiss a new hit without a review.
7. **An alert ends in two ways:** somebody starts the review, or a later comparison has no new hits. The second happens, for
   example, when a later list removed the entry. The earlier record and its audit entry stay.
8. **Who is no longer on the list changes nothing** until the next review. A tier is not lowered without a person.

The filters `NewHits` and `Overdue` can both have a file. The two numbers at the top of "Reviews", files that wait and files with new
hits, are not parts of one total either, and the page says so.

| Who | What |
| --- | --- |
| Everyone signed in | `GET /api/v1/reviews/screening`: the active version and the two numbers. `review-options` has the new hits of a file |
| Analyst, Reviewer (`StartReviews`) | `POST /api/v1/reviews/screening`, with the list version that the user saw. 409 `list_changed` when another one is active |

### The condition under the lock
A comparison does not change the version of the file, so the version cannot stop two people who work on one file at the same moment.
`IUnitOfWork.CommitIfAsync` takes a condition and evaluates it **after it has the audit lock, with a new read of the database.** When it
does not hold, nothing is saved. Every commit takes that lock, so nothing can change between the condition and the commit. The port
knows nothing about comparisons or reviews, and every other commit works as before. It closes two races:

| Race | Condition | When it does not hold |
| --- | --- | --- |
| A review starts, or somebody else compares the file, while a comparison is computed | The file is approved, its newest assessment is the one that was compared, and it has no comparison with this list version or a later one | Nothing is saved for that file. It is no error, and the run goes on with the next one |
| A comparison is saved while a review starts with a reason that was right before | The newest comparison is still the one that `ReviewRule` used | Nothing is saved. The answer is `invalid_fields` on the reason, and the page offers the current version |

Without it, a file in review could get a record of a comparison, and a review could say `RequestedEarly` although new hits were there.
Integration tests force both races in both orders and run the audit check after each.

### A list that is published during a run
A request uses the version that was active when it began. One that is on its way when another list is published ends with the earlier
version, and its records are right for that version. **Those files then wait for the newer one,** like all others. The next request of the
page gets 409 `list_changed`, and the run stops. The list is not locked for the time of a request: that would make the publication wait,
and the result would be the same.

### Evidence
The action `ApprovedFileScreened` has the file as its entity, `Approved` as both states, the list version and a hash over
`veritier-comparison-evidence-v1`, in the canonical form of ADR-0010. It covers every column and then every hit in the order of its
reference, with what is new about it. ADR-0018 has the steps of the check.

### Editions
`IScreeningListSource` has its editions in order, and the oldest one that is not published is offered. So a new installation publishes
`2026-12`, loads the demo data and then publishes the next one, as production did. Edition `2026-12-24` is made from `2026-12` by the
same script: 6 entries removed, 6 changed and 12 added. Two demo customers get another result: position 2 a weak hit on the new entry
`PEP-0081`, and position 12 a strong one on `SAN-0019`, which changed.

## Measurement
On 2026-12-24, on a development machine, Release build, one request after another. 20,000 files are 100 copies of the demo data, and
18,000 of them were approved. Not a load test. The test is `HundredTimesTheSeededFiles_Comparison_TimesAndLock`. In ms:

| What | p50 | p95 | Max | Count |
| --- | --- | --- | --- | --- |
| One request, 50 files | 347.8 | 471.9 | 624.0 | 360 |
| The audit lock, held by one commit | 2.7 | 6.4 | 16.3 | 18,000 |
| "Reviews" with its numbers, before the run | 12.1 | 14.5 | 37.2 | 200 |
| "Reviews" with its numbers, after the run | 9.0 | 10.9 | 13.3 | 200 |
| The filter of new hits | 8.5 | 10.5 | 17.9 | 200 |

- The whole run took 129.9 s and found 200 files with new hits. That is about 166 requests a minute, with a limit of 300. With 25 files for
  each request it would be over the limit.
- The audit check after it took 541 ms (p50) and 851 ms at most, in five runs. Its memory was not measured again (VT-R-031).

## Consequences
- Once a comparison was saved, `3d2ab1f7620987eb5891abdada7b3f1929c11cdb` is the oldest safe rollback. It does not show new hits.
  `docs/runbooks/release.md` has what was measured.
- Nobody is told that files wait (VT-R-036). "Reviews" and the message after publishing say it.
- "Decisions" does not say that a submitted file was screened with an earlier list. It waits for the comparison once it is approved
  (VT-R-037).
- A weak hit needs a whole review to be dismissed (VT-R-038).
- The records and the audit entries grow by the number of approved files with each list.

## Rejected options
- **Inside the publication:** one commit for all files would hold the audit lock.
- **A job at night:** the first background work, for something that a person starts in one click.
- **A command on the server:** a daily task of an analyst needs no access to it.
- **One long request:** it can be cut off, and nobody sees its progress.
- **A record only for files with news:** that a file was compared is what an auditor asks for.
- **A `ScreeningRun` for each comparison:** the check expects every run through its assessment, and the release before this one would
  report them.
- **Changing the run or the assessment of the approval:** the decision would lose its basis.
- **Comparing references only:** an entry that gained a date of birth can make a dismissal wrong.
- **Comparing with the last run:** an alert that nobody reviewed would be gone with the next list.
- **Raising the version of the file:** every comparison would refuse a decision or a page that did nothing wrong.
- **Starting the reviews by itself:** one person would be the preparer of all of them and could never decide on any.
- **Offering every reason:** the history would hide why.
- **Replacing the embedded edition:** the demo customers, the runbooks and the tests depend on the entries of `2026-12`.
