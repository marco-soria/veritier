# AGENTS.md — VeriTier

Shared instructions for AI coding agents. Path-specific rules live in `.claude/rules/`. Anything that can be enforced is
enforced by tests, analyzers or CI, not by this file.

## What VeriTier is
A KYC/AML onboarding workbench for individual customers: capture, screening against synthetic lists, deterministic risk
scoring, due-diligence tier, cases, four-eyes decisions and an append-only audit trail. Portfolio project, synthetic data
only. Scope and domain rules: `docs/veritier-baseline.md`. Current state: the last delta of `docs/decisions.md`.

## Working rules
- Present a plan first and wait for approval. Report deviations from the brief before acting on them.
- Never push, open PRs, run deploy workflows, change GitHub settings or call cloud/VPS/Dokploy/Tailscale/Entra/DNS/R2.
  The owner does.
- Close every session with a Close-out block: tests run and counts, what changed, deviations, "Still running: none",
  and the owner's commands: `git push`, `gh pr create`, and after the merge `git switch main`, `git pull --ff-only`,
  `git branch -D <branch>`.
- `docs/decisions.md` is append-only: new entries go at the end (CI checks it). IDs: `VT-D-nnn` (decisions), `VT-R-nnn`
  (risks); take the next free one.
- English only in the repository. Conventional Commits. pnpm only (never npm, yarn, npx or pnpm dlx).
- Stable packages only unless an ADR accepts a preview; report version checks with links.
- ADRs in `docs/adr/` are binding. If a task contradicts one, stop and ask.

## Layout
- `src/backend/VeriTier.{Domain,Application,Api,Adapters.*,AppHost}`, `src/frontend/veritier-web`,
  `tests/VeriTier.*Tests`
- Synthetic screening lists: `src/backend/VeriTier.Adapters.ScreeningLists/Editions/`, made by
  `scripts/new-screening-edition.ps1`. A released edition never changes
- `scripts/`, `deploy/compose/` (generated Compose file and `.env.example`)
- `docs/adr/`, `docs/api/openapi.json` (generated), `docs/architecture/overview.md`, `docs/briefs/`, `docs/decisions.md`,
  `docs/deployment-conventions.md`, `docs/git-workflow.md`, `docs/images/` (generated), `docs/release-notes/`,
  `docs/testing/manual-smoke.md`

## Commands
- Build: `dotnet build`. Test: `dotnet test` (needs Docker). Format: `dotnet format --verify-no-changes`.
- Run: `pwsh scripts/dev-session.ps1 -Snapshot`, then `-StartAspire`; finish with `-Stop`.
  Agents never start Aspire another way.
- Frontend, in `src/frontend/veritier-web`: `pnpm install --frozen-lockfile`, then `pnpm format:check`, `pnpm lint`,
  `pnpm test`, `pnpm build`.
- E2E: `pwsh scripts/e2e.ps1`. Web image: `pwsh scripts/web-image-smoke.ps1`. Both need Docker, the installed frontend
  packages and, once per machine, `pnpm exec playwright install chromium`.
- Demo: `pwsh scripts/demo.ps1` starts a throwaway environment with a fixed story on port 5173, and Enter ends it. With `-Screenshots` it runs
  the Playwright project `readme`, writes the pictures of the README and ends. CI does not run it: do it before each release and after a change of
  a page that the README shows.
- Icons: after a change of `public/favicon.svg`, `node scripts/render-icons.mjs`.
- Compose smoke: `pwsh scripts/compose-smoke.ps1` builds both images and checks them in the published Compose file. It
  needs Docker.
- Demo data: `dotnet VeriTier.Api.dll seed [--dry-run]`, see `docs/runbooks/demo-data.md`. Missing cases:
  `open-cases [--dry-run]`, see `docs/runbooks/open-cases.md`. Agents run neither in production.
- After a change of an endpoint or an answer, write `docs/api/openapi.json` again:
  `dotnet test --project tests/VeriTier.Api.IntegrationTests --explicit only --filter-method VeriTier.Api.IntegrationTests.ApiDescriptionTests.Write`
- After an AppHost change: `pwsh scripts/compose-publish.ps1`, and commit the generated file.
- New migration: `dotnet tool restore`, then
  `dotnet ef migrations add <Name> --project src/backend/VeriTier.Adapters.Persistence`.

## Privacy rules (enforced by tests where possible)
- No personal data (names, document numbers, dates of birth, addresses, nationality, emails) in logs, traces,
  exceptions, URLs, query strings or snapshots. A capturing-logger test runs Production configuration and fails if a
  seeded personal value appears in log output.
- Synthetic data only; seed data is generated, never copied from real people or real lists.
- Signed-in users are identified by their Entra object id. Never store or log their name or email.
- Every endpoint has an explicit authorization policy; a test enumerates endpoints and fails on any without one.
- Audit entries are append-only: no update or delete path in code, and a database trigger rejects UPDATE and DELETE.

## Architecture rules (architecture tests)
- Domain references nothing beyond the BCL.
- Application references Domain only and takes no packages, so Api registers the use cases. It defines the driven ports
  it needs (repositories, query ports, clock, screening list source, audit trail, unit of work).
- Adapters reference Application and Domain; no adapter references another adapter; composition only in
  `VeriTier.Api` (Program.cs and its extension methods).
- No EF Core types outside Adapters.Persistence; no ASP.NET types outside Api.
- Commands change state only through aggregates and repository ports; queries never load aggregates. The only two
  exceptions load them without tracking: `decision-options` (ADR-0017) and `CheckAuditTrail` (ADR-0018).
- Dapper only in Adapters.Persistence and only for queries listed in an ADR.
- No mediator, message broker, event sourcing or microservices.

## Deployment readiness (see docs/deployment-conventions.md)
- Do not add host ports, Traefik labels or `dokploy-network` to the generated compose.
- Every configuration value comes from the environment; add it to `deploy/compose/.env.example` in the same PR.
- Keep `/health`, `/alive`, `/version.json` and `/api/v1/version` working; the compose smoke must stay green.

## Definition of done
Tests for the slice written and green, no new warnings, ADR added or updated if a decision changed, decisions delta
appended, status table in `docs/deployment-conventions.md` current.
