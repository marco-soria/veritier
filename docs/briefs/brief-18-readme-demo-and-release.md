# Brief #18 — README, demo environment and release v1.0.0

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-18-readme-demo-and-release.md and execute it. Present your plan first and wait for my approval.`

## Goal
The last brief of Phase 5. Somebody who opens the repository understands in two minutes what VeriTier does, how it is built and why it can be
trusted. The owner can record two videos, and repeat any scene, without touching production.

## Two parts, two pull requests
- **Part A**: the demo environment, the icons, the README with its screenshots and diagrams, and the manual smoke.
- **Part B**: starts when the owner sends the two video links. Links, the end of Phase 5 and the release notes. Then the owner tags `v1.0.0`.

## Context
- Read `AGENTS.md`, `.claude/rules/`, the baseline, the ADR index, `docs/deployment-conventions.md` and the runbooks.
- `main` is at `e263404bbc2242c561e7278a895e794b1aa9e91a`, deployed with `RESULT: PASS (8/8)`. The six production steps of Brief #17 passed on
  2026-12-24.
- The READMEs of the owner's other two apps are the model for the structure:
  <https://github.com/marco-soria/vestalign> and <https://github.com/marco-soria/finguard>, with `docs/architecture/overview.md` and
  `docs/testing/manual-smoke.md` in each. Read them, copy the structure and none of the content.
- The README of today says everything in one long paragraph, and has no picture and no diagram.
- `scripts/e2e.ps1` already starts a throwaway PostgreSQL, the api and Vite. `PastFiles` writes files with a clock of two months ago, but with two
  small editions of its own and names such as "Testperson".
- `public/` has only `favicon.svg`.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | **The videos and the screenshots come from one throwaway environment, `scripts/demo.ps1`.** Each start gives the same data | Production: a file that was submitted on camera stays there for ever, and changing accounts shows the Entra sign-in. The owner's Aspire database: it has data of its own and cannot be set back |
| 2 | The story is written **through the use cases of the api** with a clock in the past, by an explicit test like `PastFiles` | Writing rows with SQL: the audit check would fail. A new command in the api: it would be in the production image |
| 3 | The screenshots are a Playwright project of their own, `readme`, that no other run starts | Taking them by hand: they would soon differ from the app |
| 4 | Diagrams are Mermaid in the documents | Pictures of diagrams |
| 5 | `favicon.ico` and `apple-touch-icon.png` are rendered from `favicon.svg` by a script with the Chromium of Playwright | An image package, or a web service |
| 6 | The manual smoke has three places: development, Compose and production. **In production it changes nothing** | Creating a file in production for each release |
| 7 | The interview notes of the roadmap stay outside the repository, with the owner | Publishing them: they are for one reader |

## Environment rules
- Never push, open PRs, create tags or releases, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint.
- No new package. If you need one, stop and ask.
- Invented data only. Stop only what you started. No picture shows an email, an id of Entra or a path of the owner's machine.

## Preflight (report each result, then present the plan and wait)
1. `main` is at the commit above or later, and the tree is clean except for this brief. Create `docs/readme-and-demo`.
2. What `scripts/e2e.ps1` and `scripts/demo.ps1` can share, and the smallest way to do it. CI must keep running `e2e.ps1` the same way.
3. How to write the story below with the real editions and a clock in the past. The seeder plans from the oldest published edition, and
   PostgreSQL has the real time (see `RetentionWorld.Clock`). Give the exact numbers that result.
4. **The five takes below**, computed with the real rule: reference, score, strength, points and tier, with both editions.
5. What each page looks like at 1280 px, and which part of it belongs in a picture.
6. Every sentence of the README of today that is not true or not useful any more.
7. The counts of every suite today.
8. Anything in this brief that contradicts an ADR, a rule file or the code.

## Part A — `docs/readme-and-demo`

### A1. The demo environment
`pwsh scripts/demo.ps1` starts PostgreSQL in a container, the api in Development and Vite, on a database of its own. It writes the story, prints the
address, and waits. Enter ends everything and removes it. A second start gives the same story again.
- The web app is always at <http://localhost:5173>. If the port is taken, it says so and changes nothing.
- It prints two commands to stop and start only the PostgreSQL server inside the container, for the scene of the outage.
- `-Screenshots` takes the pictures of A3 and ends. **Never start or stop a container while a browser is open.**

The story when it is ready:

| What | Why |
| --- | --- |
| The 200 demo customers, seeded about 60 days ago with edition `2026-12` | The lists look like production, and the 20 drafts are due in "Retention" |
| One closed file with a hit, a case and a decision, due as well | The erasure removes more than drafts |
| At least 10 approved files. Two of them are `Blorihask Jaskihask`, born 1960-06-22, Chile, and `Grenumedran Zorurix`, born 1962-03-02, Uruguay | The comparison finds **exactly 2** files with new hits |
| Edition `2026-12-24` is published and active, and **no file was compared with it** | "Compare them now" is ready |
| Nothing refused: the audit check says "Everything matches." from the start, after the takes and after the erasure | It is the end of the video |

- **The development identities "Analyst" and "Reviewer" prepared, worked on and decided nothing on camera files,** so the story uses other users or "Second analyst".
- A test of the story proves the numbers, the state of every row of the table, and the audit check at the start.

The five takes. The owner creates one of these in the video; the others are for repeating it. All have nationality, residence and issuing country
Peru, a passport, `Salaried employee`, `5,000 to 19,999`, `Salary`, not politically exposed:

| Take | Given name | Family name | Date of birth | Document number | Close to |
| --- | --- | --- | --- | --- | --- |
| 1 | Dravomund | Sundovask | 1965-09-18 | VID-2026-A1 | `SAN-0042` |
| 2 | Olmeplo | Quilumemira | 1971-02-23 | VID-2026-B2 | `SAN-0087` |
| 3 | Ulvebreck | Mirviladova | 1974-11-19 | VID-2026-C3 | `SAN-0080` |
| 4 | Tarvechen | Quilumestra | 1995-05-08 | VID-2026-D4 | `SAN-0070` |
| 5 | Wexiquist | Grenatrel | 1940-07-14 | VID-2026-E5 | `SAN-0049` |

Expected for each, and **proved by a test**: one strong hit because of the date of birth, another nationality, **50 points**, which alone would be
Standard, and the tier Enhanced because of the rule about strong hits. If one differs, change the take and report it.

### A2. Icons
- `scripts/render-icons.mjs` writes `public/favicon.ico` (16, 32 and 48 px) and `public/apple-touch-icon.png` (180 px, opaque) from
  `public/favicon.svg`, and `docs/images/social-preview.png` (1280 × 640: the monogram, "VeriTier" and one line).
- `index.html` names the icons. The image smoke checks that nginx serves both with their type.

### A3. Screenshots, in `docs/images`
1280 px wide, light and dark, only the part that says something, with an alternative text that describes it. At most 300 KB each.

| Name | Shows |
| --- | --- |
| `customer-files` | The list with several states and tiers |
| `assessment` | The tier with its rule, the points by factor and the hit of take 1 |
| `case` | Take 1 side by side with the entry, and the answer |
| `decision` | The approval by the reviewer and the history of the file |
| `new-list` | "Reviews" after the comparison, with the 2 files with new hits |
| `audit` | "Everything matches." with the groups |

### A4. `README.md`
In this order, each section short, with links to the ADRs for the reasons:
1. Title, two sentences, the note about synthetic data, "Live demo" (anybody who signs up reads as a guest) and a line for the videos that says they follow.
2. **Status**: a table of phases 0 to 5 with state, scope, briefs and ADRs. Phase 5 is in progress until Part B.
3. **Screenshots**.
4. **How it works**: capture, screening, scoring and tier, case, decision by a second person, periodic review and new lists, retention, audit. One short
   paragraph each, with the numbers of the code.
5. **Architecture at a glance**: the diagram below and one line per main decision.
6. **What to look at in the code**: a table of 6 to 8 rows with what it proves and the link to the file. Four eyes in one rule, the audit entry
   in the same transaction, the check of the trail, the architecture tests, the search for erased values, the lost answer of a commit, build once.
7. **Try it**: locally, with `scripts/demo.ps1`, and what to do in five steps with take 1.
8. **Sign-in and privacy**. 9. **API**, with the groups of endpoints, the shape of errors and the limits. 10. **Deployment**: the VPS, CI/CD,
   rollback, backups and monitoring. 11. **Quality**: a table with suite, command and count, and what the guards prevent. 12. **Repository map**.
   13. **Working with AI agents**. 14. **Limits**: what it does not do, from the baseline. 15. **Documentation** and licence.

The diagram, to correct where the code says something else:

```mermaid
flowchart LR
  Browser(["Browser"]) --> Proxy["Shared Traefik, TLS<br/>(VPS only)"] --> Web["web: nginx<br/>React SPA, /api"] --> Endpoints
  Browser -. "sign-in" .-> Entra["Entra External ID"]
  Endpoints -. "checks tokens" .-> Entra
  subgraph Hexagon["api: .NET 10, one process"]
    Endpoints["Driving adapter<br/>endpoints and commands"] --> UseCases["Application<br/>use cases and ports"]
    UseCases --> Domain["Domain<br/>rules, policies, audit chain"]
    Persistence["Adapters.Persistence<br/>EF Core"] -. "implements ports" .-> UseCases
    Lists["Adapters.ScreeningLists<br/>synthetic editions"] -. "implements ports" .-> UseCases
  end
  Persistence --> DB[("PostgreSQL 18<br/>one database")]
```

`docs/architecture/overview.md`: the containers, the layers with what the tests enforce, the life of a customer file as a state diagram, a submission as
a sequence with its one transaction, and the deployment. Names as in the code.

### A5. `docs/testing/manual-smoke.md`
Steps with an id, the expected result, and who does it: `[auto]` for the agent or `[owner]`. The section "Last run" has the date, the commit and the result.

**Development (L)**, on `scripts/demo.ps1`: the whole story of take 1 from the draft to the approval; that whoever prepared or worked on a file is
refused; each role sees only its links; a guest changes nothing; the comparison; the erasure and the check; an outage and the return; both themes,
320 px and the keyboard; no personal value in the log of the api.

**Compose (C)**: what `compose-smoke.ps1` proves, and which containers have a port.

**Production (P)**, by account and **without changing anything**:

| # | Account | Step | Expected |
| --- | --- | --- | --- |
| P1 | None | Open the site in a private window; open `/version.json` and `/api/v1/version` | HTTPS, the home page, and both answers are the SHA of the release |
| P2 | Guest | Sign in; open a file with a tier | Reads it, and there is no button that changes anything |
| P3 | Analyst | Filter the files by tier, search for a name, open a case | The results fit, and the address never has the name |
| P4 | Analyst | Set the browser to offline, select "Apply", go online again | One message, the list stays, and it goes on without a reload |
| P5 | Reviewer | Open "Decisions" and a file that waits | The choices are there. **Do not decide** |
| P6 | Admin | Open "Retention"; start erasing something and select "Cancel" | Nothing is erased |
| P7 | Admin | Run the check in "Audit" with the newest kept head | "Everything matches." and "The kept head still matches." |
| P8 | Any | Change the theme, reload, and use a phone | The theme stays and nothing overlaps |

Run the `[auto]` steps of L and C and write the results. For P write what the owner reported on 2026-12-24 for `e263404` (P4, P6 and P7 passed; the
rest was not run) and leave the run of the release for the owner.

### A6. The other documents
Baseline (roadmap, decision 7), `AGENTS.md` (`demo.ps1`, the icons, the project `readme`), the rules for tests and frontend, `docs/adr/README.md`,
`docs/deployment-conventions.md` where a row is old, and the decisions delta.

### Tests
| Kind | Proves |
| --- | --- |
| Integration | The story: numbers, states, users and a clean audit check. The five takes, each to its hit, points and tier |
| E2E | The project `readme` runs the story of take 1 while it takes the pictures, so a page that changed makes it fail |
| Image | The icons are served |
| Documents | Every relative link of the README and the new documents resolves. Report how you checked it; add no package for it |

PR title: `docs: present the project with a readme, a demo environment and a manual smoke`

## Acceptance of Part A
- All suites, both smokes and the format checks pass. `scripts/e2e.ps1` passes with 1, with 2 and with the default number of workers.
- `scripts/demo.ps1` run three times gives the same numbers, and leaves no container and no process. Report how long it takes to be ready.
- Both diagrams and all pictures were seen as GitHub shows them, in both themes.
- **Stop for the owner's review before the documentation commits**, with the pictures, the icons and the draft of the README in
  `D:\dev\projects\veritier-review\brief-18`.

## Part B — `docs/release-v1`
Only when the owner has given both links.
- The line of the videos in the README, Phase 5 done in the README and the baseline, and "Last run" of the manual smoke with what the owner reports.
- `docs/release-notes/v1.0.0.md`: what it does, how it is built, the links, the limits, and the oldest release for a rollback.
- `docs/runbooks/release.md`: how the owner makes a release: merge, wait for `RESULT: PASS (8/8)`, tag that commit.
- PR title: `docs: link the videos and close phase 5`. After the deploy the owner runs:
```powershell
git switch main
git pull --ff-only
gh release create v1.0.0 --target (git rev-parse HEAD) --title "VeriTier v1.0.0" --notes-file docs/release-notes/v1.0.0.md
```

## Out of scope
New features; changes of the api or of a page, apart from the icons (report what you find); badges; a documentation site; a change of the data in
production; the videos themselves; the interview notes.

## Commit plan
Part A:
1. `docs: add brief 18`
2. `test: add a demo environment that starts the same every time`
3. `feat: add icons for browsers and phones`
4. `test: take the pictures of the readme`
5. `docs: rewrite the readme and add the architecture overview`
6. `docs: add the manual smoke`
7. `docs: record the demo environment` (the decisions delta, last)

Part B:
1. `docs: link the videos and close phase 5`

## PRs
Write the bodies to `.git/veritier-pr-body-18a.md` and `.git/veritier-pr-body-18b.md` from the template. Owner's commands for Part A:
```powershell
git push -u origin docs/readme-and-demo
gh pr create --base main --head docs/readme-and-demo --title "docs: present the project with a readme, a demo environment and a manual smoke" --body-file .git/veritier-pr-body-18a.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D docs/readme-and-demo
```
Part B:
```powershell
git push -u origin docs/release-v1
gh pr create --base main --head docs/release-v1 --title "docs: link the videos and close phase 5" --body-file .git/veritier-pr-body-18b.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D docs/release-v1
```

## Report back
Preflight results; the exact numbers of the story and of each take, **because the owner's recording guide depends on them**; test counts; the path of the
pictures; IDs assigned; deviations; anything not verified. End each part with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #18"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| The videos and the pictures come from a throwaway environment with a fixed story | `scripts/demo.ps1`; production keeps every file that is submitted |
| The pictures of the README are taken by a Playwright project | A page that changed makes it fail |
| The icons are rendered from the SVG | No image package |
| The manual smoke in production changes nothing | `docs/testing/manual-smoke.md` |
| The interview notes stay outside the repository | Changes the roadmap of the baseline |

| Risk | Mitigation |
| --- | --- |
| The pictures and the counts of the README get old | They have a date and one command each |
| The story depends on the rule and on the editions | The test of the takes fails first |
