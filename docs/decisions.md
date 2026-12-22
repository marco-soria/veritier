# Decisions log

This file is append-only, and CI checks it: the version on the base branch must be an exact prefix of the new one.

- Add each delta at the end of the file, under a heading with the date and the brief.
- Take the next free ID: `VT-D-nnn` for decisions and `VT-R-nnn` for risks.
- Never edit an entry. To change one, append a new entry that names the ID it supersedes.

## 2026-12-22, Brief #01

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-001 | VeriTier is a portfolio project (not the capstone): KYC/AML onboarding for individuals, synthetic data only | Baseline §1 |
| VT-D-002 | Hexagonal architecture in one non-modular monolith: Domain, Application, Api, Adapters.Persistence, Adapters.* | ADR-0001 |
| VT-D-003 | Driving ports are use-case classes; no inbound interfaces, no mediator | ADR-0001 |
| VT-D-004 | CQRS at the port level; EF Core for commands and queries; Dapper only by ADR with a measured need | ADR-0002 |
| VT-D-005 | No broker, no outbox, no event sourcing; audit in the same transaction | ADR-0002 |
| VT-D-006 | Deterministic screening (normalized names, Jaro–Winkler in Domain), versioned synthetic lists, no DB extensions | ADR-0003 |
| VT-D-007 | Deterministic, versioned risk policy; tiers SDD/CDD/EDD; confirmed sanctions match → Rejected; PEP → EDD | ADR-0003 |
| VT-D-008 | Four-eyes: nobody approves a file they prepared; EDD and escalated cases need a reviewer who neither submitted the file nor worked its cases | ADR-0004. Resolves baseline §2 and §4 in favour of the stricter reading |
| VT-D-009 | Append-only audit with a DB trigger and a SHA-256 hash chain | ADR-0004 |
| VT-D-010 | Document numbers stored as HMAC-SHA256 + last 4 only | Baseline §6; key handling gets its ADR in Phase 2 |
| VT-D-011 | React + TypeScript SPA with Vite, MSAL React, pnpm; Node Active LTS chosen in Brief #03 | |
| VT-D-012 | Deployed walking skeleton (Briefs #01–#04 and first deploy) before any feature slice | Baseline §7 |
| VT-D-013 | Platform contract v6 in `marcosoria-infra` governs deployment; status in `docs/deployment-conventions.md` | INF-D-034 |
| VT-D-014 | Visitors are read-only guests over the shared synthetic data | ADR-0005; closes question 1 |
| VT-D-015 | Roles are Entra app roles on "VeriTier API"; guest is the absence of a role | ADR-0005; closes question 2 |
| VT-D-016 | No document uploads in the MVP; metadata only | ADR-0005; closes question 3 |
| VT-D-017 | Users are identified by Entra object id only; name and email are never stored or logged | ADR-0005 |
| VT-D-018 | `docs/decisions.md` grows only at the end; CI checks an exact prefix | Brief #01 |
| VT-D-019 | SDK pinned to 10.0.405, `latestFeature`; high and critical NuGet advisories fail the build | Brief #01 |
| VT-D-020 | `ci-gate` is the only required check; actions pinned by SHA; Dependabot monthly, ecosystems added with their files | Brief #01 |
| VT-D-021 | Claude Code is the only assistant configured; MIT license | Brief #01 |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-001 | The `roles` claim in an API access token for a self-service user of the external tenant is documented in general but not proven here | Proven with a real sign-in in Brief #03; fallback in ADR-0005 |
| VT-R-002 | A removed role keeps working until the access token expires | Accepted for the demo; stated in ADR-0005 |
| VT-R-003 | Visitor emails are real personal data in the Entra tenant | Collect no extra attributes; privacy notice in the SPA (Brief #03); delete stale guests by hand |
| VT-R-004 | While `backend` can be skipped, a green `ci-gate` does not mean a build ran | Brief #02 removes `detect` |
