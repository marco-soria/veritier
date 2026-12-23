# Deployment conventions (shared VPS ms-prod-1)

This app deploys to the shared VPS described in marco-soria/marcosoria-infra under the platform contract v6
(`docs/app-platform-contract.md` in that repository). This table is the app-side status; keep it current in every PR
that touches a row.

| # | Requirement | How this repo meets it | Status |
| --- | --- | --- | --- |
| 1 | Aspire Compose publish target, dashboard off | `VeriTier.AppHost` with `scripts/compose-publish.ps1`; `PublishModelTests` checks the committed file | Done |
| 2 | One entry container (`web`), api private, no host ports | Services `web` and `api` in the Compose file; `PublishModelTests` checks that neither has host ports | Done |
| 3 | Config from env only, `.env.example` | Every variable is in `deploy/compose/.env.example`; missing or malformed values stop the start | Done |
| 4 | `/health` (DB-aware) and `/alive` | `Hosting/HealthEndpoints.cs`: `/health` checks the database, `/alive` checks nothing | Done |
| 5 | Migrations at startup under an advisory lock | `MigrateDatabaseAsync`, lock wait of 60 seconds (ADR-0006) | Done |
| 6 | Own database and role (`veritier`), connection from env | `ConnectionStrings__veritier` from `VERITIER_DB_CONNECTION_STRING`. Platform side ready (INF-D-029) | Done |
| 7 | Forwarded headers: nginx trusts `TRUSTED_PROXY_CIDR` and replaces XFF; api trusts `10.91.0.0/24`, ForwardLimit 1 | Api: `Hosting/TrustedForwardedHeaders.cs`, network set in the Compose file. Web: `docker/40-veritier-config.sh` and `docker/nginx.conf` | Built; the visitor address through both proxies is tested in Brief #04 |
| 8 | JSON console logs outside Development, no personal data | Api: built-in JSON console formatter; `PrivacyTests`. Web: JSON access log with five fields, checked by `scripts/web-image-smoke.ps1` | Done |
| 9 | Entra JWT from env; dev auth only in Development | Api: authority and audience from `ENTRA_*`; `/dev/token` only in Development without an authority. Web: Entra only; real sign-in passed (VT-D-042) | Done |
| 10 | `runtime-config.json` written at container start | `docker/40-veritier-config.sh`, from the three `ENTRA_*` variables of `web` (ADR-0007) | Done |
| 11 | Non-root, digest-pinned base images, pnpm multi-stage SPA build | Web: `src/frontend/veritier-web/Dockerfile` | Web done; api planned: Brief #04 |
| 12 | Memory measured (api within 512m, web within 64m); no model containers | | Planned: Brief #04 |
| 13 | Rate limits and body limits on by default | 120 requests per minute per user, 20 per anonymous address, 64 KB bodies | Done |
| 14 | `images.yml` after green CI on main; deploy job gated by `DEPLOY_ENABLED` | | Planned: Brief #04 |
| 15 | Full SHA baked in; `/version.json` and `/api/v1/version` return only `{ "sha" }` | Api: `-p:VeriTierSha`, served by `/api/v1/version`. Web: `VERITIER_SHA` build argument, served by `/version.json` | Done |
| 16 | Build once, smoke exact images, immutable SHA tag + `main` on one digest | | Planned: Brief #04 |
| 17 | Deploy verification: `verify-release` passes against the expected SHA | | Planned: first deploy |
| 18 | Operational acceptance: backup job, freshness, restore drill MATCH, uptime monitor DOWN/UP tested | Backup job and freshness ready (INF-D-029) | Planned: first deploy |

Reserved values: subdomain `veritier.marcosoria.dev` (DNS only), subnet `10.91.0.0/24`, database and role `veritier`,
network `veritier-db-net`, backup prefix `postgres/veritier/`, images `ghcr.io/marco-soria/veritier-{api,web}`
(linux/amd64, public).
