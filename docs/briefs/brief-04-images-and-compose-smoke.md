# Brief #04 — Images, Compose smoke and publishing

How to run it (Windows, PowerShell 7, repo root), after the dependency maintenance PR is merged:
`Read docs/briefs/brief-04-images-and-compose-smoke.md and execute it. Present your plan first and wait for my approval.`

## Goal
Every green commit on `main` produces two tested images in GHCR, `veritier-api` and `veritier-web`, with an immutable
full-SHA tag and a `main` tag on the same digest. The exact images that are published first pass a Compose smoke that
looks like the VPS. A deploy job exists but stays off until the owner enables it. This closes the code side of the
walking skeleton; the first deploy follows with `add-app.md` Part B.

## Context
- Read `AGENTS.md`, ADR-0006, ADR-0007 and `docs/deployment-conventions.md`. This brief covers contract rows 12, 14 and 16
  and the rest of rows 2, 7, 11 and 15.
- `main` has the api, the web app and its image, CI with `ci-gate` over five jobs, `scripts/web-image-smoke.ps1` and a
  generated Compose file with `api` and `web`.
- The platform contract asks for: build once, smoke those images, push the SHA tag (never overwritten), then move `main`
  to the same digest; `linux/amd64`; no `latest`.
- FinGuard (`marco-soria/finguard`, public) runs this in production. References: `.github/workflows/images.yml`,
  `scripts/ghcr-tag-state.sh` and its test, `scripts/compose-smoke.ps1`, `deploy/compose/compose.local.yml` and the
  container properties in `FinGuard.Api.csproj`. Do not bring over its AI, tenancy or Azure parts.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | The api image comes from the .NET SDK (`PublishContainer`) on the chiseled ASP.NET base with ICU (`noble-chiseled-extra`), pinned by digest | A Dockerfile (a second build to maintain); the smaller chiseled image without ICU (name normalization in Phase 2 depends on culture data) |
| 2 | One smoke script for local use, CI and `images.yml`. It builds the images, or tests the ones it is given | Separate scripts that drift |
| 3 | CI runs the smoke on every PR; `images.yml` runs it again on the images it will publish | Finding a broken image only after the merge |
| 4 | The smoke uses the production role model: an unprivileged `veritier` role that owns its database, not the PostgreSQL superuser | FinGuard's smoke, which migrates as superuser and would hide a missing privilege until the first deploy |
| 5 | The smoke applies the platform's memory limits (512m and 64m) and fails if a container is killed for memory. The measured use is reported without a stricter threshold | Printing memory only |
| 6 | The deploy job is written now and gated by `DEPLOY_ENABLED` in the `production` environment, as in FinGuard | Adding it after the first deploy (untested change at the worst moment) |
| 7 | Few third-party actions in `images.yml`: plain `docker` commands except the registry login, the .NET setup and Tailscale | `build-push-action` and `setup-buildx-action`, which this build does not need |
| 8 | Every image build requests `linux/amd64` (VT-D-052): `--platform linux/amd64` for `web`, the `linux-x64` runtime identifier for the api. The smoke checks both images | Trusting the build machine's platform, which an index digest follows |

## Environment rules
- Never push, open PRs, run `images.yml`, push an image, change GitHub settings or call any cloud, VPS, Dokploy, Tailscale,
  Entra, DNS or R2 endpoint. Do not run `docker login`. The owner does all of that.
- No ids, secrets, server addresses or personal data in the diff, logs or report. Synthetic values only.
- The smoke must not touch containers, networks or volumes that belong to other projects. FinGuard and VestAlign are on
  the same machine.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date and contains the maintenance PR; the tree is clean except for this brief. Create
   `ci/images-and-compose-smoke`.
2. Digest of `mcr.microsoft.com/dotnet/aspnet:<version>-noble-chiseled-extra`, where the version equals
   `MicrosoftNet10Version`. Use the multi-platform index digest.
3. Action SHAs, dereferenced, for the newest stable releases at least 3 days old of `docker/login-action` and
   `tailscale/github-action`.
4. The commit of `marco-soria/marcosoria-infra` `main` to pin for `scripts/verify-release.ps1` (`1969121` on 2026-12-22).
   Read only.
5. Whether `10.91.0.0/24` is free on this machine (`docker network ls` and `inspect`). If something uses it, report it; do
   not remove it.
6. Read `docs/runbooks/add-app.md` Part B in `marcosoria-infra` and report any name in it that this repository does not
   match (variables, services, networks, endpoints).

## Tasks
### 1. Api image
- In `VeriTier.Api.csproj`: base image with its digest, repository `veritier-api`, revision label from `VeriTierSha` (turn
  off the SDK's own revision label), source label with the repository address. Non-root user and port 8080 are the
  defaults; the smoke checks them.
- A comment says that Dependabot does not update this property. The dependency runbook gains the step: a .NET servicing
  update changes `MicrosoftNet10Version`, `global.json` and this digest in one PR.
- The web image gets the same source label.

### 2. Local Compose overlay
`deploy/compose/compose.local.yml`, only for the smoke and local runs:
- PostgreSQL 18 (Debian, same digest as the tests) with its data in `tmpfs` and a health check; the api waits for it.
- An init script creates the role `veritier` (`NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS`) and the
  database it owns, and revokes `CONNECT, TEMPORARY` on the database and all rights on schema `public` from `PUBLIC`, like
  the platform's `bootstrap.sql`.
- `web` published on a loopback port chosen by variable; `mem_limit` 512m for the api and 64m for `web`.
- The generated `docker-compose.yaml` does not change and still has no host ports.

### 3. `scripts/compose-smoke.ps1`
Parameters: `-ApiImage` and `-WebImage` (both or neither), `-Sha`, `-SkipBuild`. Own project name; always `down`, never `-v`;
prints the logs of a failed run; restores the environment variables it changes. Checks:

| Area | Check |
| --- | --- |
| Start | `/health` 200 through `web`; the api migrated as the unprivileged role; neither container restarted |
| Versions | `/version.json` and `/api/v1/version` both equal `-Sha` and are `no-store`; both revision labels match |
| Runtime | The api image runs the .NET runtime of `MicrosoftNet10Version`; both containers run as non-root; both images are `linux/amd64` |
| Entry | `/` serves the SPA with the CSP; `/privacy` falls back to it; `/dev/token` is 404 |
| Identity | `/api/v1/me` is 401 as ProblemDetails; `runtime-config.json` has the values given |
| Body limit | An oversized body to an api path gets the api's own ProblemDetails, not an nginx page, wherever the pipeline can answer it. If authentication answers first, record that instead of adding an endpoint |
| Visitor address, no trusted proxy | With `TRUSTED_PROXY_CIDR` empty, different `X-Forwarded-For` values share one anonymous limit |
| Visitor address, trusted proxy | With `TRUSTED_PROXY_CIDR` set to the address the smoke's requests arrive from, two visitors have separate limits, and a value the caller adds on the left does not create a new one |
| Database loss | With PostgreSQL stopped, `/health` is 503 and `/alive` 200; when it returns, `/health` recovers without a restart |
| Second start | Restarting the api logs no error; the first start may log only the known history-table error (ADR-0006) |
| Logs | Every api and `web` log line is JSON; a synthetic name sent in path, query and headers appears in none |
| Memory | Prints use and limit of both containers after the checks; fails when either was killed for memory |

Use a low anonymous limit through an override for the address checks only, and wait for or avoid the window instead of
retrying until something passes.

### 4. CI
- New job `compose-smoke`, needed by `ci-gate`. It builds both images and runs the script.
- `hygiene` also runs the test of `ghcr-tag-state.sh`.

### 5. `.github/workflows/images.yml`
- Triggers: `workflow_run` of `CI` completed on `main`, and `workflow_dispatch` with a `deploy` boolean (default false). The
  job runs only for a successful **push** to `main` of this repository, or by hand on `main`. It checks out the commit CI
  tested.
- `permissions: {}` at the top; `contents: read` and `packages: write` only on the images job.
- Steps: read whether each SHA tag exists (a registry error fails the job, never counts as "missing"); build both images
  locally with the full SHA; smoke those exact images; push the missing SHA tags; tag the same images `main` and push;
  compare the digests of both tags and fail if they differ; write image, tag and digest to the job summary.
- When both SHA tags exist, nothing is rebuilt or overwritten and only `main` moves.
- `concurrency` without cancelling a run in progress.

### 6. Deploy job (off)
- As in FinGuard: environment `production`, concurrency group `ms-prod-veritier`, and a gate step that skips with a clear
  summary when `DEPLOY_ENABLED` is not `true` or the commit is no longer the head of `main`.
- Then: join the tailnet as `tag:ci`, call Dokploy's deploy endpoint, check out `verify-release.ps1` at the pinned commit
  and run it with `-WaitSeconds 300`. Values come only from the environment's secrets and variables, with FinGuard's
  names. Never print them or a response body that contains them.
- A skipped deploy leaves the run green.

### 7. Documents
- `docs/runbooks/release.md`: what a merge does, how to read the digests, manual run, the first-deploy order (pointer to
  `add-app.md` Part B), rollback by full SHA, and the variables and secrets by name.
- ADR-0008 "Build once and publish by digest": the decisions above that outlive this brief.
- `docs/deployment-conventions.md`, `AGENTS.md` (smoke command), `README.md` and the decisions delta.

## Tests
| Kind | Proves |
| --- | --- |
| Compose smoke | The table above, locally and in CI |
| Negative runs, not committed | The smoke fails with: a wrong `-Sha`, `TRUSTED_PROXY_CIDR` of the wrong network in the trusted case, a memory limit too small for the api, and a role without rights on the database |
| `ghcr-tag-state.test.sh` | exists, missing, unauthorized, server error and malformed answer, without a network |
| actionlint | Both workflows |
| Existing suites | All still green |

`images.yml` can only be proven on `main`; the owner's steps below do it.

## Acceptance
- The smoke passes locally from a clean state and leaves no container or network behind.
- `ci-gate` depends on every job, including `compose-smoke`.
- A run without `DEPLOY_ENABLED` cannot reach the tailnet or Dokploy.
- Measured memory is recorded in row 12, with the date and what the containers had done.
- No ids, secrets or addresses of the server in the diff.

## Out of scope
The infra PR for `apps/veritier/`, DNS, Dokploy, the first deploy, monitor and restore drill (next step, owner); image
signing, SBOM and a cleanup policy for old images; any feature.

## Commit plan
1. `docs: add brief 04`
2. `build: publish the api as a container image`
3. `test: add the Compose smoke with an unprivileged database role`
4. `ci: run the Compose smoke on every pull request`
5. `ci: build, smoke and publish the images with a gated deploy`
6. `docs: record the release pipeline`

## PR
Title: `ci: publish tested images and add the Compose smoke`

Write the body to `.git/veritier-pr-body.md` from the template. Owner's commands:
```powershell
git push -u origin ci/images-and-compose-smoke
gh pr create --base main --head ci/images-and-compose-smoke --title "ci: publish tested images and add the Compose smoke" --body-file .git/veritier-pr-body.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D ci/images-and-compose-smoke
```

## Owner steps after the merge
1. Actions → `images`: the run that starts after CI is green, and the deploy job says "Skipped: disabled".
2. Keep the full SHA and both digests from the summary for the first deploy.
3. GitHub → Packages → `veritier-api` and `veritier-web` → Package settings → visibility **Public**. Check with
   `docker pull ghcr.io/marco-soria/veritier-web:<full sha>` after `docker logout ghcr.io`.

## Report back
Preflight results; smoke output; memory table; image sizes; results of the negative runs; IDs assigned; deviations;
mismatches with `add-app.md`; anything not verified. End with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #04"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| The api image is built by the .NET SDK on the chiseled base with ICU, pinned by digest and updated with the .NET version | ADR-0008 |
| Images are built once, smoked, then pushed as an immutable full-SHA tag and `main` on one digest; no `latest` | ADR-0008; contract row 16 |
| The Compose smoke migrates as an unprivileged role that owns its database, like the platform | |
| The smoke runs under the platform's memory limits | Record the measurement |
| The deploy job exists and stays off until `DEPLOY_ENABLED` is `true` | Contract row 14 |

| Risk | Mitigation |
| --- | --- |
| Old SHA images stay in GHCR forever | Accepted now; revisit when storage or clutter matters |
| The deploy job is unproven until the first deploy | First deploy is by hand; then one manual run with `deploy: true` |
