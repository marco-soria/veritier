# Brief #02 — Backend skeleton

How to run it (Windows, PowerShell 7, repo root, branch `feat/backend-skeleton`):
`Read docs/briefs/brief-02-backend-skeleton.md and execute it. Present your plan first and wait for my approval.`

## Goal
A .NET 10 backend that starts under Aspire, migrates its own PostgreSQL database, authenticates Entra or development
tokens, answers `/health`, `/alive`, `/api/v1/version` and `/api/v1/me`, and publishes a Compose file. The rules in
`AGENTS.md` become tests. There are no customer, screening or case features yet.

## Context
- Read `AGENTS.md`, ADRs 0001, 0002 and 0005, and `docs/deployment-conventions.md` first. This brief covers contract
  rows 1, 3–6, 8 and 13, and the api side of rows 7, 9 and 15.
- `main` is at Brief #01: build settings, CI with a skippable `backend` job, no solution.
- FinGuard (`marco-soria/finguard`, public) solved many of these pieces. Files worth reading are named in the tasks.
  Adapt them; do not bring over tenancy, Wolverine, Dapper, CORS, Azure or AI code.
- Entra has the roles `Analyst`, `Reviewer` and `Admin`. A real sign-in is proven in Brief #03; this brief uses test
  tokens and the development issuer.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | **No ServiceDefaults project.** Telemetry, health endpoints and logging live in `VeriTier.Api/Hosting/` | A shared project for one service. It would also hold ASP.NET types outside Api, which `AGENTS.md` forbids |
| 2 | Projects: `VeriTier.Domain`, `VeriTier.Application`, `VeriTier.Api`, `VeriTier.Adapters.Persistence`, `VeriTier.AppHost` | Empty projects for screening, clock or identity adapters. `TimeProvider` is the clock port; other adapters arrive with their first use |
| 3 | One small real use case, `GetMyAccess`, behind `GET /api/v1/me` | A sample entity to delete later; an endpoint with its own logic |
| 4 | The first migration is empty. It proves startup migration, the lock and the history table | Designing customer or audit tables now (Phase 2) |
| 5 | `EFCore.NamingConventions` (snake_case) from the first migration, because it also names the columns of the migrations history table and is awkward to add later. Tables go in the `public` schema | Default PascalCase names (quoted identifiers in the audit trigger SQL); a custom schema for one context |
| 6 | Plain Npgsql and EF Core registration in the adapter | `Aspire.Npgsql.EntityFrameworkCore.PostgreSQL` (hosting concerns inside the adapter for little gain) |
| 7 | Architecture tests read assembly references and project files with plain reflection and XML | ArchUnitNET now (add it when a rule needs type-level checks) |
| 8 | JSON logs through the built-in console formatter, chosen in `appsettings.json`; `simple` only in Development | Serilog (one more dependency) |
| 9 | `ASPNETCORE_FORWARDEDHEADERS_ENABLED`, which Aspire adds on publish, is removed from the Compose service. The app adds the forwarded-headers middleware once, with explicit networks | Keeping both (the platform switch clears the trusted lists and runs the middleware twice) |
| 10 | Aspire pinned to **17.0.1** everywhere, the version FinGuard and the machine's Aspire CLI use. Report a newer patch, do not adopt it | A second Aspire CLI version on the same machine |
| 11 | `ci-gate` fails on a skipped job too, and `detect` is removed | Leaving VT-R-004 open |

## Environment rules
- Never push, open PRs, change GitHub settings, or call any cloud, VPS, Dokploy, Tailscale, Entra, DNS or R2 endpoint.
- No tenant or client ids, secrets or personal data in code, tests, logs, docs or the report. Placeholders only.
- Stable packages on the .NET 10 line. An 11.x package that pulls .NET 11 abstractions into net10.0 is not acceptable.
- Run Aspire only through `scripts/dev-session.ps1` once task 8 has created it.

## Preflight (report each result, then present the plan and wait)
1. `git switch main; git pull --ff-only`, clean tree except this brief, then branch `feat/backend-skeleton`.
2. `dotnet --version` is 10.0.405; Docker is running; `aspire --version` is 17.0.1.
3. Resolve every package version on NuGet with a link. Values known on 2026-12-22, to confirm:

   | Package | Expected |
   | --- | --- |
   | `Aspire.Hosting.AppHost`, `.Dotnet`, `.PostgreSQL`, `.Docker`, `.Testing` | 17.0.1 |
   | EF Core, `Microsoft.EntityFrameworkCore.Relational`, `.Design`, `JwtBearer`, `Mvc.Testing`, `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`, `dotnet-ef` | 10.0.16 |
   | `Npgsql.EntityFrameworkCore.PostgreSQL` | 10.0.4 |
   | `EFCore.NamingConventions` | 10.0.1 |
   | OpenTelemetry hosting, ASP.NET Core, Http, Runtime, OTLP exporter | 1.21.0 |
   | `xunit.v3` | 4.0.3 |
   | `Testcontainers.PostgreSql` | 4.17.0 |
   | `Microsoft.Extensions.TimeProvider.Testing` | latest 10.x |
4. Security pins FinGuard needed: `Microsoft.Bcl.Cryptography` 10.0.16 and `YamlDotNet` 18.1.2. Add each one only if
   `dotnet nuget why` shows a lower version here.
5. The digest of `postgres:18-trixie` for Testcontainers (Debian, like the platform's image, so collation matches).

## Tasks
### 1. Solution and packages
- `VeriTier.slnx`, the five projects under `src/backend/` and four test projects under `tests/`: `VeriTier.UnitTests`,
  `VeriTier.ArchitectureTests`, `VeriTier.Api.IntegrationTests`, `VeriTier.AppHost.Tests`. Do not create empty classes.
- `tests/Directory.Build.props` imports the root file and sets `OutputType` Exe (xUnit v3).
- `global.json`: add `"test": { "runner": "Microsoft.Testing.Platform" }`.
- Versions in `Directory.Packages.props`, grouped, with the date they were resolved.
- `.config/dotnet-tools.json` with `dotnet-ef`. Dependabot: add `nuget` (monthly, minor and patch grouped, no majors).

### 2. Domain and Application
- Domain: enum `Role` (`Analyst`, `Reviewer`, `Admin`) and `Actor` (user id as a non-empty `Guid`, set of roles,
  `IsGuest` true when the set is empty). ADR-0004's check runs in Domain, so the actor belongs there.
- Application: use case `GetMyAccess`, which takes an `Actor` and returns `MyAccess(UserId, Roles, IsGuest)` with roles in
  a fixed order, and `AddApplication()` for registration.
- `Result` and `Error` are not needed yet. They arrive with the first command.

### 3. Persistence adapter
- `VeriTierDbContext` (no entities), snake_case, sensitive data logging off, Npgsql error detail off.
- `AddPersistence(connectionString)` registers one `NpgsqlDataSource`, the context and a database health check. A missing
  `ConnectionStrings:veritier` stops the start, and the message names the key, never the value.
- `MigrateDatabaseAsync(IServiceProvider, CancellationToken)`: take a session-level PostgreSQL advisory lock on its own
  connection, migrate, release it in `finally`. Bound the wait for the lock to 60 seconds, then fail the start.
  Reference: FinGuard `src/backend/FinGuard.Api/Persistence/ModuleMigrations.cs`.
- Empty migration `InitialCreate`, and an `IDesignTimeDbContextFactory` so `dotnet ef` does not start the Api.

### 4. Api
Pipeline order: forwarded headers, exception handler, status code pages, authentication, rate limiter, authorization,
endpoints. The database is migrated before the app listens.

- **Authentication** (`Security/`). With `Authentication:Schemes:Bearer:Authority` set: JWT bearer against that authority
  in every environment, audience from `Authentication:Schemes:Bearer:Audience`, issuer and keys from its metadata,
  `MapInboundClaims = false`. Without it: Development uses the development issuer and any other environment fails to
  start. Reject whitespace or control characters in both values. Reference: FinGuard `DevAuth/AuthenticationSetup.cs`.
- **Policy `SignedIn`**: authenticated, `scp` contains `access_as_user`, `oid` is a valid GUID. It is also the fallback
  policy. A token with roles but no scope (an application token) gets 403.
- **Role mapping** in one class: `roles` claims to `Role`, exact names, unknown values ignored, no role means guest. It
  returns the Domain `Actor`. No other class reads claims.
- **Development sign-in**: `POST /dev/token` with `{ "user": "analyst" }` for `analyst`, `analyst2`, `reviewer`, `admin`
  and `guest`. Fixed synthetic object ids; `oid`, `scp` and `roles` claims shaped like Entra's; random signing key per
  process; one hour. It is mapped only in Development without an authority.
- **Endpoints**: `GET /api/v1/me` (`SignedIn`, `no-store`) calls `GetMyAccess`. `GET /api/v1/version` (anonymous,
  `no-store`) returns only `{ "sha" }` from assembly metadata set by `-p:VeriTierSha`, which must be 40 lowercase hex
  characters or `dev`. `/health` checks the database and `/alive` does not; both are anonymous, not rate limited,
  `no-store`, and return the status word only.
- **Errors**: `AddProblemDetails` with a trace id and one `IExceptionHandler`. Status 500 gives a fixed title. Log the
  exception type and trace id, never the exception object or its message.
- **Rate limits**: a global fixed window per user (`oid`) or per client IP when anonymous. Limits come from
  `RateLimiting` in `appsettings.json` and are validated on start: signed in 120 per minute, anonymous 20; Development
  1200 and 300. A rejection is a 429 ProblemDetails with `Retry-After`; log the partition kind only.
- **Body limit**: Kestrel `MaxRequestBodySize` of 64 KB, server header off. There are no uploads (VT-D-016).
- **Forwarded headers**: `X-Forwarded-For` and `X-Forwarded-Proto`, `ForwardLimit = 1`, trusting only
  `ForwardedHeaders:KnownNetworks` (CIDR list). When it is empty, trust loopback only. A bad value stops the start.
- **Logs and telemetry**: JSON console outside Development. `Microsoft.AspNetCore`, `Microsoft.EntityFrameworkCore` and
  `Npgsql` at Warning. OpenTelemetry traces and metrics, with the OTLP exporter only when `OTEL_EXPORTER_OTLP_ENDPOINT` is
  set. Health requests are not traced.

### 5. AppHost
- `Microsoft.NET.Sdk` with explicit Aspire packages and `AddDotnetProject` by path (`AddProject` is deprecated in Aspire 17).
- Run mode: PostgreSQL 18 with a data volume and database `veritier`, then the api, which waits for it. Pass the Entra
  authority and audience only when `Entra:TenantId` is in the AppHost secret store.
- Publish mode: `AddDockerComposeEnvironment("compose")`, dashboard off, subnet `10.91.0.0/24`, one service `api`
  (`web` joins in Brief #03): `Production`, port 8080 exposed inside the network only, connection string from
  `${VERITIER_DB_CONNECTION_STRING}`, authority and audience built from `ENTRA_TENANT_ID`, `ENTRA_TENANT_SUBDOMAIN` and
  `ENTRA_API_CLIENT_ID`, `ForwardedHeaders__KnownNetworks` set to the subnet, restart `unless-stopped`.
- `scripts/compose-publish.ps1` writes `deploy/compose/docker-compose.yaml`, which is committed.
  `deploy/compose/.env.example` has every variable with a placeholder and `Timeout=5` in the connection string.
  Reference: FinGuard `AppHost.cs` (compose part only) and `scripts/compose-publish.ps1`.

### 6. Checkpoint
After tasks 1–5 build and `/health` answers under Aspire, stop and report: what runs, deviations and open questions.
Continue when I approve.

### 7. CI
- Remove `detect`; `backend` always runs. `ci-gate` fails when any needed job is `failure`, `cancelled` or `skipped`.
- Port FinGuard's `scripts/check-vulnerable-packages.ps1` and its Pester tests. Run the guard after `dotnet restore` and
  the Pester tests in `hygiene`.
- In `hygiene`: `docker compose --env-file deploy/compose/.env.example -f deploy/compose/docker-compose.yaml config -q`.

### 8. Session script and documents
- `scripts/dev-session.ps1`: port FinGuard's `-Snapshot`, `-StartAspire`, `-Report` and `-Stop`, without the AI and Entra
  switches, and with VeriTier names. It never stops anything from the baseline and never removes volumes.
- `AGENTS.md`:
  - Layout: add `VeriTier.AppHost`, `scripts/` and `deploy/compose/`.
  - Commands: build, test, `dev-session.ps1`, `compose-publish.ps1`, `dotnet ef`.
  - Replace the Close-out rule with: "Close every session with a Close-out block: tests run and counts, what changed,
    deviations, "Still running: none", and the owner's commands: `git push`, `gh pr create`, and after the merge
    `git switch main`, `git pull --ff-only`, `git branch -D <branch>`."
- `docs/git-workflow.md`: the same after-merge commands. `-D` is needed because a squash merge leaves the branch unmerged
  for Git; run it only after the PR shows as merged.
- `.claude/rules/api.md` and `testing.md`: add only what the code now fixes (role mapping class, how to get a test token,
  the anonymous allow-list).
- ADR-0006 "Deployment shape and request trust": Compose from the AppHost, external database, migrations at startup under
  the lock, two proxies with explicit trusted networks, no ServiceDefaults project. Add it to the index.
- `docs/deployment-conventions.md`: fill the rows covered here. Rows that still need `web` say "api done".
- `README.md`: status and how to run it locally.
- `docs/decisions.md`: append the delta at the end of this brief.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | `Actor` (guest, empty id refused); `GetMyAccess`; role mapping table (each role, several roles, unknown value, wrong case, none); CIDR parsing; `Retry-After` rounding |
| Architecture | Domain references only the BCL; Application only Domain; adapters never reference each other or Api; EF Core and Npgsql only in Adapters.Persistence; ASP.NET only in Api. Checked in assemblies **and** project files, because the compiler drops unused references. One test fails if a listed assembly has no types, so no rule passes on nothing |
| Integration: persistence (Testcontainers) | A new database gets the history table with snake_case columns; a second start is a no-op; two concurrent starts both succeed; a start waits while another session holds the lock and fails after the limit (use a short limit in the test) |
| API | `/health` 200, then 503 with the database stopped while `/alive` stays 200; `/version` has exactly one property; a bad SHA fails the build; ProblemDetails for 401, 403, 404, 413, 429 and 500 |
| API: identity | `/me` anonymous 401; garbage token 401; wrong issuer, audience or expired 401; no scope 403; no or malformed `oid` 403; guest, analyst and two-role tokens return the right access. Use a local signing key in place of Entra metadata |
| API: environment | Production without an authority or connection string does not start; `/dev/token` is 404 in Production, and in Development with an authority |
| API: endpoint policy | Enumerates every endpoint and fails on one without an explicit policy or `AllowAnonymous`. Anonymous endpoints must equal the allow-list `/health`, `/alive`, `/api/v1/version`, plus `/dev/token` in Development |
| API: request trust | An untrusted peer's `X-Forwarded-For` is ignored; from a trusted network only the last entry counts; spoofed entries do not change the rate-limit partition |
| Privacy | In Production configuration, send a synthetic name, email, document number and birth date in token claims, query string, headers and a JSON body, and throw an exception carrying them from a test-only endpoint. None may appear in captured logs, console JSON, trace tags or responses. A control test logs a value on purpose and proves the detector finds it |
| AppHost | Publish model: only `api`, no database container, dashboard off, no host ports, subnet `10.91.0.0/24`, no `ASPNETCORE_FORWARDEDHEADERS_ENABLED`; the committed Compose file matches those facts |
| Scripts | Pester for the vulnerability guard, including its fail-closed cases |

`TestServer` ignores Kestrel limits, so the 413 test needs a real Kestrel host (`WebApplicationFactory.UseKestrel`).

## Acceptance
- Build with 0 warnings, `dotnet format --verify-no-changes` clean, all tests green (report counts per project).
- Under Aspire: `/health` 200, a development token for each identity, and `/api/v1/me` correct for each.
- Running `scripts/compose-publish.ps1` twice leaves no diff.
- The vulnerability guard ends with `RESULT: PASS`.
- `ci-gate` depends on `hygiene` and `backend`, and neither can be skipped.
- No tenant ids, client ids or secrets in the diff.

## Out of scope
SPA, `web` container, nginx, `runtime-config.json` and real Entra sign-in (Brief #03); api image settings, Compose smoke,
`images.yml` and memory (Brief #04); OpenAPI, `Result`, role policies beyond `SignedIn`, audit table, seed tool and any
customer feature (Phase 2).

## Commit plan
1. `docs: add brief 02`
2. `build: add the solution, projects and package versions`
3. `feat: add the actor, the access use case and the persistence adapter`
4. `feat: add the api host with authentication, limits and health endpoints`
5. `feat: add the Aspire AppHost and the Compose publish target`
6. `test: add architecture, integration and privacy tests`
7. `ci: always build the backend and guard vulnerable packages`
8. `docs: record the backend skeleton decisions`

Tests may go with the code they prove instead of commit 6.

## PR
Title: `feat: add the backend skeleton with health, identity and Compose publishing`

Write the body to `.git/veritier-pr-body.md` from the template. Owner's commands:
```powershell
git push -u origin feat/backend-skeleton
gh pr create --base main --head feat/backend-skeleton --title "feat: add the backend skeleton with health, identity and Compose publishing" --body-file .git/veritier-pr-body.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/backend-skeleton
```

## Report back
Preflight results with version links; checkpoint report; test counts per project; the generated Compose file; guard
output; IDs assigned; deviations; anything not verified. End with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under "2026-12-22, Brief #02", with the date of the session)
| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-022 | No ServiceDefaults project; hosting concerns live in Api | ADR-0006 |
| VT-D-023 | Compose is published from the AppHost with an external database; forwarded headers are trusted only from explicit networks and handled once | ADR-0006 |
| VT-D-024 | snake_case names from the first migration (`EFCore.NamingConventions`), tables in `public` | |
| VT-D-025 | Callers need the `access_as_user` scope and an `oid`; application tokens are refused | ADR-0005 |
| VT-D-026 | Development sign-in issues tokens shaped like Entra's; it exists only in Development without an authority | |
| VT-D-027 | Rate limits per user or client IP (120 and 20 per minute) and a 64 KB body limit | |
| VT-D-028 | Aspire 17.0.1, the same version as the machine's CLI and FinGuard | |
| VT-D-029 | `ci-gate` also fails on skipped jobs; `detect` is removed | Closes VT-R-004 |
| VT-D-030 | The Close-out block includes the after-merge commands | |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-005 | Rate-limit counters live in one process; more replicas multiply the limit | One replica on the VPS |
| VT-R-006 | `EFCore.NamingConventions` is a community package and can lag behind EF Core majors | Check it before any EF Core major; explicit names are the fallback |
