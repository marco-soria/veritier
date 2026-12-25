# VeriTier

VeriTier is a KYC/AML onboarding workbench for individual customers. It screens each customer against a sanctions and PEP list, explains the
risk score, needs a second person for every decision, and keeps an audit trail that shows tampering.

> **All data is synthetic.** VeriTier uses no real customers and no real sanctions or PEP lists. It is a portfolio project, not a compliance
> product, and gives no legal advice.

**Live demo:** <https://veritier.marcosoria.dev>. Anybody who signs up reads everything as a guest and changes nothing. To do the work
yourself, [try it locally](#try-it).

**Videos:** [product demo](https://youtu.be/6Rk56-dBqlk) and [technical deep dive](https://youtu.be/mGJ_oduoIG4).

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/customer-files-dark.png">
  <img alt="The page Customer files as an analyst sees it: the links of the header, the button New file, the filters by name, status and tier, and the first files with their status, tier and dates" src="docs/images/customer-files-light.png" width="100%">
</picture>

## Status

| Phase | State | Scope | Briefs | ADRs |
| --- | --- | --- | --- | --- |
| 0 | Done | Scope, domain rules and the first decisions | [01](docs/briefs/brief-01-repo-hygiene.md) | [0001](docs/adr/0001-hexagonal-architecture.md) to [0005](docs/adr/0005-identity-roles-and-demo-access.md) |
| 1 | Done | A walking skeleton in production: api, web app, sign-in, images, deploy | [02](docs/briefs/brief-02-backend-skeleton.md) to [04](docs/briefs/brief-04-images-and-compose-smoke.md) | [0006](docs/adr/0006-deployment-shape-and-request-trust.md) to [0008](docs/adr/0008-build-once-and-publish-by-digest.md) |
| 2 | Done | Customer files, screening, risk score and tier, demo data | [05](docs/briefs/brief-05-customer-files-and-audit.md) to [09](docs/briefs/brief-09-demo-data-and-phase-gate.md) | [0009](docs/adr/0009-document-fingerprints.md) to [0015](docs/adr/0015-demo-data.md) |
| 3 | Done | Cases, decisions by a second person, the audit check, search | [10](docs/briefs/brief-10-review-cases.md) to [13](docs/briefs/brief-13-finding-files.md) | [0016](docs/adr/0016-review-cases.md) to [0019](docs/adr/0019-finding-files.md) |
| 4 | Done | Periodic reviews, comparison with a new list, retention and erasure | [14](docs/briefs/brief-14-periodic-reviews.md) to [16](docs/briefs/brief-16-retention-and-erasure.md) | [0020](docs/adr/0020-periodic-reviews.md) to [0022](docs/adr/0022-retention-and-erasure.md) |
| 5 | Done | API description, short outages, this README, videos, release `v1.0.0` | [17](docs/briefs/brief-17-api-description-and-short-outages.md), [18](docs/briefs/brief-18-readme-demo-and-release.md) | [0023](docs/adr/0023-description-of-the-api.md) to [0026](docs/adr/0026-short-outages.md) |

All ADRs are in [their index](docs/adr/README.md).

## Screenshots

These and the one above come from the [demo environment](#try-it), not from production. **Its older dates are invented**, so that some files are already due.
Taken on 2026-12-24 with `pwsh scripts/demo.ps1 -Screenshots`.

**The tier, explained.** 50 points alone would be Standard, and the strong hit makes it Enhanced.

| Light | Dark |
| --- | --- |
| ![Tier Enhanced with 50 points: 15 for the monthly volume and 35 for a strong hit. Below, the hit SAN-0042 with score 0.9789, corroborated by the same date of birth](docs/images/assessment-light.png) | ![The same explanation of the tier in the dark theme](docs/images/assessment-dark.png) |

**A case.** The customer stands beside the entry of the list, with the answer of the analyst.

| Light | Dark |
| --- | --- |
| ![Customer Dravomund Sundovask beside the entry Dravomund Sunduvask: same date of birth, Peru against Colombia. Finding: another person, because of a different nationality](docs/images/case-light.png) | ![The same comparison in the dark theme](docs/images/case-dark.png) |

**The history of a file.** An analyst prepared it, and the reviewer who is signed in approved it.

| Light | Dark |
| --- | --- |
| ![Six entries: created, submitted, case opened, started and finished by somebody else with the role Analyst, and approved by you with the role Reviewer](docs/images/decision-light.png) | ![The same history in the dark theme](docs/images/decision-dark.png) |

**A new screening list.** 2 of the 12 approved files have new hits and need a review.

| Light | Dark |
| --- | --- |
| ![The comparison is complete: 12 approved files compared, 2 with new hits. Both files are listed below and need a review](docs/images/new-list-light.png) | ![The same result of the comparison in the dark theme](docs/images/new-list-dark.png) |

**The audit check.** It compares the whole trail with the rest of the database.

| Light | Dark |
| --- | --- |
| ![Everything matches. 492 entries and 201 files were checked, and none of the twelve groups has a problem](docs/images/audit-light.png) | ![The same result of the audit check in the dark theme](docs/images/audit-dark.png) |

## How it works

1. **Capture.** An analyst writes down who the customer is, one identity document and what the customer declares about work and money. A
   customer has to be 18 or older. The document number is never stored: only a keyed hash, which finds duplicates, and its last 4 characters
   ([ADR-0009](docs/adr/0009-document-fingerprints.md)).
2. **Screening.** Submitting compares the name with every entry of the active list. A score of 0.88 or more is a hit. It is strong when the
   date of birth or the nationality matches too, and weak otherwise ([ADR-0012](docs/adr/0012-name-matching-and-screening-lists.md)).
3. **Score and tier.** Eight factors add points. Below 30 is Simplified, 30 to 59 Standard, and 60 or more Enhanced. A strong hit, a declared
   politically exposed person or a country of high risk is always Enhanced. Every point and rule is stored, and the numbers are demo values
   ([ADR-0013](docs/adr/0013-risk-policy-and-submission.md)).
4. **Case.** Any hit or an Enhanced tier opens one. An analyst or a reviewer says what each hit is. Only false positives on a file that is not
   Enhanced dismiss the case; everything else goes to a reviewer ([ADR-0016](docs/adr/0016-review-cases.md)).
5. **Decision by a second person.** Whoever prepared the file or worked on any of its cases is refused, whatever their role. An Enhanced file
   or an escalated case needs a reviewer. A confirmed sanctions match can only be rejected
   ([ADR-0017](docs/adr/0017-decisions-and-four-eyes.md)).
6. **Periodic review and new lists.** An approved file is due again after 36, 24 or 12 months, by tier
   ([ADR-0020](docs/adr/0020-periodic-reviews.md)). When the list changes, the approved files are compared with it, 50 for each request, and
   one with new hits needs a review ([ADR-0021](docs/adr/0021-screening-approved-files-again.md)).
7. **Retention.** An admin erases what is due: 7 days after a rejection or the end of the relationship, and 30 days after the last change of a
   draft. The values and every row that describes the person go. The empty file and its audit entries stay
   ([ADR-0022](docs/adr/0022-retention-and-erasure.md)).
8. **Audit.** Every change writes its entry in the same transaction, and each entry has the hash of the one before it
   ([ADR-0010](docs/adr/0010-appending-to-the-audit-chain.md)). An admin compares the whole trail with the rest of the database. A hash that was
   kept outside the system also shows whether entries were removed from the end ([ADR-0018](docs/adr/0018-checking-the-audit-trail.md)).

## Architecture at a glance

```mermaid
flowchart TB
  Browser(["Browser"]) --> Proxy["Shared Traefik, TLS<br/>(VPS only)"] --> Web["web: nginx<br/>React SPA, /api"] --> Endpoints
  Browser -. "sign-in" .-> Entra["Entra External ID"]
  Endpoints -. "checks tokens" .-> Entra
  subgraph Hexagon["api: .NET 10, one process"]
    Endpoints["VeriTier.Api<br/>endpoints and commands"] --> UseCases["Application<br/>use cases and ports"]
    Demo["Adapters.DemoData<br/>command seed"] --> UseCases
    UseCases --> Domain["Domain<br/>rules, policies, audit chain"]
    Persistence["Adapters.Persistence<br/>EF Core"] -. "implements ports" .-> UseCases
    Lists["Adapters.ScreeningLists<br/>synthetic editions"] -. "implements ports" .-> UseCases
  end
  Persistence --> DB[("PostgreSQL 18<br/>one database")]
```

- **Hexagonal, one process.** A real list provider would replace one adapter and leave the rules alone ([ADR-0001](docs/adr/0001-hexagonal-architecture.md)).
- **Commands use aggregates, queries return read models,** both with EF Core, without a mediator or a broker ([ADR-0002](docs/adr/0002-cqrs-with-ef-core-and-no-messaging.md)).
- **Matching and scoring are plain, versioned code in Domain,** so every result can be explained and repeated ([ADR-0003](docs/adr/0003-deterministic-screening-and-risk-scoring.md)).
- **A repeated write is refused** by versions and unique keys, without an idempotency key ([ADR-0025](docs/adr/0025-repeating-a-request.md)).
- **When the database is away,** the api says so within seconds. The web app repeats reads and never a write ([ADR-0026](docs/adr/0026-short-outages.md)).

More diagrams: [architecture overview](docs/architecture/overview.md).

## What to look at in the code

| What it proves | Where |
| --- | --- |
| Four eyes is one pure function. The command enforces it, and the page asks the same function what to offer | [`DecisionRule.cs`](src/backend/VeriTier.Domain/Decisions/DecisionRule.cs) |
| No change is saved without its audit entry: one commit writes both, in one transaction | [`UnitOfWork.cs`](src/backend/VeriTier.Adapters.Persistence/UnitOfWork.cs) |
| The check of the trail is pure code over one snapshot | [`AuditCheck.cs`](src/backend/VeriTier.Domain/Audit/AuditCheck.cs) |
| The build fails when a layer refers to something that it must not know | [`DependencyRulesTests.cs`](tests/VeriTier.ArchitectureTests/DependencyRulesTests.cs) |
| After an erasure, a search of the whole database finds no value of the customer | [`ErasureTests.cs`](tests/VeriTier.Api.IntegrationTests/ErasureTests.cs) |
| A connection that breaks during a commit leaves the file with its entry, or neither | [`OutageTests.cs`](tests/VeriTier.Api.IntegrationTests/OutageTests.cs) |
| The images that passed the smoke test are the ones that are published and deployed | [`images.yml`](.github/workflows/images.yml) |

## Try it

You need the .NET SDK 10.0.405 or a later 10.0 one, Docker, PowerShell 7, Node 26 and pnpm 12.

```powershell
pnpm --dir src/frontend/veritier-web install --frozen-lockfile   # once
pwsh scripts/demo.ps1
```

It starts a throwaway environment at <http://localhost:5173> with 200 customer files, the same ones every time. Enter ends it and removes everything.
Sign in by choosing one of five identities:

1. As **Analyst**, select "New file" and create a customer:

   | Field | Value |
   | --- | --- |
   | Given name, family name | Dravomund, Sundovask |
   | Date of birth | 1965-09-18 |
   | Nationality, country of residence, issuing country | Peru |
   | Document | Passport, `VID-2026-A1` |
   | Occupation, volume, source of funds | Salaried employee, 5,000 to 19,999, Salary |
   | Politically exposed | No |

2. Submit the file. It has 50 points, a strong hit on `SAN-0042` and the tier Enhanced.
3. Open the case and start it. Answer "Another person" because of a "Different nationality", and finish it. Back on the file, you cannot decide.
4. Sign out, sign in as **Reviewer**, open the file and approve it. "History" shows both people.
5. Sign in as **Admin**, open "Audit" and run the check: "Everything matches."

### For development

This way keeps your data between starts. It also needs the Aspire CLI 17.0.1.

```powershell
pwsh scripts/dev-session.ps1 -Snapshot      # note what is already running
pwsh scripts/dev-session.ps1 -StartAspire   # prints the dashboard address
pwsh scripts/dev-session.ps1 -Stop
```

The first start on an empty database logs one harmless EF Core error about the missing migrations history table.

## Sign-in and privacy

- Production signs in with Entra External ID. The roles Analyst, Reviewer and Admin come from the token, and an account without one is a
  read-only guest ([ADR-0005](docs/adr/0005-identity-roles-and-demo-access.md)).
- On a development machine you choose an identity and need no account. For Entra there, see the [setup](docs/runbooks/entra-setup.md).
- VeriTier knows its users by their Entra object id. It never stores or logs their name or email.
- No name, date of birth or document goes to a log, a trace or an address. A name that somebody searches travels in the body of the request
  ([ADR-0019](docs/adr/0019-finding-files.md)).

## API

[`docs/api/openapi.json`](docs/api/openapi.json) describes every endpoint: who may call it, what it answers and the codes of its errors. The
integration tests compare it with every answer that they receive ([ADR-0023](docs/adr/0023-description-of-the-api.md)).

| Group, under `/api/v1` | For |
| --- | --- |
| `customer-files` | Create, edit, submit, find, decide, review, close and erase a file; its explanation and history |
| `cases` | Find, start and finish cases |
| `decisions` | The files that wait for a decision or have one |
| `reviews` | The queue of reviews, and the comparison with a new list |
| `retention` | What is due, and the erasure |
| `audit` | The whole trail and its check |
| `screening-lists`, `risk-policy` | What a result was based on |
| `me`, `version` | The caller, and the commit that is running |

- **Errors** are `application/problem+json` with a `title`, a `status` and a `traceId`. An expected failure also has a stable `code`, such as
  `prepared_by_you`. Invalid fields come together, each with a code. A submitted value is never repeated.
- **Limits:** 300 requests a minute for each signed-in user, 20 for each anonymous address, and 64 KB for a body. In Development: 1,200 and 300.

With Aspire running, Scalar shows the api at <http://localhost:5217/scalar>. This copies a token for it that is valid for an hour. The users are
`analyst`, `analyst2`, `reviewer`, `admin` and `guest`:

```powershell
(Invoke-RestMethod http://localhost:5217/dev/token -Method Post -ContentType application/json -Body '{ "user": "analyst" }').accessToken | Set-Clipboard
```

## Deployment

- **Where:** two containers, `web` and `api`, on a shared VPS behind Traefik. Neither publishes a port, and PostgreSQL belongs to the platform.
  The [conventions](docs/deployment-conventions.md) have the state of every requirement.
- **CI/CD:** a green commit on `main` builds both images once, tests them in the published Compose file, pushes them with the commit SHA as the tag
  and deploys them. The deploy ends by checking that the site runs that SHA ([ADR-0008](docs/adr/0008-build-once-and-publish-by-digest.md)).
- **Rollback:** deploy an earlier SHA. The [release runbook](docs/runbooks/release.md) says how far back is safe, and why.
- **Backups and monitoring:** a backup job, a check that the newest one is fresh, a restore drill and an uptime monitor. After a restore, the
  [audit check](docs/runbooks/audit-check.md) runs with a kept head.

## Quality

Counted on 2026-12-24.

| Suite | Command | Tests |
| --- | --- | --- |
| Unit | `dotnet test --project tests/VeriTier.UnitTests` | 850 |
| Architecture | `dotnet test --project tests/VeriTier.ArchitectureTests` | 35 |
| Published Compose file | `dotnet test --project tests/VeriTier.AppHost.Tests` | 4 |
| Integration, on PostgreSQL | `dotnet test --project tests/VeriTier.Api.IntegrationTests` | 513 |
| Web app | `pnpm --dir src/frontend/veritier-web test` | 734 |
| End to end, with the real api | `pwsh scripts/e2e.ps1` | 83 |
| Web image, with a mocked Entra | `pwsh scripts/web-image-smoke.ps1` | 7 in the browser, and checks of headers, routes and logs |
| Both images in the published Compose file | `pwsh scripts/compose-smoke.ps1` | A list of checks |

`dotnet test` runs the first four. All but the unit, architecture and web app tests need Docker. The browser tests need this once per machine:
`pnpm --dir src/frontend/veritier-web exec playwright install chromium`.

What the guards prevent:
- An endpoint without an explicit authorization policy, or an answer that the API document does not have.
- A personal value in the log of the api in its Production configuration.
- A write that has an effect twice when the same request is sent again.
- A page with an accessibility problem that axe finds, in either theme, or one that scrolls sideways at 320 px.

## Repository map

```text
src/backend/
  VeriTier.Domain                  rules, risk policy, name matching, audit chain and its check
  VeriTier.Application             use cases and the ports they need
  VeriTier.Api                     endpoints, sign-in, limits, composition
  VeriTier.Adapters.Persistence    EF Core and PostgreSQL
  VeriTier.Adapters.ScreeningLists synthetic list editions
  VeriTier.Adapters.DemoData       the 200 invented customers
  VeriTier.AppHost                 Aspire: local start and the Compose file
src/frontend/veritier-web          React app, nginx image, end-to-end tests
tests/                             unit, architecture, integration and AppHost tests
scripts/                           demo, development session, end-to-end tests, smokes
deploy/compose/                    generated Compose file and .env.example
docs/                              ADRs, briefs, decisions, runbooks, API document
```

## Working with AI agents

- The code was written with Claude Code from [briefs](docs/briefs/). Each brief is one branch, with a plan that the owner approves before any change.
- [`AGENTS.md`](AGENTS.md) and `.claude/rules/` hold the rules. The [ADRs](docs/adr/README.md) are binding: an agent stops and asks when a task
  contradicts one.
- What can be checked is checked by tests, analyzers or CI, not by the instructions.
- Agents commit locally. The owner reviews, pushes, merges and deploys. The [decisions log](docs/decisions.md) only grows.

## Limits

- The lists, the customers and two countries are invented. The weights and periods are demo values that nobody calibrated.
- There are no document uploads, no identity verification and no notes in free text.
- Nothing runs in the background and nobody gets a reminder: a person starts reviews, comparisons and erasures.
- An initial instead of a first name often misses the entry, and names in other alphabets are not transliterated
  ([ADR-0012](docs/adr/0012-name-matching-and-screening-lists.md)).
- Whoever controls the database can write the whole trail again. Only a hash that was kept elsewhere shows it.
- The limits of requests are counted in one process, so the api runs as one instance.

## Documentation

- [Baseline](docs/veritier-baseline.md): scope, domain rules and roadmap
- [Architecture overview](docs/architecture/overview.md) and [decision records](docs/adr/README.md)
- [Decisions log](docs/decisions.md)
- [Manual smoke](docs/testing/manual-smoke.md) and [release notes of `v1.0.0`](docs/release-notes/v1.0.0.md)
- [Deployment conventions](docs/deployment-conventions.md) and [Git workflow](docs/git-workflow.md)
- Runbooks: [release](docs/runbooks/release.md), [Entra setup](docs/runbooks/entra-setup.md), [demo data](docs/runbooks/demo-data.md),
  [missing cases](docs/runbooks/open-cases.md), [audit check](docs/runbooks/audit-check.md), [retention](docs/runbooks/retention.md),
  [dependency updates](docs/runbooks/dependency-updates.md)

## License

[MIT](LICENSE)
