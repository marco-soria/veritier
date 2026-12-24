# ADR-0002: CQRS at the port level with EF Core, and no messaging

- Status: Accepted; two queries load aggregates, `decision-options`
  ([ADR-0017](0017-decisions-and-four-eyes.md)) and the audit check ([ADR-0018](0018-checking-the-audit-trail.md)), and no others
- Date: 2026-12-22

## Context
Commands need aggregates that protect their rules. Screens need flat data that does not match those aggregates. All
side effects happen in one process and one database.

## Decision
- Commands use repository ports and aggregates.
- Queries use query ports that return read models, implemented as EF Core `AsNoTracking` projections.
- Side effects, audit entries included, are written in the same transaction as the change that causes them.
- There is one PostgreSQL database, with no extensions. Migrations run at startup under an advisory lock.

## Consequences
- Screens do not couple to aggregates.
- There is one mapping style to learn and maintain.
- Using Dapper for a query needs an ADR with a measurement that shows the need.

## Rejected options
- **Dapper reads by default:** a second mapping style without a measured need.
- **One model for reads and writes:** couples screens to aggregates.
- **A broker or an outbox:** there is no consumer in another process.
- **Event sourcing:** the audit trail already records state changes, and nothing needs to rebuild state from events.
