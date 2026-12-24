---
paths:
  - "src/backend/VeriTier.Domain/**"
  - "src/backend/VeriTier.Application/**"
---

# Domain and Application

The dependency rules are in `AGENTS.md`; the reasons are in ADR-0001 and ADR-0003.

- Write one use-case class per use case. Endpoints call it directly, so do not add an inbound interface for it.
- Declare a port next to the use cases that need it, in Application, and name it after the need, not the technology.
- Return a Result for expected failures (validation, a refused transition, a four-eyes refusal). Throw only for bugs and
  infrastructure faults.
- Hold personal values in classes, never in records: a record's `ToString()` prints every member.
- Give an invalid field a code from `FieldCodes`, never text or the value. Closed lists match by exact name.
- Cut every stored time with `StoredTime.Cut`, so an answer equals the next read.
- Pass an `AuditFact` to `IUnitOfWork.CommitAsync` for every change, and one more for each other aggregate that changes in
  the same commit (ADR-0010, ADR-0016).
- A change that can change a name score, or which name of an entry is kept, raises `NameMatching.RuleVersion` and updates ADR-0012.
- A change to a weight, a band or a rule raises `RiskPolicy.Version` and updates ADR-0013.
- A new field in an audit entry or in the evidence needs a new format version (ADR-0010, ADR-0014).
- `AuditCheck` is the only copy of the steps of ADR-0018. A failure has a code, an id or a sequence, never a value. A step that cannot
  check a row counts it, and some step has a failure for the cause.
- A new table or stored value that explains a decision needs a step in `AuditCheck`. A change to `ReviewCase.IsNeeded` needs a
  version first (VT-R-028).
- Names on a screening list are personal data too: a fault of the source is reported by reference, never by name.
- Take the time from `TimeProvider` or the clock port. Never call `DateTime.UtcNow` or `DateTimeOffset.UtcNow`.
- Keep domain services deterministic: the same file, list version and policy version always give the same result. No
  I/O, randomness or culture-dependent string operations.
- Screening and risk results carry the version they used and every contribution (ADR-0003).
- A person never chooses the outcome of a case: Domain derives it and stores it once (ADR-0016).
- Whether two names are equal is `ScreeningRunHit.SameName`, never a score of 1 (ADR-0016).
- `DecisionRule` is the only place that says who can decide what, with four-eyes in it (ADR-0004, ADR-0017). A policy or the
  page may check less, never something else.
- `ReviewRule` is the only place that says who can start a periodic review, when and with which reason (ADR-0020). Days are counted in
  UTC, with its `DaysUntil`.
- `FileComparison` is the only place that says what is new about a hit, always against the list version of the approval (ADR-0021). A
  comparison never changes the file and never makes a preparer.
- When the version of an aggregate cannot show that something changed meanwhile, use `IUnitOfWork.CommitIfAsync`. Its condition reads
  the database after the audit lock is taken (ADR-0021).
- `ErasureRule` is the only place that says whether a file can be erased and on which basis, and `FileClosure` whether a relationship can end
  (ADR-0022). A change to a period raises `RetentionPolicy.Version`.
- The person, the document and the declared data of an erased file throw when they are read. Look at the state first.
- `CustomerFile.IsEditable` says whether a file can be edited and submitted, never `Status == Draft`.
