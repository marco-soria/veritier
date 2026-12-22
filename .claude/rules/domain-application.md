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
- Take the time from `TimeProvider` or the clock port. Never call `DateTime.UtcNow` or `DateTimeOffset.UtcNow`.
- Keep domain services deterministic: the same file, list version and policy version always give the same result. No
  I/O, randomness or culture-dependent string operations.
- Screening and risk results carry the version they used and every contribution (ADR-0003).
- Check four-eyes in Domain, even when a policy or the UI also checks it (ADR-0004).
