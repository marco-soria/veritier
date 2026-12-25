# Deployment conventions (shared VPS ms-prod-1)

This app deploys to the shared VPS described in marco-soria/marcosoria-infra under the platform contract v6
(`docs/app-platform-contract.md` in that repository). This table is the app-side status; keep it current in every PR
that touches a row.

| # | Requirement | How this repo meets it | Status |
| --- | --- | --- | --- |
| 1 | Aspire Compose publish target, dashboard off | `VeriTier.AppHost` with `scripts/compose-publish.ps1`; `PublishModelTests` checks the committed file | Done |
| 2 | One entry container (`web`), api private, no host ports | Services `web` and `api` in the Compose file; `PublishModelTests` checks that neither has host ports; `scripts/compose-smoke.ps1` runs it | Done |
| 3 | Config from env only, `.env.example` | Every variable is in `deploy/compose/.env.example`; missing or malformed values stop the start, `VERITIER_DOCUMENT_HASH_KEY` included (ADR-0009) | Done |
| 4 | `/health` (DB-aware) and `/alive` | `Hosting/HealthEndpoints.cs`: `/health` checks the database over one connection of its own, with 3 seconds (ADR-0026), `/alive` checks nothing | Done |
| 5 | Migrations at startup under an advisory lock | `MigrateDatabaseAsync`, lock wait of 60 seconds (ADR-0006) | Done |
| 6 | Own database and role (`veritier`), connection from env | `ConnectionStrings__veritier` from `VERITIER_DB_CONNECTION_STRING`. Platform side ready (INF-D-029). The role owns its tables, which the cleanup after an erasure needs (ADR-0022). Each process opens at most 20 connections, 19 in the pool and one for `/health`, so 40 while a command (`seed`, `open-cases`) runs; `Maximum Pool Size` in the connection string changes the pool (VT-D-177). `Timeout=5` is in the example, and is the default | Done |
| 7 | Forwarded headers: nginx trusts `TRUSTED_PROXY_CIDR` and replaces XFF; api trusts `10.91.0.0/24`, ForwardLimit 1 | Api: `Hosting/TrustedForwardedHeaders.cs`, network set in the Compose file. Web: `docker/40-veritier-config.sh` and `docker/nginx.conf`. The Compose smoke checks the visitor address through nginx with and without a trusted proxy | Done |
| 8 | JSON console logs outside Development, no personal data | Api: built-in JSON console formatter; `PrivacyTests`, which also send customer files with every outcome. Web: JSON access log with five fields, checked by `scripts/web-image-smoke.ps1`. The Compose smoke checks both containers | Done |
| 9 | Entra JWT from env; dev auth only in Development | Api: authority and audience from `ENTRA_*`; `/dev/token` only in Development without an authority. Web: Entra only; real sign-in passed (VT-D-042) | Done |
| 10 | `runtime-config.json` written at container start | `docker/40-veritier-config.sh`, from the three `ENTRA_*` variables of `web` (ADR-0007) | Done |
| 11 | Non-root, digest-pinned base images, pnpm multi-stage SPA build | Web: `src/frontend/veritier-web/Dockerfile`. Api: SDK container on the chiseled base, in `VeriTier.Api.csproj` (ADR-0008) | Done |
| 12 | Memory measured (api within 512m, web within 64m); no model containers | The Compose smoke runs under both limits. Measured on 2026-12-22 at the end of the smoke (about 10 requests, one api restart, one database loss): api 52 MiB, web 25 MiB. In production at rest on 2026-12-22: api 66 MiB, web 5.4 MiB. On 2026-12-23, on a development machine: api 88 to 91 MiB while four clients read the list, once 172 MiB, and 262 MiB at most with the seed command beside it (`docs/runbooks/demo-data.md`). With 20,000 files and an audit check under load: api 246 MiB at most, and 418 MiB with checks without a pause (ADR-0018). No model containers | Done |
| 13 | Rate limits and body limits on by default | 300 requests per minute per user, from a measured session (ADR-0019), 20 per anonymous address, 64 KB bodies | Done |
| 14 | `images.yml` after green CI on main; deploy job gated by `DEPLOY_ENABLED` | `.github/workflows/images.yml`; the gate skips the deploy job while it is off | Done; deploy job proven on 2026-12-22 (VT-D-062) |
| 15 | Full SHA baked in; `/version.json` and `/api/v1/version` return only `{ "sha" }` | Api: `-p:VeriTierSha`, served by `/api/v1/version`. Web: `VERITIER_SHA` build argument, served by `/version.json`. The Compose smoke compares both and the revision labels | Done |
| 16 | Build once, smoke exact images, immutable SHA tag + `main` on one digest | `images.yml` with `scripts/ghcr-tag-state.sh`; `main` moves only for the head of the branch (ADR-0008) | Done |
| 17 | Deploy verification: `verify-release` passes against the expected SHA | `verify-release.ps1` in `marcosoria-infra`: 8/8 on `c366670`, for the first deploy by hand and for the first one from CI. The deploy job runs it every time | Done |
| 18 | Operational acceptance: backup job, freshness, restore drill MATCH, uptime monitor DOWN/UP tested | Freshness 4/4, restore drill MATCH, monitor DOWN and UP received (VT-D-062); receipts in `docs/operating-state.md` of `marcosoria-infra` | Done; repeat the drill when the database holds customer files |

Reserved values: subdomain `veritier.marcosoria.dev` (DNS only), subnet `10.91.0.0/24`, database and role `veritier`,
network `veritier-db-net`, backup prefix `postgres/veritier/`, images `ghcr.io/marco-soria/veritier-{api,web}`
(linux/amd64, public).
