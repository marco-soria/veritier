# ADR-0017: Decisions and four-eyes

- Status: Accepted
- Date: 2026-12-23

## Context
A submitted file needs a decision by somebody who did not work on it (ADR-0004). A file without a case needs one too, a
mistake in a file must be correctable, and whoever checks later must be able to prove who decided and on what.

## Decision
1. **A decision belongs to the file:** `Approve`, `Reject` or `RequestInformation`. It is a record that never changes, linked to
   the assessment it was based on. A unique index keeps it to one for each assessment.
2. **The case keeps its four states.** `Approved` and `Rejected` are gone from it, because no release wrote them.
3. **One pure function in Domain, `DecisionRule.Evaluate`,** says what a user can do with a file and why not. The command
   enforces it and `decision-options` shows it, so the page repeats no rule. The first check that fails is the answer:

   | Order | Check | Code | Status |
   | --- | --- | --- | --- |
   | 1 | The version is the current one | `stale_version` | 409 |
   | 2 | The file is `Submitted` | `not_submitted` | 409 |
   | 3 | Its case is finished, or it needs none | `case_not_finished` | 409 |
   | 4 | The user is an analyst or a reviewer | `read_only` | 403 |
   | 5 | The user did not create, edit or submit the file | `prepared_by_you` | 403 |
   | 6 | The user did not work on **any** of its cases | `worked_by_you` | 403 |
   | 7 | A reviewer, if the tier is Enhanced or the case is escalated | `needs_reviewer` | 403 |
   | 8 | Without a confirmed sanctions match, or the decision is `Reject` | `sanctions_match` | 409 |

   Checks 5 and 6 are four-eyes. They hold for the three decisions and for every role.
4. **Reasons are closed lists, and there are no notes.** `Approve` has none. `Reject`: `RiskTooHigh` or `InformationNotReliable`;
   with a confirmed sanctions match, only `ConfirmedSanctionsMatch`. `RequestInformation`: `Identity`, `Document`,
   `Residence` or `OccupationAndFunds`.
5. **An unclear finding needs a statement** that those hits are other people, before an approval. It is a boolean, stored with
   the decision, and refused where it is not needed. The page names the entries that it covers. The findings are in the case
   of the same assessment, so the record does not repeat them.
6. **The next review** is the date of the approval **in UTC** plus the months of the tier: 36, 24 or 12. A confirmed PEP is
   reviewed after 12, whatever the tier; the tier and the points do not change. In a time zone behind UTC, an approval in the
   evening counts from the next day.
7. **A request for information sends the file back.** `InformationRequested` can be edited and submitted like a draft, and an
   edit keeps the state. The new submission makes a new run, a new assessment and, if needed, a new case. Earlier ones stay.
8. **A case page never shows values that were not compared.** While the file waits for information, or when the case belongs
   to an earlier submission, the api sends no values of the customer with the case. The page shows the result of each row, the
   entry and the finding, and says why.
9. **Whoever decides sees the findings.** The section "Decision" lists them, and nobody can decide while they cannot be loaded.

**The only query that loads aggregates.** `decision-options` loads the file, its newest assessment and run, the list version and the
cases, without tracking, and returns a read model. It is the only exception to the rule of ADR-0002: a second copy of the
rule in SQL could disagree with the command. The queue does repeat one part in SQL, "the case is finished or none is needed", to
find the files; the rule still decides on each one.

**Audit.** `CustomerFileApproved`, `CustomerFileRejected` and `InformationRequested`, written with the file and the decision in one
transaction. The entry has the SHA-256 of `veritier-decision-evidence-v1`, written with the rules of ADR-0010. It covers, in this
order: the ids of the decision, the file and the assessment; the kind; the reason; the statement; who; when; the next review
date. The audit format stays at 2.

**How to check it**, after steps 1 to 8 of [ADR-0016](0016-review-cases.md):

9. For each decision, compute the evidence with `DecisionEvidence.ComputeHash` and find the entry of its action and file with the
   same hash. Then the other way round. The actor and the time of the entry are those of the decision.
10. The state of each file follows from its newest assessment and the decision on it, and equals the one in its last entry.
    Its next review date is the one of that decision, or none.
11. **Four-eyes:** nobody who created, edited or submitted a file, or started or finished one of its cases, decided on it
    later. This is proven from the trail **plus the link from a case to its file**, because an entry of a case does not name
    the file. The link counts only when the evidence of the submission and of the finished case covers it. A case that somebody
    worked on, without a link that can be verified, is a failure: it may have been moved or deleted.

`AuditCheck` in the integration tests does all eleven. The check that an Admin runs comes in Brief #12.

## Consequences
- With two analysts and one reviewer, every file can be decided if the reviewer neither prepares files nor works on cases.
- A decision cannot be undone. A rejected file is final, and its document still counts as a duplicate.
- An edit and a decision are never both valid for one version. One waits for the audit lock, and the other gets a 409.
- Whoever corrects a file becomes a preparer of it, also a reviewer.
- The queue has no index of its own. With the SQL of EF Core on PostgreSQL 18, it took at most 0.3 ms with 200 files and 1.4 ms
  with 20,000.
- Once a decision is written, `969e4bd0147b1796b6a84fa0abe9aa66f0343a99` is the oldest safe rollback
  ([release.md](../runbooks/release.md)).

## Rejected options
- **Deciding on the case:** a file without a case needs a decision too.
- **The rule in the page or only in the policy:** two copies, or a rule that the api does not enforce.
- **Checking only who submitted:** the creator or the worker of a case could approve their own work.
- **A reason to approve a confirmed sanctions match:** there is no path to approve one.
- **Scoring again after a confirmed PEP:** a second assessment without a new screening.
- **Never approving an unclear hit:** an entry without data would block its customer for ever.
- **Notes:** personal data that Phase 4 would have to erase.
- **Changing the earlier assessment or case:** the history would no longer say what was decided on.
- **Keeping a copy of the screened values to show them later:** more personal data to erase.
