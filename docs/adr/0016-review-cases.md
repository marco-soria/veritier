# ADR-0016: Review cases

- Status: Accepted
- Date: 2026-12-23

## Context
A submitted file with a hit or an Enhanced tier needs a person. The work must be audited, must leave who did it for the
four-eyes check (ADR-0004), and must not store free text that can hold personal data. Production already had 181 submitted
files without a case, and its audit trail cannot be corrected.

## Decision
1. **One case per assessment**, opened in the commit of the submission when the run has any hit or the tier is Enhanced.
   `ReviewCase.IsNeeded` has the rule, and a unique index keeps it to one.
2. **States:** `Open → InProgress → Dismissed | Escalated`. An analyst or a reviewer starts a case. Anyone with one of
   those roles can finish it. Every transition names the version that its author saw.
3. **One request finishes it**, with a finding for every hit: `FalsePositive`, `ConfirmedMatch` or `Unclear`. A case
   without hits is finished with none.
4. **Domain derives the outcome:** `Dismissed` only when every hit is a false positive and the tier is not Enhanced.
   Everything else is `Escalated`. The outcome is stored once, in its own column, and never derived again: a later change
   of the rule must not make old cases look changed.
5. **A false positive needs a reason from a closed list**, and the reason must be true for that hit:

   | Reason | Refused as `same_value` | Refused as `not_on_the_list` |
   | --- | --- | --- |
   | `DifferentName` | The whole normalized names are equal | Never |
   | `DifferentDateOfBirth` | The run found it the same | The entry has none |
   | `DifferentNationality` | The run found one the same | The entry has none |

   When no reason is left, only `ConfirmedMatch` and `Unclear` are possible. The page says why and does not offer the rest.
6. **The case never changes the tier or the assessment.** A false positive on an Enhanced file still goes to a reviewer.
7. **The file stays `Submitted`.** The case has the state of the review, so `UnderReview` is gone from the baseline.
8. **`open-cases [--dry-run]` opens the missing cases** through a use case, one commit each, at the real time and in the
   name of a system user without roles. The exit codes are those of `seed` (ADR-0015).
9. **This release knows the values that the next one writes** and never writes them (VT-D-084): file states
   `InformationRequested`, `Approved` and `Rejected`; case states `Approved` and `Rejected`.
   [ADR-0017](0017-decisions-and-four-eyes.md) writes the first three and removes the two of the case.

**Equal names are not a score of 1.** The score is the higher of two (ADR-0012). The token alignment is also 1 when one
name only lacks a part, as "Zorvan Quillmar" and "Zorvan Quillmar Bestrane", and there the names do differ. The similarity
of the sorted texts is 1 only when they are equal, whatever the order, the case or the accents. `ScreeningRunHit.SameName`
reads that stored score, so it needs no new column and the evidence stays as it is.

**Audit.** A submission that opens a case writes its own entry and then `ReviewCaseOpened`, in one transaction.
`ReviewCaseStarted` and `ReviewCaseFinished` follow. `CommitAsync` takes one fact and then any number of others, so never
none. The audit format stays at 2.

**Evidence.** The entry of a finished case has the SHA-256 of `veritier-case-evidence-v1`, written with the rules of
ADR-0010. It covers, in this order: the ids of the case, the file and the assessment; the stored outcome; who started it
and when; who finished it and when; the number of findings; and each finding in the order of its reference, with the
reference, the finding and the reason. The state and the version are left out, because they move on.

**How to check it**, after steps 1 to 5 of [ADR-0014](0014-audit-format-2-and-evidence.md):

6. For each finished case, compute the evidence with `ReviewCaseEvidence.ComputeHash` and find the `ReviewCaseFinished`
   entry of that case with the same hash. Then the other way round.
7. Every assessment that needs a case has one, and no other has.
8. For each case, compare the state with its last entry, and the opening, the starter, the finisher and the outcome with
   the entries of those actions.

ADR-0017 adds steps 9 to 11 for decisions, and `AuditCheck` in the integration tests does all of them. The check that an Admin runs comes in Brief #12.

## Consequences
- Whoever starts or finishes a case cannot decide on it (`HasWorked`). A reviewer who starts one by mistake loses it, so
  the page warns first.
- A name, a date of birth or a nationality is never in a case, its entries or the output of the command.
- Of the 200 demo files, 70 open a case: 40 with hits and 30 Enhanced without one. Of the 15 with only weak hits, 12 can be
  dismissed. One is Enhanced, and in two the name is equal and the entry has nothing else to compare.
- A release before this one opens no cases. After a rollback, the command opens those that are missing.
- **Known limit.** A run keeps the best name of an entry, and the main name wins a tie. If the main name only has one part
  more than the customer's and another name of the same entry is equal, both score 1, the longer one is kept, and
  `DifferentName` is accepted. No name in edition `2026-12` does this. The solution is a tie-break in favour of the equal
  name, with a new `NameMatching.RuleVersion` (VT-R-025).

## Rejected options
- **One case per hit:** the same person would be reviewed several times.
- **Opening cases later, in the background:** a submitted file could be without one, and nobody would know.
- **An assignment with an owner:** a case would wait for somebody who is away.
- **Saving hit by hit:** half-finished states and an entry for each click.
- **A "dismiss" and an "escalate" action:** the wrong one would have to be refused.
- **Refusing `DifferentName` at a score of 1:** it would refuse names that do differ.
- **Free text:** it can hold personal data, and Phase 4 would have to erase it.
- **A lower tier after the review:** a second score without a policy.
- **`UnderReview` on the file:** the same state in two aggregates.
- **A migration that opens the cases:** the hashes are computed in Domain. **Opening them at every start:** a surprise.
