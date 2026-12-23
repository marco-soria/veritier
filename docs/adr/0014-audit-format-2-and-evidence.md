# ADR-0014: Audit format 2 and evidence

- Status: Accepted; finished cases have evidence of their own in [ADR-0016](0016-review-cases.md)
- Date: 2026-12-23

## Context
The baseline asks for the policy and list version in the audit entry. The chain of ADR-0010 also says nothing about the
tables that explain a decision: a changed score would go unseen. ADR-0010 requires a new format for a new field, and an
older release must still be able to write after a rollback.

## Decision
**Format 2.** Every new entry has the fields of format 1 and then the list version, the policy version and an evidence
hash, each of them optional. The first line of its canonical form is `veritier-audit-v2`.
- The column `format` has the default 1, so older entries and those of an older release verify as format 1.
- Both formats share one chain, in any order.
- An entry of format 1 has none of the new fields. One that is given a value later does not verify.

**Evidence.** The entry of a submission stores the SHA-256 of the canonical form `veritier-evidence-v1`, with the rules of
ADR-0010 for the text. It covers, in this order:
- the run: its id, file id, list id, list version, rule version, threshold and time;
- the number of hits, and each hit in the order of its reference: reference, name index, both scores and the two
  corroborations;
- the assessment: its id, file id, run id, policy version, points, tier, time and rules;
- the number of contributions, and each one in order: position, factor, value, causes and points.

The ids tie the evidence to one file, so a good assessment cannot be moved to another. A new field needs a new version.

**How to check it.**
1. Verify the chain as in ADR-0010, with the format of each entry.
2. For each assessment, load it with its run and compute the evidence again with `AssessmentEvidence.ComputeHash`.
3. Find an audit entry whose entity is the file of the assessment and whose evidence hash is the same. Without one, the
   run or the assessment was changed.
4. For each entry with the action `CustomerFileSubmitted`, find its assessment in the same way. Without one, it was changed
   or deleted. Select by the action: since ADR-0016 the entry of a finished case has an evidence hash too.
5. For each submitted file, compare its tier and points with its newest assessment.

ADR-0016 adds steps 6 to 8 for cases. `AuditCheck` in the integration tests does all of them. The check that an admin can
run comes in Phase 3.

## Consequences
- A score, a hit, a point, a rule or a tier that changes in the run or the assessment no longer matches the trail.
- `customer_files` keeps a copy of the tier and the points, which the evidence hash does not cover. Changing only that
  copy leaves the chain and the evidence intact, and the list and the detail would show the wrong tier. The check in
  Phase 3 must therefore also compare the copy with the newest assessment (step 5).
- The evidence has references to the list and not its entries, so it does not show a change in a published list.
- Whoever can rebuild the whole chain can also replace the evidence, as ADR-0010 says.
- The entry holds no name, date of birth, country or document. The evidence is made of few possible values, so its hash
  is not a secret: whoever knows the ids and the times could find the values by trying them. Phase 4 has to consider that
  when it erases a file.
- The release of VT-D-084 was run on 2026-12-23 on a database of this one, after submissions. It read the submitted file,
  refused to edit it with a 409, and created and edited others. The chain verified with its entries of format 1 after
  those of format 2, and again after this release had added more.

## Rejected options
- **The versions without the evidence:** a changed score would go unseen.
- **Rewriting the old entries in format 2:** the triggers forbid it, and it would prove nothing about them.
- **A second chain for assessments:** two chains to verify and a second lock.
- **A hash of the customer file too:** it would need the personal values that Phase 4 erases.
