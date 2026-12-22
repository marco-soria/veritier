# Deployment conventions (shared VPS ms-prod-1)

This app deploys to the shared VPS described in marco-soria/marcosoria-infra under the platform contract v6
(`docs/app-platform-contract.md` in that repository). This table is the app-side status; keep it current in every PR
that touches a row.

| # | Requirement | How this repo meets it | Status |
| --- | --- | --- | --- |
| 1 | Aspire Compose publish target, dashboard off | | Planned: Brief #02 |
| 2 | One entry container (`web`), api private, no host ports | | Planned: Brief #03 |
| 3 | Config from env only, `.env.example` | | Planned: Brief #02 |
| 4 | `/health` (DB-aware) and `/alive` | | Planned: Brief #02 |
| 5 | Migrations at startup under an advisory lock | | Planned: Brief #02 |
| 6 | Own database and role (`veritier`), connection from env | Platform side ready (INF-D-029) | Planned: Brief #02 |
| 7 | Forwarded headers: nginx trusts `TRUSTED_PROXY_CIDR` and replaces XFF; api trusts `10.91.0.0/24`, ForwardLimit 1 | | Planned: Briefs #02 (api), #03 (nginx) |
| 8 | JSON console logs outside Development, no personal data | | Planned: Brief #02 |
| 9 | Entra JWT from env; dev auth only in Development | | Planned: Briefs #02 (api), #03 (SPA) |
| 10 | `runtime-config.json` written at container start | | Planned: Brief #03 |
| 11 | Non-root, digest-pinned base images, pnpm multi-stage SPA build | | Planned: Briefs #03, #04 |
| 12 | Memory measured (api within 512m, web within 64m); no model containers | | Planned: Brief #04 |
| 13 | Rate limits and body limits on by default | | Planned: Brief #02 |
| 14 | `images.yml` after green CI on main; deploy job gated by `DEPLOY_ENABLED` | | Planned: Brief #04 |
| 15 | Full SHA baked in; `/version.json` and `/api/v1/version` return only `{ "sha" }` | | Planned: Briefs #02 (api), #03 (web) |
| 16 | Build once, smoke exact images, immutable SHA tag + `main` on one digest | | Planned: Brief #04 |
| 17 | Deploy verification: `verify-release` passes against the expected SHA | | Planned: first deploy |
| 18 | Operational acceptance: backup job, freshness, restore drill MATCH, uptime monitor DOWN/UP tested | Backup job and freshness ready (INF-D-029) | Planned: first deploy |

Reserved values: subdomain `veritier.marcosoria.dev` (DNS only), subnet `10.91.0.0/24`, database and role `veritier`,
network `veritier-db-net`, backup prefix `postgres/veritier/`, images `ghcr.io/marco-soria/veritier-{api,web}`
(linux/amd64, public).
