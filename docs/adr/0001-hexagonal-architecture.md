# ADR-0001: Hexagonal architecture in one monolith

- Status: Accepted
- Date: 2026-12-22

## Context
KYC depends on external systems that the MVP simulates: screening lists, identity and the clock. The design must let a
real one replace a simulated one later. There is one bounded context and one deployable application.

## Decision
- One non-modular monolith with these projects: `VeriTier.Domain`, `VeriTier.Application`, `VeriTier.Api`,
  `VeriTier.Adapters.Persistence` and other `VeriTier.Adapters.*`.
- `VeriTier.Api` is the driving adapter and the composition root.
- Dependencies point inward: adapters depend on Application and Domain, and Application depends on Domain.
- There is one use-case class per use case. Endpoints call it directly.

## Consequences
- A vendor adapter can replace a synthetic one without touching Domain or Application.
- There are more projects than in a layered application.
- Architecture tests that enforce the dependency rules are required from Brief #02.

## Rejected options
- **Vertical slices:** already shown in FinGuard.
- **Clean Architecture:** near-identical layering, but less explicit about adapters.
- **Modular monolith:** there is only one bounded context.
- **Inbound interfaces and a mediator:** ceremony when each use case has one implementation.
