# ADR-0004: Four-eyes control and tamper-evident audit

- Status: Accepted
- Date: 2026-12-22

## Context
A person must not be able to approve their own work, and a later change to the history must be detectable. Sections 2
and 4 of the [baseline](../veritier-baseline.md) differ on whether analysts may approve Simplified and Standard files
they prepared. This ADR takes the stricter reading.

## Decision
- Nobody approves a file they prepared, at any tier.
- Simplified and Standard files without open cases can be approved by another analyst or by a reviewer.
- Enhanced files and escalated cases can be approved only by a reviewer who neither submitted the file nor worked its
  cases.
- [ADR-0017](0017-decisions-and-four-eyes.md) extends this to the three decisions and to every case of the file, and has the
  rule as it is enforced.
- The check runs in Domain, not only in the UI or the authorization policy.
- Audit entries are written in the same transaction as the change, protected by a trigger against UPDATE and DELETE,
  and chained with SHA-256.

## Consequences
- The demo needs at least two working accounts.
- Appending to one chain serializes audited writes. The mechanism is chosen in the first slice that writes audit
  entries.
- The chain detects tampering, but it does not prevent a database owner from rebuilding it.

## Rejected options
- **Role checks alone:** a reviewer could approve a file they prepared.
- **Audit through logs:** logs are not written in the transaction and are not protected against changes.
- **Updatable audit rows:** history could be rewritten without a trace.
