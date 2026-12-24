# ADR-0010: Appending to the audit chain

- Status: Accepted; new entries use format 2 of [ADR-0014](0014-audit-format-2-and-evidence.md), and one commit can
  append several entries ([ADR-0016](0016-review-cases.md)); [ADR-0018](0018-checking-the-audit-trail.md) checks the chain
- Date: 2026-12-22

## Context
ADR-0004 asks for audit entries in the transaction of the change, protected by triggers and chained with SHA-256. It
leaves open how entries are appended when several requests save at the same time.

## Decision
- `IUnitOfWork.CommitAsync` takes the audit fact as a parameter, so no change can be saved without one.
- A commit opens a Read Committed transaction, takes a transaction-level advisory lock, reads the last entry in a separate
  statement, inserts the next one and saves. The lock comes before any row lock, so two commits cannot deadlock.
- Sequences start at 1 and have no gaps. The previous hash is unique, so the chain cannot fork.
- Each entry stores the previous entry's hash and its own. The first previous hash is 32 zero bytes.
- The hash is SHA-256 over the canonical form, computed in Domain: UTF-8 text with the line `veritier-audit-v1`, then one
  line per field in a fixed order. A value is written as `length:value`, and no value as `-`. The `length` counts UTF-8
  bytes, not characters. A new field needs a new format version.
- Times are cut to microseconds before hashing, because PostgreSQL keeps no more.
- Triggers reject UPDATE, DELETE and TRUNCATE.

## Consequences
- Audited writes run one at a time, so transactions must stay short.
- An entry has the time at which its use case started. When requests wait for the lock, a later sequence can have a
  slightly earlier time; the sequence is the order.
- A commit reads only the sequence and the hash of the last entry, so a release tolerates entries written by a newer one.
- A database owner can drop the triggers or rebuild the whole chain. The chain does not prevent that.
- Deleting entries from the end is not visible in the chain alone. A head that was kept outside the system shows it
  (ADR-0018).

## Rejected options
- **A trigger that computes the hash:** the logic would be outside Domain and its unit tests.
- **Serializable transactions with retries:** every use case would have to be safe to repeat.
- **A separate audit call in each use case:** one could be forgotten.
- **Storing only the previous hash:** a change to the last entry would go unseen until the next one.
