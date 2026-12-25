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

## 2026-12-22, Brief #02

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
| VT-D-031 | Use cases are registered in Api; Application takes no packages, not even dependency injection abstractions | Deviation from Brief #02, which had `AddApplication()` in Application |
| VT-D-032 | The token authority must be an absolute https address, or the app does not start | |
| VT-D-033 | 401 responses carry no error detail, because it can repeat values from the submitted token | |
| VT-D-034 | `dev-session.ps1 -Stop` lists containers newer than the baseline but never removes them: they may belong to another project | Differs from FinGuard's script |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-005 | Rate-limit counters live in one process; more replicas multiply the limit | One replica on the VPS |
| VT-R-006 | `EFCore.NamingConventions` is a community package and can lag behind EF Core majors | Check it before any EF Core major; explicit names are the fallback |

## 2026-12-22, Brief #03

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-035 | Node 26 LTS, TypeScript 6.0.x until `typescript-eslint` supports 7, pnpm pinned and never installed with npm | Completes VT-D-011 |
| VT-D-036 | Redirect sign-in through the MSAL v5 bridge page `/redirect.html`, served without COOP; tokens in `sessionStorage` | ADR-0007 |
| VT-D-037 | One runtime config from the same environment variables in development and in the container | ADR-0007 |
| VT-D-038 | Development sign-in is not in the production bundle, and `web` never forwards `/dev/` | ADR-0007 |
| VT-D-039 | CSP without `unsafe-inline`; no UI kit until Phase 2 | |
| VT-D-040 | E2E runs in CI against the real api with development sign-in | |
| VT-D-041 | Frontend packages must be 3 days old; install scripts are denied by default; `pnpm audit` fails on high and critical | |
| VT-D-042 | The `roles` claim reaches the api. The owner's real sign-in passed for Analyst, Reviewer, Admin and a guest without a role; reload and sign-out with Back passed too. The fallback of ADR-0005 is not needed | Closes VT-R-001 |
| VT-D-043 | The `web` access log is JSON with only time, method, status, upstream status and request time; unknown methods are logged as `other`; the error log is at `crit` | ADR-0007; checked by the image smoke |
| VT-D-044 | Account deletion requests go to the owner's public contact address, written from the sign-up address. It is the only email address allowed in the repository and lives in one constant | Differs from Brief #03, which linked the site |
| VT-D-045 | "No personal data in storage" excludes MSAL's own session cache, which can hold a name and email in the browser tab; the privacy notice says so | ADR-0007 |
| VT-D-046 | A 401, or a need for interaction right after a redirect, shows "Sign in again" and never redirects by itself | ADR-0007; prevents loops |
| VT-D-047 | Aspire stays at 17.0.1 although 17.0.2 exists | Follows VT-D-028 |
| VT-D-048 | `TRUSTED_PROXY_CIDR` refuses a `/0` range | It would trust every caller (ADR-0006) |
| VT-D-049 | CI signs in to the production container in a browser against a mocked Entra | Covers part of VT-R-008 |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-007 | GitHub may raise no security alerts for a pnpm 12 lockfile written as two YAML documents | `pnpm audit` in CI; monthly servicing |
| VT-R-008 | CI cannot run a real Entra sign-in, so a tenant change can break it unseen | Partly covered by VT-D-049, which finds faults in the app, its headers and its configuration, but not in the tenant. The owner repeats the table in `docs/runbooks/entra-setup.md` after each deploy that touches sign-in |

## 2026-12-22, dependency maintenance

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-050 | Dependabot ignores `Aspire.*` and the pnpm image; both are updated by hand | Follows VT-D-028 and VT-D-035; `docs/runbooks/dependency-updates.md` |
| VT-D-051 | Docker updates are one PR, digest-only updates included; NuGet and Docker versions wait 3 days, like npm; every Dependabot title starts with `chore(deps)` or `chore(deps-dev)` | Extends VT-D-020 and VT-D-041 |
| VT-D-052 | Base images are pinned by the digest of the multi-platform index, and every image build passes `--platform linux/amd64`; the web image smoke checks the result | The earlier pins were amd64 manifests, so Dependabot proposed the index of the same tag as an update. Applies to the Brief #04 builds too |
| VT-D-053 | OpenTelemetry 1.22.0 and xunit.v3 4.0.4; Aspire stays at 17.0.1 | The api's resource attributes were compared on 1.21.0 and 1.22.0 |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-009 | The ignore rules also hide security updates for Aspire and the pnpm image | Monthly manual check in the runbook; CI fails on High and Critical NuGet advisories |

## 2026-12-22, Brief #04

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-054 | The api image is built by the .NET SDK on the chiseled base with ICU, pinned by digest and updated with the .NET version | ADR-0008. The platform is set with `ContainerRuntimeIdentifier` only, so normal builds do not change |
| VT-D-055 | Images are built once, smoked, then pushed as an immutable full-SHA tag and `main` on one digest; no `latest` | ADR-0008; contract row 16 |
| VT-D-056 | `main` moves only while the commit is the head of the `main` branch; otherwise the run keeps the SHA tags, stays green and does not deploy. A head that cannot be read fails the run | ADR-0008. Differs from FinGuard |
| VT-D-057 | The Compose smoke migrates as an unprivileged role that owns its database, like the platform | ADR-0008 |
| VT-D-058 | The smoke runs under the platform's memory limits: api 52 MiB of 512, `web` 25 MiB of 64 | Measured on 2026-12-22 at the end of the smoke: about 10 requests, one api restart and one database loss. Not a load test |
| VT-D-059 | The deploy job exists and stays off until `DEPLOY_ENABLED` is `true`; `DOKPLOY_COMPOSE_ID` is a secret | Contract row 14. FinGuard has it as a variable, which GitHub prints in the public log |
| VT-D-060 | The api never tries Kerberos encryption with PostgreSQL | The chiseled image has no Kerberos library, and the attempt wrote plain text among the JSON logs. Found by the smoke |
| VT-D-061 | An oversized body to the api is a 401 for an anonymous caller, because no anonymous endpoint reads a body; above 128 KB nginx answers 413 with its own page | No endpoint is added to show the api's 413 |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-010 | Old SHA images stay in GHCR forever | Accepted now; revisit when storage or clutter matters |
| VT-R-011 | The deploy job is unproven until the first deploy | First deploy is by hand; then one manual run with `deploy: true` |

## 2026-12-22, first deploy

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-062 | VeriTier is live at `veritier.marcosoria.dev` and every green merge to `main` deploys. Contract rows 14 and 16–18 are done, so the exit gate of Phase 1 is met | Release `c366670`: `verify-release` 8/8 by hand and from CI, sign-in passed for the three roles and a guest, restore drill MATCH (1 table, 1 row), freshness 4/4, monitor DOWN and UP received. Closes VT-R-011. The drill is repeated when the database holds customer files |

## 2026-12-22, Brief #05

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-063 | Phase 2 is delivered in five slices, Briefs #05–#09; Submit arrives with the risk policy | No file is `Submitted` without screening and assessment |
| VT-D-064 | One file per document; the issuing country is captured to tell documents apart | ADR-0009; changes baseline section 4 |
| VT-D-065 | Fingerprint: HMAC-SHA256 with a key from the environment, without rotation | ADR-0009; completes VT-D-010 |
| VT-D-066 | A preparer is anyone who created or edited the file | Refines VT-D-008 |
| VT-D-067 | A commit requires its audit fact; appends are serialized with an advisory lock; `TRUNCATE` is rejected too | ADR-0010; completes VT-D-009 |
| VT-D-068 | Drafts are complete and valid; edits carry a version; failures are codes per field. A body or parameter that cannot be read is a 400 with `malformed_request` and no fields | |
| VT-D-069 | Closed lists for occupation, volume, source of funds and document type | Their weights come in Brief #08 |
| VT-D-070 | When two edits of one version add the same new preparer, PostgreSQL reports the preparer's key; it is answered as a stale version | EF Core inserts the preparer before it updates the file |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-012 | Losing the document hash key ends duplicate detection for existing files | Password manager; ADR-0009 |
| VT-R-013 | Whoever has both the key and the database can recover document numbers by trying them | The key is never in VeriTier's database, that database's backups or the repository. Dokploy's backup holds it in the same private bucket as the database backups, accepted because all data is synthetic |
| VT-R-014 | Audited writes run one at a time | Short transactions; measured with the seed data in Brief #09 |

## 2026-12-23, Brief #06

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-071 | Tailwind CSS 4 with semantic tokens only; no component library for now | ADR-0011; closes the open part of VT-D-039. shadcn/ui on Base UI is postponed: reconsider it at the first modal dialog, tabs or searchable select, expected in Phase 3 |
| VT-D-072 | Light and dark themes: the system's until the user chooses, applied before the first paint | ADR-0011 |
| VT-D-073 | VT monogram in FinGuard's style, as an SVG in the header and the favicon | |
| VT-D-074 | The server is the only validator; the SPA owns the wording of each code | Follows VT-D-068. An empty document number is left out, because the api answers `required` only to a missing one |
| VT-D-075 | Closed lists are one JSON file in the SPA, compared with Domain by a test | |
| VT-D-076 | Page titles never carry personal data, and forms never use GET | |
| VT-D-077 | Saving never redirects to Entra by itself, and every failure keeps the typed values; signing in again clears the form | ADR-0011. Reads may still redirect, as in ADR-0007 |
| VT-D-078 | The loaded access belongs to one signed-in user and is dropped on sign-out or when the user changes | `AuthSession` has an opaque `userKey` for this, never shown or logged |

## 2026-12-23, audit chain link

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-079 | A commit reads only the sequence and the hash of the last audit entry, so a release keeps saving after a newer one has written an action it does not know | Refines VT-D-067; ADR-0010. The canonical form and the stored data do not change. This release is the oldest safe rollback once a new action has been written; `docs/runbooks/release.md` |

## 2026-12-23, Brief #07

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-080 | Names are compared by the higher of sorted text and token alignment (pair minimum 0.80); threshold 0.88 | ADR-0012; replaces the comparison rule of VT-D-006. Neither the direction nor the word order changes a score |
| VT-D-081 | The list comes through a port from an embedded, synthetic edition; publishing copies it into an unchangeable version | ADR-0012. No code path changes a version; there is no database trigger |
| VT-D-082 | The newest version is active; only an Admin publishes | |
| VT-D-083 | The matching rule has a version number, stored with each run from Brief #08 on | |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-015 | Names in other alphabets do not match their Latin form | Known limit in ADR-0012; the synthetic list is in Latin letters |
| VT-R-016 | Common names give many weak hits | Measured with the seed data in Brief #09; the threshold belongs to the list version |

## 2026-12-23, Brief #08

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-084 | Releases learn a stored value before any release writes it. This one knows the status `Submitted`, which nothing creates yet, and refuses to edit a file that is not a draft. It also knows two invented countries, `XV` and `XY`, which can be chosen from now on | Extends VT-D-079 to every closed list; adds to baseline section 4. Measured with a `Submitted` row on release `186d86a`: the list and the detail answer 200 and only the edit fails, with a 500. Brief #08 expected the reads to fail. The risk of the two countries comes with the risk policy; `docs/runbooks/release.md` |
| VT-D-085 | Risk policy version 1: eight factors, three bands and the rules that raise a tier | ADR-0013; demo values. Settles the numbers that ADR-0003 and the baseline had as proposals |
| VT-D-086 | The risk policy is code, changed by pull request; an Admin does not publish it | ADR-0013; changes baseline section 2 |
| VT-D-087 | Real countries are not ranked; the two invented ones carry the country risk, `XV` increased and `XY` high | ADR-0013; adds to baseline section 4. A contribution stores the risk and the fields that caused it, never the country |
| VT-D-088 | Submitting makes a preparer | Extends VT-D-066; the file also records who submitted it and when |
| VT-D-089 | Runs keep references to list entries, not names | ADR-0013. A read joins the list version, which never changes |
| VT-D-090 | Audit format 2: list version, policy version and an evidence hash that covers the ids of the file, the run and the assessment | ADR-0014; extends VT-D-067. Entries of both formats verify in one chain, in any order |
| VT-D-091 | A name with nothing to compare is refused on saving and again on submission, as `invalid` on both names | ADR-0012, ADR-0013. A draft that has one must be corrected before it is submitted |
| VT-D-092 | `b1ff35ba903a98ef299a2d24424850f9237f94fa` is the oldest safe rollback once a file has been submitted | Completes VT-D-084; `docs/runbooks/release.md`. That build was run on 2026-12-23 on a database of the new release after submissions: it starts, reads the submitted file, answers 409 to its edit, and creates and edits others. The chain verified with its format 1 entries after format 2, and again after the return to the new release (220 entries, checked by a separate script) |
| VT-D-093 | The run, the assessment and the evidence are computed before the commit takes the audit lock | Refines VT-R-014. Measured on 2026-12-23 with 100 submissions, one after another, against 240 entries: 13 ms median, 16 ms at 95 %, 28 ms at most; the lock is held for 5, 6 and 15 ms. Development machine, Debug build, every SQL statement logged. Not a load test |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-017 | A file submitted by mistake cannot be corrected until Phase 3 | The second step says so; all data is synthetic |
| VT-R-018 | The weights are not calibrated against real outcomes | Demo values, labelled as such on the page and in ADR-0013 |
| VT-R-019 | `customer_files` keeps a copy of the tier and the points, which the evidence hash does not cover. A change of that copy alone goes unseen | The check in Phase 3 must also compare the copy with the newest assessment (ADR-0014) |

## 2026-12-23, Brief #09

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-094 | Demo data is created by a command of the api, through the use cases, by two demo users | ADR-0015; `docs/runbooks/demo-data.md`. An argument that the api does not know now shows the usage instead of starting a second api |
| VT-D-095 | Demo data has real times: the audit trail is never back-dated | ADR-0015 |
| VT-D-096 | The age of a demo customer fits the occupation all through 2026 | ADR-0015. Asked for by the owner before production was seeded, because that cannot be undone |
| VT-D-097 | Files are filtered by status and tier in the address; both are closed lists | No index: with 20,000 files the slowest filter took 2.2 ms in the database, and an index only brought it to 0.7 ms |
| VT-D-098 | The matching rule was measured with demo data; the threshold stays at 0.88 | ADR-0012; the owner's decision. 0.86 doubles the hits to recover 6 of 240, and 0.90 loses 11 more. Result for VT-R-016: 0 hits per customer with the demo names and 0.38 with names mixed from words of the list. Invented names do not predict the rate with real ones |
| VT-D-099 | The exit gate of Phase 2 is met | `PhaseGateTests` seeds a database and runs steps 1 to 5 of ADR-0014 over all of it; `e2e/seeded/phaseGate.spec.ts` does it in the browser. Result for VT-R-014: creating a file on the seeded database takes 4.1 ms (p50) and 5.7 ms (p95) one at a time, and 25.0 and 29.4 ms with 10 at once. Release build on a development machine; not a load test |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-020 | An initial instead of a first name loses 107 of 240 matches, and no measured threshold solves it | Known weakness in ADR-0012; a possible later change of the rule, with a new version |
| VT-R-021 | Demo data in production cannot be undone until Phase 4 can erase | A dry run and a backup first; `docs/runbooks/demo-data.md` |

## 2026-12-23, connections to PostgreSQL

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-100 | Each process opens at most 20 connections to PostgreSQL; `Maximum Pool Size` in the connection string overrides it | The default of Npgsql is 100, the same as the default `max_connections` of PostgreSQL, and idle connections stay open for 300 seconds. After 105 simultaneous creates the api held 98, and the seed command, a second process, was refused in CI (53300). With the limit it holds 20, all 105 succeed and the chain verifies. Creating a file with 10 at once, measured twice again: 24.6 and 24.0 ms (p50), 31.3 and 29.0 ms (p95); one at a time, 3.9 and 3.8 ms, 7.8 and 6.3 ms. These replace the times in VT-D-099 |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-022 | The PostgreSQL server is shared with other apps, and the total of their connections is not controlled from this repository | VeriTier takes at most 20 per process, 40 while the seed command runs. The limits of the other apps and of the server belong to `marcosoria-infra` |

## 2026-12-23, Brief #10

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-101 | One case per assessment with a hit or an Enhanced tier, opened in the commit of the submission | ADR-0016. 70 of the 200 demo files open one: 40 with hits and 30 Enhanced without |
| VT-D-102 | A case is finished in one step with a finding for every hit, and Domain derives the outcome. The outcome is stored once, in its own column | ADR-0016. A later change of the rule does not make old cases look changed |
| VT-D-103 | The reasons for a false positive are a closed list, without free text, and each must be true for the hit: a value that is the same or that the list does not have is refused | ADR-0016. When none is left, only a confirmed match or unclear is possible |
| VT-D-104 | Two names are the same when the whole normalized names are equal, not when the score is 1 | ADR-0016; the owner's decision after the review. The token alignment is also 1 when one name only lacks a part. Of the 15 demo cases with only weak hits, 12 can be dismissed |
| VT-D-105 | The file has no state `UnderReview`: the case has the state of the review | Changes baseline sections 2, 3, 4 and 5 |
| VT-D-106 | A commit takes one or more audit facts, never none | Extends ADR-0010; ADR-0016 |
| VT-D-107 | Finished cases have an evidence hash of their own, `veritier-case-evidence-v1`; the audit format stays at 2 | Extends ADR-0014, whose step 4 now selects entries by action. The check also compares state, starter, finisher and outcome with the entries |
| VT-D-108 | This release knows the states that Brief #11 writes, and no filter offers them | Applies VT-D-084 |
| VT-D-109 | Cases of earlier submissions are opened by the command `open-cases`, in the name of a system user without roles, at the real time | ADR-0016; `docs/runbooks/open-cases.md`. Run on a database seeded by `bfecb01`: 180 checked, 70 opened, 110 not needed; the second run opens none |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-023 | A release before this one opens no cases, so a rollback can leave files without one | The command opens them and the check finds them; measured with `bfecb01`, `docs/runbooks/release.md` |
| VT-R-024 | A reviewer who starts a case by mistake cannot decide on it | The page says so before starting |
| VT-R-025 | When the main name of an entry has one part more than the customer's and another name of the entry is equal, the run keeps the main name and `DifferentName` is accepted | None of the 332 names in edition `2026-12` does this. The solution is a tie-break in favour of the equal name, with a new version of the matching rule; decide it before publishing another edition |

## 2026-12-23, Brief #11

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-110 | A decision belongs to the file, never changes and is based on one assessment, which has at most one | ADR-0017 |
| VT-D-111 | One Domain rule says what a user can decide and why not; the command and the page use it. `decision-options` is the only query that loads aggregates, without tracking | ADR-0017; an exception to ADR-0002, named in `AGENTS.md` |
| VT-D-112 | Preparers of the file and workers of any of its cases never decide on it, at any tier and with any role. A user who can only read has a refusal of their own, `read_only` | ADR-0017; extends ADR-0004 |
| VT-D-113 | A confirmed sanctions match can only be rejected | Completes the rule of ADR-0013 |
| VT-D-114 | A confirmed PEP match sets a review every 12 months and does not change the tier. The next review counts from the date of the approval in UTC | Refines baseline section 4; ADR-0017 |
| VT-D-115 | An unclear finding needs a statement before an approval, stored as a boolean. The page names the entries that it covers | ADR-0017 |
| VT-D-116 | There are no notes in the MVP | Closes the open point of ADR-0016; changes baseline section 4 |
| VT-D-117 | The case has no states `Approved` and `Rejected` | Supersedes part of VT-D-108 |
| VT-D-118 | A file can be corrected and submitted again after a request for information | Closes VT-R-017; changes baseline sections 3 and 4 |
| VT-D-119 | The api sends no values of the customer with a case whose file waits for information or was submitted again | ADR-0017; the owner's decision. A notice alone could stand beside "Same" and two different dates |
| VT-D-120 | Whoever decides sees the finding of every hit above the form, and a request for information stands above "Edit" and "Submit again" | ADR-0017; the owner's decision after the review |
| VT-D-121 | Four-eyes is proven from the audit trail plus the link from a case to its file that the evidence covers | ADR-0017, step 11. It fails for a case that somebody worked on and that was moved to another file |
| VT-D-122 | `969e4bd0147b1796b6a84fa0abe9aa66f0343a99` is the oldest safe rollback once a decision is written | `docs/runbooks/release.md`. Run on 2026-12-23 on a database with the three states |
| VT-D-123 | The queue of decisions has no index of its own | Measured with the SQL of EF Core: at most 0.3 ms with 200 files and 1.4 ms with 20,000. Development machine; not a load test |
| VT-D-124 | E2E tests do not borrow data from other files | They pass with 1, 2 and the default number of workers |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-026 | A decision made by mistake cannot be undone | Two steps that say what happens; a rejected customer needs an owner's decision in Phase 4 |
| VT-R-027 | With one reviewer account, a file that this account prepared and that needs a reviewer cannot be decided | The page says why; the owner does not prepare files with it |

## 2026-12-23, Brief #12

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-125 | The check of the audit trail is part of the product, reads one snapshot and is run by an Admin, one at a time | ADR-0018, whose list of steps replaces those of ADR-0014, ADR-0016 and ADR-0017. It compares the copy of the tier and the points, which closes VT-R-019 |
| VT-D-126 | The head of the trail can be kept outside the system and proves later that no entry was removed. The page offers it only when everything matches | ADR-0018; reduces the gap named in ADR-0010. The second part is the owner's decision after the review |
| VT-D-127 | The preparers and the submission data of a file are checked against its entries, and a file that has entries but is not stored is a failure | ADR-0018. Neither was noticed before |
| VT-D-128 | Everyone signed in reads the history of a file; only an Admin reads the whole trail | ADR-0018; changes baseline section 2 |
| VT-D-129 | The history has no hash; only the whole trail has it | ADR-0018. Deviation from Brief #12, approved by the owner: the hash covers the user id and would confirm a guess of who "somebody else" is |
| VT-D-130 | A row that cannot be read is always a failure, and the groups that needed it count it as not checked. The same goes for a missing run, assessment or list | ADR-0018. A group of its own, "Stored values", so that an unknown action of a newer release does not break the chain |
| VT-D-131 | `CheckAuditTrail` is the second and last query that loads aggregates | An exception to ADR-0002, named in `AGENTS.md`; completes VT-D-111 |
| VT-D-132 | The check reads 1,000 rows at a time and keeps only what it compares | ADR-0018 has the measurement and its conditions. With 512 MiB and 20,000 files or more under load: 222 to 246 MiB for one check, 347 to 418 MiB for checks without a pause, 501 MiB when it read everything at once |
| VT-D-133 | `audit_entries` has an index on the entity and the sequence | ADR-0018. The history of a file: 8 to 13 ms without it and 0.12 ms with it, with 77,001 entries |
| VT-D-134 | Sign-in stays in `sessionStorage` | ADR-0007, reviewed after a remark of the owner |
| VT-D-135 | The exit gate of Phase 3 is met | `PhaseGateTests` does it by the api for every kind of decision, and `e2e/seeded/phaseGate.spec.ts` in the browser |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-028 | The check evaluates `ReviewCase.IsNeeded` again for old assessments. If that rule changes without a version, old files look wrong | The rule for Domain says that it needs a version first; ADR-0018 |
| VT-R-029 | The check cannot see a change of the personal or declared data of a file, of its times or its version, or of a published list | The page and ADR-0018 say so |
| VT-R-030 | Whoever controls the database and the kept heads can rebuild the trail unseen | Keep the head where the database owner cannot change it; `docs/runbooks/audit-check.md` |
| VT-R-031 | The memory of the check grows with the database. Checks without a pause, measured with up to 32,387 files, reached 418 MiB of 512 | One check at a time, and production has 202 files. Measure again before the database is that large |

## 2026-12-23, Brief #13

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-136 | Names are searched by the start of their words, with a text that travels only in a body and is kept only in memory | ADR-0019 |
| VT-D-137 | The three lists share one way to search, filter, order and count | ADR-0019 |
| VT-D-138 | "Decisions" shows files by their state, the waiting ones by default | ADR-0019; extends ADR-0017. `/api/v1/decisions` replaces `/api/v1/customer-files/waiting` |
| VT-D-139 | The rate limit comes from a measured session: 300 requests a minute for each signed-in user | ADR-0019; the owner's decision. Supersedes the 120 of VT-D-027. The 20 for an anonymous address stay |
| VT-D-140 | Customer data is not cached anywhere | ADR-0019. Confirms the present `no-store`; the queries take milliseconds |
| VT-D-141 | OpenAPI with Scalar in Development, and what the user sees during a short loss of the database, belong to Phase 5 | Agreed with the owner; changes baseline section 7 |
| VT-D-142 | On a small screen the filters and the order are closed and say how many are active; the name says how it is matched | The owner's decision after the review. At 375 px the first result went from 749, 865 and 889 px to 573, 601 and 625 px from the top, on files, cases and decisions |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-032 | Whoever can sign in can search the names of all customers | All data is synthetic, and guests already read every file. The limit slows down whoever opens every file, not whoever copies the lists |
| VT-R-033 | A search reads every name, so its time grows with the files | Measured with 20,000 files: p95 of 130 ms at most. An index or a stored column only when a measurement asks for it |

## 2026-12-24, Brief #14

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-143 | The state `InReview` is known one release before it is written | Applies VT-D-084. Release `b6ed467` was measured on 2026-12-24 with such a file. The three lists, the detail, the history and the past decisions of the file are a 200, and the api sends the state as it is; no state of "Decisions" has the file. The page of each of its cases, `decision-options`, an edit, a submission and a decision are a 500, and `?status=InReview` is a 400. The audit check reports one `unreadable_value` and counts the tier copy, the state and the preparers of that file as not checked. By its code, its web app shows "Unknown" |
| VT-D-144 | An approved file is reviewed by starting a review, which sends it through submission, screening, scoring and decision again. Submitting without a change is allowed, and a review cannot be cancelled | ADR-0020; changes baseline sections 2, 3 and 4: `Approved` is not final any more |
| VT-D-145 | A review can start early, with a reason from a closed list; from the due date on the reason is `Due` | ADR-0020. `NewScreeningList` is known by this release and refused, for Brief #15; applies VT-D-084 |
| VT-D-146 | Whoever starts a review is a preparer and never decides on that file. The way out of a file without a decider is another account with the role Reviewer | ADR-0020; extends ADR-0017. Production has two reviewer accounts, which also answers VT-R-027 |
| VT-D-147 | Nothing runs in the background: a file is due by comparing its date, in UTC, when somebody reads | ADR-0020. The queue has a cursor of a date and an id, and no index of its own: p95 of 129 ms at most with 20,000 files |
| VT-D-148 | The tier stays until the new submission and the date until the new decision. A request for information ends the date too | ADR-0020. The audit check, the queue and the page agree. A file that is submitted again or sent back leaves "Reviews", and the page says so |
| VT-D-149 | Release `9cda9038245b7d9e3c9a97785a80ae93e7fc9d6b` is the oldest safe rollback once a review was started | `docs/runbooks/release.md`. Run on 2026-12-24 on a database with reviews; they wait until the newer release returns |
| VT-D-150 | The header can be wider than the text of the page. "Sign out" and the theme button stay on its first line at every width, and at 1280 px so do all links of an Admin | The owner's decision after the review. `e2e/app/header.spec.ts` fails when the next link breaks it |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-034 | Preparers add up over the years, so few people may be left to decide on an old file | The confirmation says it before the start, and the page says why somebody is refused. Another reviewer account; `docs/runbooks/release.md` |
| VT-R-035 | Nobody is told that a review is due or overdue | The queue starts with the earliest date. Reminders are out of scope |

## 2026-12-24, Brief #15

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-151 | Approved files are compared with a new list by an analyst or a reviewer, in requests of 50 files, with a record and an audit entry for each file, also without news | ADR-0021; changes baseline sections 2 to 5 and 7. With 18,000 approved files: 0.47 s for one request (p95), 130 s for the whole run, and the audit lock is held for 6.4 ms by each commit (p95) |
| VT-D-152 | A hit is new unless the approval was based on the same reference with the same content. The three kinds are a new entry, a changed one, and an unchanged one that was no hit, always against the list version of the approval | ADR-0021. A later comparison without new hits ends the alert, and so does the start of the review |
| VT-D-153 | A comparison changes nothing in the file, and who runs it is not a preparer | ADR-0021; extends ADR-0004 |
| VT-D-154 | New hits make `NewScreeningList` the only reason of a review, also from the due date on. Without them it is refused | Changes ADR-0020 and VT-D-145 |
| VT-D-155 | A commit can have a condition, which reads the database again after the audit lock is taken. It closes the races between a comparison and the start of a review of one file | ADR-0021. The version of the file cannot do it, because a comparison does not change it. Every other commit works as before |
| VT-D-156 | Matching rule version 2: between equal scores of the names of one entry the higher sorted text wins, then the first | ADR-0012; closes VT-R-025. No score changes, and none of the hits measured. Past runs keep version 1 |
| VT-D-157 | The source has its editions in order, and the oldest one that is not published is offered. The seeder plans from the oldest published version | Changes ADR-0012 and ADR-0015. Edition `2026-12-24` has 246 entries: 6 of `2026-12` removed, 6 changed, 12 added |
| VT-D-158 | Release `3d2ab1f7620987eb5891abdada7b3f1929c11cdb` is the oldest safe rollback once a comparison was saved. No review is started there of a file that had new hits | `docs/runbooks/release.md`. Run on 2026-12-24 on a database with comparisons. It does not show new hits and accepts `RequestedEarly` for such a file |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-036 | Nobody is told that a list was published and files wait for the comparison | "Reviews" and the message after publishing say it |
| VT-R-037 | A file that was submitted before a publication is decided with hits of the earlier list, and "Decisions" does not say so | It counts as not compared once it is approved. The page of the file shows the list version of its screening |
| VT-R-038 | A weak hit needs a whole review to be dismissed | The number of new hits is measured: 2 of the 180 submitted demo files with edition `2026-12-24` |

## 2026-12-24, Brief #16

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-159 | The states `Closed` and `Erased` are known one release before they are written | Part A; applies VT-D-084. The personal and declared columns can be null, and a check in the database keeps every file whole or erased. Release `b2dbf42` was measured on 2026-12-24 with such files. With a closed one, its case page, options and commands are a 500. With an erased one, the whole list "Customer files" is a 500 too. It works as before on the new columns while they are filled |

## 2026-12-24, Brief #16, Part B

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-160 | An analyst or a reviewer ends the relationship with a customer. `Closed` is final, and the confirmation warns about a review without a decision and about new hits that nobody reviewed | ADR-0022; changes baseline sections 2 to 4. A warning and not a refusal: the owner's decision after the review |
| VT-D-161 | The periods are code with a version: 7 days after a rejection or a closing, 30 after the last change of a draft | ADR-0022. Demo values, not legal advice. Supersedes the "configurable period" of the baseline |
| VT-D-162 | An admin starts the erasure, 25 files for each request. Nothing runs in the background | ADR-0022; changes baseline section 6. With 5,000 of 20,000 files due: 1.0 s for one request (p95), 169 s for the run, and the audit lock is held for 6.3 ms by each commit (p95) |
| VT-D-163 | An erasure removes the values and every row that describes the person. The empty file, the audit entries and one record with counts and case ids stay | ADR-0022; closes VT-R-021. Of VT-R-026 this is left: a decision still cannot be undone, but a rejected customer can start again once the file is erased, after 7 days |
| VT-D-164 | A file whose rows do not agree with the trail is not erased | ADR-0022; the steps of ADR-0018 run on that one file |
| VT-D-165 | The audit check knows closings and erasures, and compares the time of the last change of a file with its last entry | Changes ADR-0018 and VT-R-029: only the creation time and the version are not covered now. The history of the code shows that every release since Brief #05 wrote both times from one instant |
| VT-D-166 | The cursor of "Decisions" has a time and the id of the file | ADR-0022. The id of an assessment or a decision in it could have opened the evidence of an erased file |
| VT-D-167 | After its commits an erasure clears the statistics of empty tables and runs `VACUUM (ANALYZE, INDEX_CLEANUP ON)`. A failure is shown and repeated | ADR-0022. `ANALYZE` alone kept values of the last customer in `pg_stats` of an empty table |
| VT-D-168 | Release `44c942c3a4b5dfd9a1c3ce8a0cdde85ffb8b3ca6` is the oldest safe rollback once a file was closed or erased | `docs/runbooks/release.md`. Run on 2026-12-24 with one of each: its audit check reports 10 failures and 7 rows not checked, all about those two |
| VT-D-169 | The exit gate of Phase 4 is met | `ErasureTests.Gate_CustomerWithEveryKindOfRow_LeavesNothingThatLeadsToThem`, beside another customer and with the only one in the database |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-039 | Ending the relationship with a customer who has new hits ends the alert without a review | The confirmation names the list version. The trail keeps the comparison and the closing until the erasure, and the entries after it |
| VT-R-040 | A restore brings erased data back, and "Retention" does not find drafts erased on request or files closed after the backup | The owner keeps their ids outside the VPS; `docs/runbooks/retention.md` |
| VT-R-041 | Traces of erased data can stay in the database without the page showing it: dead rows that an older snapshot saw, and a crash while another cleanup is finishing | The next erasure removes them; ADR-0022 |
| VT-R-042 | Nobody is told that files are due, and a refused file stays past its period | "Retention" shows both; `docs/runbooks/retention.md` |

## 2026-12-24, Brief #17, Part A

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-170 | The OpenAPI document is generated from the code, kept in `docs/api/openapi.json` and compared by a test. The integration tests also compare every answer that they receive with it | ADR-0023; completes the first part of VT-D-141. The comparison is only in the tests. It found one wrong declaration at once: a 429 has no `type` |
| VT-D-171 | The document and Scalar exist only in Development. Anywhere else nothing is registered and both addresses are a 404 | ADR-0023. Both packages are in the image, unused: 2.7 MB |
| VT-D-172 | The web app loads data without a library for server state. ADR-0024 says what we give up and what would change this | The owner asked for the record |
| VT-D-173 | A repeated write is safe because of versions and unique keys, without an `Idempotency-Key` | ADR-0025, with a table of every request and a test that sends each one twice. Not safe: creating again with another document number, or after the first file was erased |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-043 | The document says what the code declares, and a wrong declaration stays wrong | The comparison with every real answer of the tests. It does not find a declared code that never comes; on 2026-12-24 each of the 131 was received at least once |

## 2026-12-24, Brief #17, Part B

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-174 | A database that cannot be reached is a 503 with `Retry-After` and the code `unavailable`, and the api repeats nothing. Connecting has 5 seconds and a command 10 | ADR-0026. Before, it was a 500 after 15 s, or no answer in 45 s. One log line with the reason replaces those of EF Core, which had the address of the server |
| VT-D-175 | The web app repeats reads with growing pauses and says so. It never repeats a write, and the user continues a stopped run | ADR-0026. ADR-0024 stays, with the real sizes and how close `refresh` comes to changing it. After a lost answer, the form of a new file says to keep the document number (ADR-0025) |
| VT-D-176 | In a confirmation "Cancel" comes first and the final button is apart, in the colour of danger when it ends or erases something | ADR-0011. The owner closed a file by accident in the production test of Brief #16 |
| VT-D-177 | A process opens at most 20 connections: 19 in the pool and one for `/health` | Supersedes the pool of 20 in VT-D-100, for the limit of the platform (INF-D-040). `Maximum Pool Size` in the connection string still sets the pool, and then the one of `/health` comes on top. `/health` shares one attempt, because everybody can call it without a limit |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-044 | Many open pages ask at once when the database is back | Growing pauses with some chance in them, and the rate limit |
| VT-R-045 | A slow command or a full pool of ours looks like an outage to the visitor, while `/health` says "Healthy" | The log has the reason; `docs/runbooks/release.md` says how to read it |

## 2026-12-24, Brief #18, Part A

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-178 | The videos and the pictures come from a throwaway environment with a fixed story, `scripts/demo.ps1` | Production keeps every file that is submitted. The story starts with 200 files and 474 audit entries, and `DemoStoryTests` pins it |
| VT-D-179 | Dates of the past are written only there: by a test, never by a command of the api, and in a database that is gone afterwards | Changes ADR-0015. Production and `seed` keep real times, and the README says that the older dates are invented |
| VT-D-180 | The next start of the demo removes what a closed window left, and only what that run recorded or labelled. A foreign process on port 5173 is named and left alone | Enter and Ctrl+C clean up by themselves; a window that is closed cannot |
| VT-D-181 | The pictures of the README are taken by the Playwright project `readme` | A page that changed makes it fail. CI does not run it |
| VT-D-182 | `favicon.ico`, `apple-touch-icon.png` and the social preview are rendered from `favicon.svg` with the Chromium of Playwright | No image package |
| VT-D-183 | The manual smoke in production changes nothing | `docs/testing/manual-smoke.md` |
| VT-D-184 | The interview notes stay outside the repository | Changes the roadmap in baseline section 7 |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-046 | The pictures and the counts of the README get old, and CI does not notice | They have a date and one command each. `pwsh scripts/demo.ps1 -Screenshots` is an `[auto]` step of the manual smoke before each release |
| VT-R-047 | The story depends on the matching rule and on the list editions | `DemoStoryTests` fails first |

## 2026-12-25, Brief #18, Part B

| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-185 | The exit gate of Phase 5 is met when `v1.0.0` is tagged on the merge of this PR | Both videos are linked in the README. The production section of the manual smoke passed on 2026-12-25 on `21b0445`, and this PR changes only documents |
| VT-D-186 | A release is a tag on a commit that is already deployed, and its notes are a file in `docs/release-notes/` | `docs/runbooks/release.md`. No tag when the deploy does not pass, and a tag never moves |
