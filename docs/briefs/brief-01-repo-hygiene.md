# Brief #01 — Repository hygiene, rules, ADRs and CI skeleton

How to run it (Windows, PowerShell 7, repo root), after the owner bootstrap below:
`Read docs/briefs/brief-01-repo-hygiene.md and execute it. Present your plan first and wait for my approval.`

## Goal
Turn the empty repository into one where every later brief lands through a checked PR: rules files, decisions log with
an append-only check, ADRs 0001–0005, deployment status table, shared build settings and a CI pipeline that is green
with no application code. This PR also closes Phase 0.

## Context
- VeriTier is a KYC/AML onboarding workbench for individual customers (portfolio project, synthetic data only).
  `docs/veritier-baseline.md` is the source of truth for scope and domain rules. Read it first.
- Preflight of 2026-12-22: public repo, no commits; ruleset `main` active (PR required with 0 approvals, linear history,
  no deletion or force push, no bypass actors, empty status-check list); SDKs 11.0.101 (active), 10.0.405 and 8.0.428;
  Node 26.15.0, pnpm 12.29.0, Docker 29.2.0.
- Without a `global.json`, `dotnet` uses SDK 11 here. The product targets .NET 10 (LTS).
- FinGuard (`marco-soria/finguard`, public) is the format reference. Do not copy its architecture rules.

## Phase 0 answers (launching this brief confirms them)
| # | Question | Answer | Rejected |
| --- | --- | --- | --- |
| 1 | Demo access | Any signed-up visitor is a read-only guest over the shared synthetic data. The owner holds the working roles and shows the flows in videos | Per-visitor sandbox (a workspace key on every table, close to multi-tenancy); shared writable data with a nightly reset (vandalism, a reset job, backups of junk) |
| 2 | Where roles live | Entra app roles `Analyst`, `Reviewer`, `Admin` on "VeriTier API", read from the access token's `roles` claim. **Guest is the absence of a role**, not an app role | Role table in the app database (the app would own user administration); a `Guest` app role (each new sign-up would need an assignment) |
| 3 | Uploaded documents | None in the MVP; document metadata only | Files in the database or R2 (size, scanning and retention work for no MVP gain) |

## Owner bootstrap (before starting Claude Code)
A PR needs a base branch, so `main` needs one root commit. It is the only commit that does not come from a PR.
```powershell
git status   # expect: On branch main, No commits yet
Set-Content .gitattributes "* text=auto eol=lf"
Set-Content README.md "# VeriTier"
git add .gitattributes README.md
git commit -m "chore: initial commit"
git push -u origin main
```
- If the ruleset rejects the push: GitHub → Settings → Rules → Rulesets → `main` → Enforcement status **Disabled**, save,
  push again, then set it back to **Active** at once. Do not add a permanent bypass actor.
- Then `git switch -c chore/repo-hygiene`, copy this file to `docs/briefs/brief-01-repo-hygiene.md` and the planning
  baseline to `docs/veritier-baseline.md`. Leave both uncommitted; Claude Code commits them.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | `global.json` pins SDK 10.0.405 with `rollForward: latestFeature` and no previews: stays on 10.0.x although SDK 11 is installed | No pin (builds with SDK 11 here); `latestMajor` |
| 2 | `docs/decisions.md` grows **only at the end**. CI requires the base version to be an exact prefix of the new one | Counting deleted lines, as FinGuard does (allows insertions in the middle of old entries) |
| 3 | One required check, `ci-gate`, which depends on every job. The `backend` job is skipped until a `.slnx` exists; Brief #02 deletes the `detect` job so the skip cannot hide a missing build | Requiring each job by name (the ruleset changes with every job) |
| 4 | Actions pinned by full commit SHA with the version in a comment | Tags (mutable) |
| 5 | Dependabot now: `github-actions` and `dotnet-sdk`, monthly, no majors for the SDK. `nuget` arrives with Brief #02, `npm` (covers pnpm) and `docker` with Brief #03 | Renovate (a second tool for the same result); declaring ecosystems that have no files yet |
| 6 | Claude Code only: `CLAUDE.md` imports `AGENTS.md`; path-scoped rules in `.claude/rules/` | Cursor mirrors as in FinGuard (two copies to keep in sync) |
| 7 | MIT license, as FinGuard | No license (all rights reserved, odd for a public portfolio repo) |
| 8 | Layout: `src/backend/VeriTier.*`, `src/frontend/veritier-web`, `tests/VeriTier.*Tests`. Folders appear with their first file | `.gitkeep` placeholders |

## Environment rules
- Never push, open PRs, change GitHub settings, or call any cloud, VPS, Dokploy, Tailscale, Entra, DNS or R2 endpoint.
- PowerShell 7 locally; `.sh` files are LF and run with Git Bash or in CI. pnpm only (never npm, yarn, npx, pnpm dlx).
- English only. No secrets, tenant or client ids, server IPs or personal data anywhere, including the report.
- Never invent a version or a digest: verify it or report that you could not.

## Preflight (report each result, then present the plan and wait)
1. `git status`, current branch `chore/repo-hygiene`, `git log --oneline main` (one root commit), `origin/main` exists.
2. This brief and `docs/veritier-baseline.md` are present; nothing else is unexpected.
3. `dotnet --list-sdks` contains 10.0.405; `claude --version`; `bash --version` (Git Bash).
4. For `actions/checkout` and `actions/setup-dotnet`: the pinned SHA below matches its release tag
   (`gh api repos/actions/checkout/git/ref/tags/v7.0.1`; if the tag object is annotated, dereference it). Report newer
   releases, do not adopt them.
5. Dependabot's current docs: `dotnet-sdk` is a supported ecosystem and updates `global.json`. If not, leave it out.

## Tasks
### 1. Git and editor files
- `.gitattributes`: `* text=auto eol=lf`; `*.cmd` and `*.bat` `text eol=crlf`; `*.png *.jpg *.ico *.woff2 *.zip` `binary`.
- `global.json` (before any other `dotnet` command):
  ```json
  { "sdk": { "version": "10.0.405", "rollForward": "latestFeature", "allowPrerelease": false } }
  ```
- `.gitignore`: `dotnet new gitignore`, then append: `node_modules/`, `dist/`, `coverage/`, `.pnpm-store/`, `.env`, `.env.*`,
  `!.env.example`, `appsettings.*.local.json`, `secrets.json`, `runtime-config.local.json`, `.claude/settings.local.json`,
  `CLAUDE.local.md`, `.aspire/`, `*.log`, `TestResults/`, `test-results/`, `playwright-report/`, `.vs/`, `.idea/`, `*.sln`.
- `.editorconfig`: UTF-8, LF, final newline, trimmed whitespace (not in `*.md`), 2 spaces; 4 for `*.cs`; CRLF for
  `*.cmd`/`*.bat`; file-scoped namespaces, usings outside the namespace, `System` first, braces required, private fields
  `_camelCase`, private constants PascalCase; `**/Migrations/**.cs` marked generated; `CA1707` off under `tests/`.
- `LICENSE`: MIT, `Copyright (c) 2026 Marco Soria`.

### 2. Build settings
`Directory.Build.props`:
```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <!-- Low and moderate advisories warn; high and critical (NU1903, NU1904) fail the build. -->
    <WarningsNotAsErrors>$(WarningsNotAsErrors);NU1900;NU1901;NU1902</WarningsNotAsErrors>
    <EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>
    <AnalysisLevel>latest-recommended</AnalysisLevel>
    <ContinuousIntegrationBuild Condition="'$(GITHUB_ACTIONS)' == 'true'">true</ContinuousIntegrationBuild>
    <NuGetAudit>true</NuGetAudit>
    <NuGetAuditMode>all</NuGetAuditMode>
  </PropertyGroup>
</Project>
```
`Directory.Packages.props`: `ManagePackageVersionsCentrally` and `CentralPackageTransitivePinningEnabled` set to `true`, no
package entries. Brief #02 adds versions after checking them on the day.

### 3. Rules files
- `AGENTS.md`: Appendix A, verbatim.
- `CLAUDE.md`: first line `@AGENTS.md`, then a "Claude Code" section with four bullets: plan first and wait for
  approval; ADRs are binding, so stop and ask on a conflict; path rules load from `.claude/rules/`; keep this file under
  30 lines.
- `.claude/settings.json`: Appendix B.
- `.claude/rules/*.md`, each under 40 lines, with `paths:` frontmatter, and only rules taken from `AGENTS.md`, the ADRs
  or the baseline:

| File | `paths` | Content |
| --- | --- | --- |
| `domain-application.md` | `src/backend/VeriTier.Domain/**`, `src/backend/VeriTier.Application/**` | Dependency rules, one use-case class per use case, ports owned by Application, Result for expected failures, `TimeProvider` or a clock port instead of `DateTime.UtcNow`, deterministic domain services |
| `persistence.md` | `src/backend/VeriTier.Adapters.Persistence/**` | EF Core only here, repositories for commands, `AsNoTracking` projections for queries, audit entry in the same transaction, additive migrations, no database extensions |
| `api.md` | `src/backend/VeriTier.Api/**` | Endpoints bind, call one use case and map the result; explicit policy on every endpoint; ProblemDetails without personal values; no personal data in routes or query strings |
| `testing.md` | `tests/**` | `Method_Scenario_ExpectedResult`, Testcontainers PostgreSQL and never an in-memory provider, no mocked DbContext, synthetic values only, a boundary table for every threshold |
| `docs.md` | `docs/**` | Decisions appended at the end with the next free ID, ADR template, status table updated in the same PR |

The frontend rule arrives with Brief #03.

### 4. Documents
- `docs/veritier-baseline.md`: commit it as version 2 with only these edits: title line "v2, 2026-12-22"; in section 2 the
  guest row becomes "Guest (signed in, no app role)"; section 8 becomes "Phase 0 answers" with the three answers above.
- `docs/adr/README.md` (index and template: Status, Date, Context, Decision, Consequences, Rejected options) and
  ADRs 0001–0005 from Appendix C. One page each, status Accepted, date 2026-12-22.
- `docs/decisions.md`: header explaining the format (append at the end, next free ID, supersede instead of edit), then the
  delta in Appendix D.
- `docs/deployment-conventions.md`: Appendix E, verbatim.
- `docs/git-workflow.md`: one brief = one branch = one PR; squash merge with the PR title as the commit; `ci-gate`
  required; the owner pushes and merges; run branches one at a time when both add decisions.
- `README.md`: what VeriTier is, the "all data is synthetic" notice, status (Phase 0 closed, no code yet), links to the
  baseline, ADRs and decisions. No feature claims for things that do not exist.
- `.github/pull_request_template.md`: Summary; Brief and decisions; Changes; How it was tested; Deviations and risks;
  checklist (exact PR title, tests, architecture tests, no personal data in logs/URLs/snapshots, additive migrations,
  `docs/deployment-conventions.md` current, decisions delta).

### 5. CI and Dependabot
`scripts/check-decisions-append-only.sh`:
```bash
#!/usr/bin/env bash
# Fails unless docs/decisions.md at the base revision is an exact prefix of the version in HEAD.
# Usage: check-decisions-append-only.sh <base-revision>
set -euo pipefail

base="${1:?usage: check-decisions-append-only.sh <base-revision>}"
file="docs/decisions.md"

git rev-parse --verify --quiet "${base}^{commit}" > /dev/null || { echo "FAIL: unknown base revision: ${base}"; exit 1; }
git cat-file -e "HEAD:${file}" 2> /dev/null || { echo "FAIL: ${file} is missing in HEAD"; exit 1; }
if ! git cat-file -e "${base}:${file}" 2> /dev/null; then
  echo "PASS: ${file} is new"
  exit 0
fi

size=$(git cat-file -s "${base}:${file}")
if cmp --silent --bytes="${size}" <(git show "${base}:${file}") <(git show "HEAD:${file}"); then
  echo "PASS: ${file} only grew at the end"
else
  echo "FAIL: ${file} is append-only: add a new entry at the end that supersedes the old one"
  exit 1
fi
```
`scripts/check-decisions-append-only.test.sh`:
```bash
#!/usr/bin/env bash
# Tests check-decisions-append-only.sh in a throwaway repository.
set -euo pipefail

script="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/check-decisions-append-only.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cd "$work"
git init --quiet
git config user.name test
git config user.email test@example.invalid
git config core.autocrlf false
git config commit.gpgsign false
mkdir docs
failures=0

commit() { git add -A; git commit --quiet --allow-empty -m "$1"; }
expect() { # <name> <PASS|FAIL> <base>
  local output
  output=$(bash "$script" "$3" 2>&1) || true
  if [[ "$output" == "$2:"* ]]; then echo "ok   $1"; else echo "FAIL $1: $output"; failures=$((failures + 1)); fi
}

commit empty
empty=$(git rev-parse HEAD)
expect "file missing in HEAD" FAIL "$empty"
printf 'one\ntwo\n' > docs/decisions.md; commit base
base=$(git rev-parse HEAD)
expect "new file" PASS "$empty"
expect "unchanged" PASS "$base"
expect "unknown base" FAIL "no-such-revision"

try() { # <name> <PASS|FAIL> <content>
  git reset --quiet --hard "$base"
  printf '%b' "$3" > docs/decisions.md; commit "$1"
  expect "$1" "$2" "$base"
}
try "appended" PASS 'one\ntwo\nthree\n'
try "inserted above" FAIL 'zero\none\ntwo\n'
try "edited" FAIL 'one\nTWO\nthree\n'
try "truncated" FAIL 'one\n'
git reset --quiet --hard "$base"
git rm --quiet docs/decisions.md; commit deleted
expect "deleted" FAIL "$base"

if [ "$failures" -gt 0 ]; then echo "RESULT: FAIL ($failures)"; exit 1; fi
echo "RESULT: PASS (9/9)"
```
`.github/workflows/ci.yml`:
```yaml
name: CI

on:
  push:
    branches: [main]
  pull_request:

concurrency:
  group: ci-${{ github.workflow }}-${{ github.ref }}
  cancel-in-progress: true

permissions:
  contents: read

jobs:
  hygiene:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
        with:
          fetch-depth: 0
          persist-credentials: false
      - name: Test the append-only check
        run: bash scripts/check-decisions-append-only.test.sh
      - name: docs/decisions.md is append-only
        if: github.event_name == 'pull_request'
        # The checkout is the PR merge commit, so its first parent is the base branch.
        run: bash scripts/check-decisions-append-only.sh HEAD^1
      - name: Only pnpm lockfiles
        run: |
          found=$(git ls-files '*package-lock.json' '*yarn.lock' '*npm-shrinkwrap.json' '*bun.lock' '*bun.lockb')
          if [ -n "$found" ]; then
            echo "::error::Forbidden lockfiles (use pnpm): $found"
            exit 1
          fi
      - name: actionlint (pinned image)
        run: docker run --rm --volume "$PWD:/repo" --workdir /repo rhysd/actionlint@sha256:b1934ee5f1c509618f2508e6eb47ee0d3520686341fec936f3b79331f9315667 -color # 1.7.12

  detect:
    runs-on: ubuntu-latest
    outputs:
      dotnet: ${{ steps.detect.outputs.dotnet }}
    steps:
      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
        with:
          persist-credentials: false
      - id: detect
        run: |
          if [ -n "$(git ls-files '*.slnx')" ]; then found=true; else found=false; fi
          echo "dotnet=$found" >> "$GITHUB_OUTPUT"

  backend:
    needs: detect
    if: needs.detect.outputs.dotnet == 'true'
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
        with:
          persist-credentials: false
      - uses: actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0
        with:
          global-json-file: global.json
      - run: dotnet restore
      - run: dotnet format --verify-no-changes --no-restore
      - run: dotnet build --no-restore -c Release
      - run: dotnet test --no-build -c Release

  ci-gate:
    if: always()
    needs: [hygiene, detect, backend]
    runs-on: ubuntu-latest
    steps:
      - name: Fail if any job failed or was cancelled
        if: contains(needs.*.result, 'failure') || contains(needs.*.result, 'cancelled')
        run: exit 1
      - run: echo "All jobs succeeded or were skipped."
```
`.github/dependabot.yml`: version 2; `github-actions` (`/`, monthly, one group for everything) and `dotnet-sdk` (`/`, monthly,
ignoring `version-update:semver-major`).

## Tests
| Test | Expected |
| --- | --- |
| `bash scripts/check-decisions-append-only.test.sh` | `RESULT: PASS (9/9)` |
| actionlint with the pinned image from `ci.yml` | No findings |
| `dotnet --version` in the repo root | `10.0.405` |
| Probe: a temporary class library and `.slnx` under the repo, one clean file, then `dotnet restore`, `dotnet format --verify-no-changes --no-restore`, `dotnet build --no-restore -c Release` | Passes on net10.0 |
| Same probe with a block-scoped namespace and a nullable violation | Build fails |
| New Claude Code session, `/memory` | `CLAUDE.md` and the imported `AGENTS.md` are listed |
| `git grep -nE "[0-9a-f]{8}-[0-9a-f]{4}-"` | No ids in the repo |

Delete the probe before committing. Unit, integration, architecture, API, end-to-end and privacy tests start with
Brief #02, when there is code to test.

## Acceptance
- `ci-gate` is green on the PR with `backend` skipped.
- Editing or inserting above an existing decisions entry makes `hygiene` fail (proved by the test script).
- `AGENTS.md` is under 120 lines and no rule is duplicated between it and `.claude/rules/`.
- Every decision in Appendix D is in the log; ADRs 0001–0005 are linked from the index.
- No projects, packages or frontend files in the PR.

## Out of scope
Solution and projects, Aspire, package versions, the vulnerable-package guard and `dev-session.ps1` (Brief #02); Node
version, SPA and frontend rule (Brief #03); compose smoke and `images.yml` (Brief #04); any Entra, DNS or VPS step.

## Commit plan
1. `chore: add git, editor and .NET build settings`
2. `docs: add the baseline and brief 01`
3. `docs: add agent rules and Claude Code settings`
4. `docs: add ADRs 0001-0005, the decisions log and deployment conventions`
5. `ci: add the CI skeleton, the append-only check and Dependabot`

## PR
Title: `chore: set up repository rules, ADRs and CI`

Write the body to `.git/veritier-pr-body.md` from the template. Commands for the owner:
```powershell
git push -u origin chore/repo-hygiene
gh pr create --base main --head chore/repo-hygiene --title "chore: set up repository rules, ADRs and CI" --body-file .git/veritier-pr-body.md
```

## Owner steps after CI has run
1. Ruleset `main` → Require status checks → add `ci-gate` (GitHub offers it once it has run).
2. Settings → General → Pull Requests: allow only squash merging, default message "Pull request title"; delete head
   branches automatically.
3. Settings → Advanced Security: enable Dependabot alerts and security updates, secret scanning and push protection.
4. Squash-merge in the web UI, then `git switch main; git pull --ff-only; git branch -D chore/repo-hygiene`.
5. Entra, before Brief #02 (keep every value out of chats and the repo): on "VeriTier API", App roles, create `Analyst`,
   `Reviewer` and `Admin` (member type Users/Groups, value equal to the name). Under Enterprise apps → VeriTier API: keep
   "Assignment required" at **No** (guests have no assignment) and assign the roles under Users and groups. Four-eyes
   needs different people, so use at least two test accounts: one analyst and one reviewer.

## Report back
Preflight results, action SHAs verified, test output, probe output, IDs assigned, deviations, anything not verified. End
with the Close-out block from `AGENTS.md`.

---

## Appendix A — `AGENTS.md`
```markdown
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
  and the exact `git push` and `gh pr create` commands.
- `docs/decisions.md` is append-only: new entries go at the end (CI checks it). IDs: `VT-D-nnn` (decisions), `VT-R-nnn`
  (risks); take the next free one.
- English only in the repository. Conventional Commits. pnpm only (never npm, yarn, npx or pnpm dlx).
- Stable packages only unless an ADR accepts a preview; report version checks with links.
- ADRs in `docs/adr/` are binding. If a task contradicts one, stop and ask.

## Layout
- `src/backend/VeriTier.{Domain,Application,Api,Adapters.*}`, `src/frontend/veritier-web`, `tests/VeriTier.*Tests`
- `docs/adr/`, `docs/briefs/`, `docs/decisions.md`, `docs/deployment-conventions.md`, `docs/git-workflow.md`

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
- Application references Domain only and defines the driven ports it needs (repositories, query ports, clock,
  screening list source, audit trail, unit of work).
- Adapters reference Application and Domain; no adapter references another adapter; composition only in
  `VeriTier.Api` (Program.cs and its extension methods).
- No EF Core types outside Adapters.Persistence; no ASP.NET types outside Api.
- Commands change state only through aggregates and repository ports; queries never load aggregates.
- Dapper only in Adapters.Persistence and only for queries listed in an ADR.
- No mediator, message broker, event sourcing or microservices.

## Deployment readiness (see docs/deployment-conventions.md)
- Do not add host ports, Traefik labels or `dokploy-network` to the generated compose.
- Every configuration value comes from the environment; add it to `deploy/compose/.env.example` in the same PR.
- Keep `/health`, `/alive`, `/version.json` and `/api/v1/version` working; the compose smoke must stay green.

## Definition of done
Tests for the slice written and green, no new warnings, ADR added or updated if a decision changed, decisions delta
appended, status table in `docs/deployment-conventions.md` current.
```
The tests, endpoints and compose files named here arrive with Briefs #02–#04.

## Appendix B — `.claude/settings.json`
Deny rules catch the usual form of a command; they are a guard rail, not a security boundary.
```json
{
  "permissions": {
    "deny": [
      "Read(.env)",
      "Read(.env.*)",
      "Read(!.env.example)",
      "Read(**/secrets.json)",
      "Bash(npm *)",
      "Bash(npx *)",
      "Bash(yarn *)",
      "Bash(pnpm dlx *)",
      "Bash(git push *)",
      "Bash(gh pr create *)",
      "Bash(gh pr merge *)",
      "Bash(gh workflow run *)",
      "PowerShell(npm *)",
      "PowerShell(npx *)",
      "PowerShell(yarn *)",
      "PowerShell(pnpm dlx *)",
      "PowerShell(git push *)",
      "PowerShell(gh pr create *)",
      "PowerShell(gh pr merge *)",
      "PowerShell(gh workflow run *)"
    ]
  }
}
```

## Appendix C — ADR content
**0001 Hexagonal architecture in one monolith.** Context: KYC depends on external systems that the MVP simulates (screening
lists, identity, clock). Decision: projects Domain, Application, Api (driving adapter and composition root),
Adapters.Persistence and other Adapters.*; dependencies point inward; one use-case class per use case, called directly by
endpoints. Consequences: a vendor adapter can replace a synthetic one without touching Domain or Application; more
projects than a layered app; architecture tests are required from Brief #02. Rejected: vertical slices (shown in
FinGuard), Clean Architecture (near-identical layering, less explicit about adapters), modular monolith (one bounded
context), inbound interfaces and a mediator (ceremony with one implementation).

**0002 CQRS at the port level with EF Core, and no messaging.** Decision: commands use repository ports and aggregates; queries
use query ports that return read models through `AsNoTracking` projections; side effects, audit included, are written in
the same transaction; one PostgreSQL database, no extensions, migrations at startup under an advisory lock.
Consequences: screens do not couple to aggregates; one mapping style; Dapper needs an ADR with a measurement. Rejected:
Dapper reads by default, one model for reads and writes, broker or outbox (no cross-process consumer), event sourcing.

**0003 Deterministic screening and risk scoring.** Decision: normalized names compared with Jaro–Winkler implemented in Domain;
strong and weak hits as in baseline section 4; weighted factors from a versioned policy; every run stores its list or
policy version and every contribution; a confirmed sanctions match is Rejected, PEP is Enhanced. The numbers in the
baseline marked "proposed" stay proposals until Phase 2. Consequences: every decision can be explained and repeated;
boundary tables are mandatory tests; no fuzzy index, so screening cost grows with the list size (acceptable for synthetic
lists, measured in Phase 2). Rejected: `pg_trgm`/`fuzzystrmatch` (needs a platform change), AI or ML scoring.

**0004 Four-eyes control and tamper-evident audit.** Decision: nobody approves a file they prepared, at any tier. Simplified
and Standard files without open cases can be approved by another analyst or a reviewer; Enhanced files and escalated cases only by a
reviewer who neither submitted the file nor worked its cases. The check runs in Domain, not only in the UI or the policy.
Audit entries are written in the same transaction, protected by a trigger against UPDATE and DELETE, and chained with
SHA-256. Consequences: the demo needs at least two working accounts; appending to one chain serializes audited writes
(the mechanism is chosen in the first slice that writes audit entries); the chain detects tampering but does not prevent a
database owner from rebuilding it. Rejected: role checks alone, audit through logs, updatable audit rows.

**0005 Identity, roles and demo access.** Decision: Entra External ID, tenant `veritierid`; app roles `Analyst`, `Reviewer`,
`Admin` on "VeriTier API", read from the access token's `roles` claim; a signed-in user with no role is a read-only guest;
unknown role values are ignored; roles are additive; authorization is checked server-side on every endpoint. The API
maps claims to application roles in one place and Application never sees token types. Only the object id identifies a user
in the database and the audit trail. No document uploads in the MVP. Consequences: the owner manages roles in Entra, with
no admin screen; a role change applies when a new token is issued; visitor emails live in the Entra tenant, not in
VeriTier. Fallback: if the claim does not reach the API in the external tenant, only the mapping changes to a role table
(new ADR). Rejected: role table now, a `Guest` app role, per-visitor sandbox, shared writable data.

## Appendix D — first delta for `docs/decisions.md`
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

## Appendix E — `docs/deployment-conventions.md`
```markdown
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
```
