# Brief #09 — Demo data and the Phase 2 exit gate

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-09-demo-data-and-phase-gate.md and execute it. Present your plan first and wait for my approval.`

## Goal
The demo looks alive: one command creates 200 invented customers with a known mix of tiers and hits, through the same use
cases as a person. Anyone signed in can filter the files. The errors of the matching rule and the speed of the list are
measured. This closes Phase 2: a seeded file goes from draft to submitted to assessed, all audited.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 4, 5 and 7, and ADR-0003, ADR-0010, ADR-0012, ADR-0013 and
  ADR-0014.
- `main` is at `494d1f0`. Production has list version 1 and a few files that the owner made by hand. They stay.
- The api container has no shell and publishes no port. The database is reachable only from the api. The owner can run a
  second process in that container with `docker exec`.
- Nothing can be deleted yet, so **seeding production cannot be undone**.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | A command of the api's own program: `dotnet VeriTier.Api.dll seed`. It builds the same services, does its work and ends, without opening a port | An endpoint (a permanent way to write 200 files); seeding at start (a surprise after a restart); an SQL file (it would skip the rules, the audit trail and the fingerprint key) |
| 2 | The generator is a new driving adapter, `VeriTier.Adapters.DemoData`. It calls the use cases, never a repository or the database | Test helpers in the product; writing rows directly |
| 3 | **Real times.** Every entry says when it happened | Dates spread over past months to look nicer: an audit trail with invented times contradicts its purpose |
| 4 | Two fixed demo users do the work, with ids that no real account has. The owner's accounts prepare nothing, so they can approve these files in Phase 3 | The id of a real user |
| 5 | Running it again adds nothing. Every seeded document number starts with `DEMO`; an existing one is skipped, and a run that stopped half way is completed | A "seeded" flag in the database |
| 6 | Names are built from invented syllables, with a set of their own | Lists of real first names and surnames: a random pair is probably a real person |
| 7 | The threshold does not change in this brief. The measurement goes to the owner, who decides | Tuning the rule and judging it with the same data |
| 8 | The list gets two filters, tier and status, in the query string: they are closed lists, not personal data | A search by name (personal data in a request needs its own design) |

## The 200 customers
Fixed random seed, always the same result for the same list edition:

| Group | Files | Purpose |
| --- | --- | --- |
| Drafts | 20 | Somebody has to finish them |
| Clean | 130 | Different occupations, volumes, funds and countries; all three tiers appear by points |
| Planted, same person | 24 | Strong hits, 12 sanctions and 12 PEP. The name varies: equal, a missing surname, another order, a typo, no accents, another name of the entry |
| Planted, only the name | 16 | Weak hits: another date of birth and nationality |
| Declared PEP | 6 | Enhanced by rule, without a hit |
| Invented countries | 4 | Two of increased and two of high risk |

- Each planted file knows the reference of its entry, so a test can check that the expected entry is hit.
- A clean file that gives a hit is an **unplanned hit**: it is counted and reported, not removed.
- Every value passes the same validation as the form. No free text.

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint. The owner seeds production.
- No new packages. Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `494d1f0` or later and the tree is clean except for this brief. Create
   `feat/demo-data-and-filters`.
2. How the program can run a command before the web server exists, and what happens today with an unknown argument.
3. That `docker exec` can run the command in the chiseled image, as its user, and the memory of both processes together
   against the 512 MiB limit.
4. Which plan PostgreSQL uses for the filtered list with 200 and with 20,000 files, and whether an index is worth it.
5. Anything in this brief that contradicts an ADR, a rule file or the code.

## Tasks
### 1. Generator and command
- `seed --dry-run`: prints what it would do and writes nothing. `seed`: does it. Any other command or option prints the
  usage and ends with an error.
- It needs a published list, and refuses with a clear message without one. It does not migrate: the running api did.
- The output has counts and references only, never a name, a document or a date of birth: planned, created, submitted,
  skipped, by tier, planted hits found and missed, unplanned hits, time.
- Exit code 0 only when everything it planned exists at the end.

### 2. Filters
- `GET /api/v1/customer-files?status=&tier=&after=`: exact names; an unknown value is a 400 with its field code.
- The page keeps the filters in its address, so that a reload and the Back button keep them. "Show more" follows them. An
  empty result says so and offers to clear the filters. The number of shown files is announced.
- An index only if preflight 4 shows that it helps. If so, an additive migration.

### 3. Measurements
Written to ADR-0012, with the method:
- On the 200 files: planted hits found and missed, and unplanned hits.
- On 5,000 generated customers against the 240 entries, in a test or script outside the product: hits per customer at
  thresholds from 0.84 to 0.96, strong and weak, and planted matches lost at each one.
- The time of the list, p50 and p95, unfiltered and with each filter, with the seeded database.

State plainly that invented names do not predict the rate with real ones.

### 4. The gate
- An E2E test on a seeded database: an analyst filters Enhanced files, opens a planted one and sees its hit; submits a
  seeded draft and sees its tier; a guest reads the same.
- An integration test seeds a database and runs steps 1 to 5 of ADR-0014 over all of it: the chain, the evidence of every
  assessment both ways, and the copy of tier and points on every file.

### 5. Documents
- `docs/runbooks/demo-data.md`: the owner's steps for production, as below, with the exact commands and expected output.
- ADR-0015 "Demo data" (decisions 1–6), the measurements in ADR-0012, baseline sections 5 and 7 (Phase 2 done, with its
  proof), `README.md` status, rule files, the decisions delta. VT-R-014 and VT-R-016 get their measured result.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | The same seed gives the same 200 customers; the group sizes; unique documents; every input is valid; each planted name differs from its entry as its group says |
| Integration | A first run, a second one that changes nothing, and one after an interruption between creating and submitting |
| Integration | A dry run writes nothing; without a list it refuses; a document of a real user with a `DEMO` number is left alone |
| Integration | The gate over the whole database |
| Architecture | The new adapter uses Application and Domain only; nothing refers to it but Api |
| Privacy | The command's output and logs have no name, document or date of birth |
| Api | Each filter alone and together, with paging; invalid values |
| Vitest and E2E | Filters by keyboard, in the address, after reload and Back; axe in both themes; 320 px |
| Compose smoke | `docker exec` runs `seed --dry-run` in the real image as its user; without a list it refuses with its exit code |

## Acceptance
- All suites, both smokes and the format checks pass; report the counts.
- The output of a dry run, a first run and a second run.
- Screenshots of the list with and without filters, in both themes and at 1280 and 375 px, in
  `D:\dev\projects\veritier-review\brief-09`, **before** the documentation commit.

## Out of scope
Cases (Phase 3 opens them for these files too), search by name, deleting or resetting demo data, changing the threshold or
the policy, load tests, dashboards and charts.

## Commit plan
1. `docs: add brief 09`
2. `feat: filter customer files by status and tier`
3. `feat: generate demo customers through the use cases`
4. `feat: add the seed command`
5. `test: prove the Phase 2 gate on a seeded database`
6. `docs: record demo data, measurements and the end of Phase 2`

## PR
Title: `feat: add demo data, file filters and the Phase 2 gate`

Write the body to `.git/veritier-pr-body-09.md` from the template. Owner's commands:
```powershell
git push -u origin feat/demo-data-and-filters
gh pr create --base main --head feat/demo-data-and-filters --title "feat: add demo data, file filters and the Phase 2 gate" --body-file .git/veritier-pr-body-09.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/demo-data-and-filters
```

## Owner steps after the merge
1. The deploy ends with `RESULT: PASS (8/8)`.
2. Run the `veritier` backup job by hand in Dokploy: seeding cannot be undone.
3. On the VPS, a dry run, and then the real one:
   ```bash
   API=$(sudo docker ps -q --filter name=veritier --filter label=com.docker.compose.service=api)
   sudo docker exec "$API" dotnet VeriTier.Api.dll seed --dry-run
   sudo docker exec "$API" dotnet VeriTier.Api.dll seed
   ```
4. In the browser: filter Enhanced files and open one, as an analyst and as a guest.
5. Repeat the restore drill with `DB=veritier` (`restore-drill.md` in `marcosoria-infra`). This time it compares real rows.

## Report back
Preflight results; test counts; the three outputs of the command; the measurements; the screenshots' path; IDs assigned;
deviations; anything not verified. End with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #09"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| Demo data is created by a command of the api, through the use cases, by two demo users | ADR-0015 |
| Demo data has real times: the audit trail is never back-dated | ADR-0015 |
| Files are filtered by status and tier in the address; both are closed lists | |
| The matching rule was measured with demo data; the threshold stays until the owner decides | ADR-0012 |
| The exit gate of Phase 2 is met | With the test that proves it |
