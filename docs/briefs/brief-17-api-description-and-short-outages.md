# Brief #17 — The description of the api, and short outages

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-17-api-description-and-short-outages.md and execute it. Present your plan first and wait for my approval.`

## Goal
The first brief of Phase 5. Somebody who opens the repository can read what the api does without starting it. And somebody who uses the web
app while the database or the api is away for a moment sees what happens, loses nothing and goes on by themselves.

## Two parts, two pull requests
They do not depend on each other. Part A changes nothing in production. Part B does.
- **Part A**: the OpenAPI document, Scalar in Development, and two decisions that exist only in the code.
- **Part B**: what the api and the web app do during a short outage, and safer confirmations of what cannot be undone.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 5 to 7, and ADR-0002, ADR-0007, ADR-0010, ADR-0011, ADR-0019, ADR-0021 and ADR-0022.
- `main` is at `b49f851`, deployed. Phase 4 is closed.
- Most handlers return `IResult`, so the types and the errors of their answers are not in any metadata. `Problems.cs` has every code.
- `Program.cs` needs a connection string and the document key, and migrates the database before it runs. A tool that starts the entry point
  to read the document would need both.
- The web app has no library for server state. `useLoad` (33 lines), `send` and `FindList` do the work, and customer data is cached nowhere
  (ADR-0019). No document says why there is no such library.
- Every write names the version that the user saw, or is refused when it is repeated. No document says so for the whole api.
- During the production test of Brief #16 the owner wanted to press "Cancel" and pressed "Yes, end it". Both buttons are side by side, the
  final one comes first and looks like any other main button.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | **The document is generated from the code by `Microsoft.AspNetCore.OpenApi`** and kept in the repository as `docs/api/openapi.json`. A test compares both and fails when they differ; one explicit command writes the file | Writing it by hand: it would lie soon. Generating it in the build: it starts the entry point |
| 2 | **The document and Scalar exist only in Development.** In any other environment nothing is registered and both addresses are a 404 | Showing them in production: the repository has the file, and the api of the demo needs a token anyway |
| 3 | Each endpoint names its answers: the type of a success and **the codes of its problems**, who may call it, and one sentence that says what it does | A document with only paths: it would say less than the code |
| 4 | The web app keeps its own parsers. No client is generated | A generated client: it trusts the api where the parsers check it |
| 5 | **No TanStack Query for now,** as an ADR with the reasons, the limits of what we have and what would change the decision | Adding it for the portfolio; saying nothing |
| 6 | **A repeated write is safe because of versions and unique keys.** ADR with a table of every command, and a test that repeats each one. No `Idempotency-Key` | A table of keys: another place with traces of customers, for a case that is covered |
| 7 | When the database cannot be reached, the api answers **503 with `Retry-After` and the code `unavailable`,** fast. A fault stays a 500 | A 500 for both: the web app could not tell "wait" from "broken" |
| 8 | **The api does not repeat anything by itself** | The retry strategy of EF Core: a commit has its own transaction and lock, and a lost answer is not a failed commit |
| 9 | **The web app repeats reads a few times and says so. It never repeats a write:** what was typed stays, and the user decides | Repeating everything |
| 10 | The confirmation of a final action has "Cancel" first and the final button apart, in the colour of danger and never only by colour | Typing a word to confirm: too heavy for a daily task |

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint.
- New packages: only `Microsoft.AspNetCore.OpenApi` and `Scalar.AspNetCore`, stable, from the official source, with their licence and what they bring.
  Report the versions with links. Any other one needs the owner's yes.
- Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan of both parts and wait)
1. `main` is up to date at `b49f851` or later and the tree is clean except for this brief. Create `docs/api-description`.
2. **Part A.** The present versions of both packages and what they add to the api image. Whether they can stay out of what production runs.
   Whether Scalar asks any host other than ours, for scripts, fonts, telemetry or a proxy, and how to turn that off.
3. **Part A.** The smallest way to describe answers and codes without a second list that can go wrong, and how a test proves that what an endpoint
   answers is what the document says. The integration tests already see almost every code.
4. **Part A.** Every write command and what a second equal request does today, from the code. Say where it is not safe.
5. **Part A.** For the ADR of decision 5: what `useLoad` does not do, and which present problem of the app a library would solve. Check the current
   documentation of TanStack Query for its cache, retries and repeated requests. If your answer is that we should use it, say so.
6. **Part B.** Measured today, with the containers of a development session: what the api answers, and after how long, when PostgreSQL is stopped,
   is starting, refuses for too many connections, or goes away during a commit. What the web app shows on each page then, on a load, a search and a save.
7. **Part B.** What a visitor gets while the api restarts, as in every deploy: from nginx, and whether the health of a container can take the whole
   app away when only the database is gone. Read `deploy/` and the files of `web`; do not touch the server.
8. **Part B.** Every use of `TwoSteps`, and which are final.
9. Anything in this brief that contradicts an ADR, a rule file or the code.

## Part A — `docs/api-description`
- The document has every endpoint under `/api/v1`, `/health` and `/alive`, OpenAPI 3.1, the bearer scheme, the roles of each endpoint in words, the
  closed lists as values, the cursors as opaque text, and no example with a value that looks like a person.
- Scalar at the address of the api in Development, without persisted tokens. `README.md` says how to open it and how to get a token there.
- Tests: the file is the generated document; every endpoint has a summary, answers and codes; what the integration tests receive is in the
  document; in Production both addresses are a 404 and no service is registered; no request leaves the machine.
- A test that sends every write twice, and what the second one answers.
- ADR-0023 "The description of the api", with decisions 1 to 4. ADR-0024 "Loading data in the web app", decision 5. ADR-0025 "Repeating a request",
  decision 6 with its table.
- Baseline sections 6 and 7, rules, index, `README.md`, the decisions delta.
- PR title: `feat: describe the api with openapi`.

## Part B — `feat/short-outages`
### Api
- One place recognises that the database cannot be reached, by the type and state of the exception and never by its text. It answers decision 7 within a
  few seconds. The log has one line for each and no value.
- A commit whose answer was lost is not called a failure: the web app says that it may have been saved.

### Web
- `ApiFailure` gets one more kind for "not available now": a 503, the 502 and 504 of a proxy, and no connection.
- **A read** waits and repeats a few times, with growing pauses, says "VeriTier cannot be reached. Trying again…" with a button to try now, and stops with
  a button when it gives up. What was on the page stays readable where it can. A page that is not visible does not repeat.
- **A write** keeps everything that was typed and offers to send it again. The runs of "Reviews" and "Retention" stop, say what was done and can be
  continued.
- The message appears once, also when several parts of a page fail, and a screen reader hears it once.
- After the return everything goes on without a reload of the page.
- Decision 10 in `TwoSteps`, for the actions that are final. The first focus is not on the final button.

### Documents
- ADR-0026 "Short outages", with decisions 7 to 9. Decision 10 in ADR-0011. The runbooks where they say what an outage looks like.

### Tests
| Kind | Proves |
| --- | --- |
| Unit | Which exceptions mean "unavailable", as a table, and that a fault of ours does not |
| Integration | PostgreSQL stopped, paused and refusing connections: a 503 with its code in time, nothing saved half, and the next request works after the return |
| Integration | The connection is lost during a commit: afterwards the change and its entry are both there or both missing, and the audit check is clean |
| Privacy | No value and no connection detail in the answer or the log |
| Vitest | Reads repeat and stop, writes never repeat, one message for a page, the pauses with a false clock |
| E2E | The database goes away and comes back during a list, a form and a run: nothing is lost, and axe in both themes at 320 px |
| E2E | A final action by mouse and keyboard: "Cancel" is reached first |

PR title: `feat: go on after a short outage`.

## Acceptance
- All suites, both smokes and the format checks pass, for each part. `scripts/e2e.ps1` passes with 1, with 2 and with the default number of workers.
- Part A: the link to the document in the report, and a screenshot of Scalar. Its documentation can be in the same PR without a stop.
- Part B: the table of preflight 6 again, after the change, and screenshots in `D:\dev\projects\veritier-review\brief-17`, in both themes and at 1280
  and 375 px: a list, a file and a form during an outage, after giving up, a stopped run, and the new confirmation. **Stop there for the owner's
  review, before the documentation commit.**

## Out of scope
A generated client; other versions of the api; the api document in production; working offline; queues of writes; a second database;
monitoring; the README with screenshots, the icons, the videos and the release (Brief #18).

## Commit plan
Part A:
1. `docs: add brief 17`
2. `feat: describe the api with openapi`
3. `test: repeat every write`
4. `docs: record how the web app loads data and what a repeated request does`

Part B:
1. `feat: answer 503 when the database cannot be reached`
2. `feat: wait for a short outage in the web app`
3. `feat: set the final step apart from cancel`
4. `docs: record short outages`

## PRs
Write the bodies to `.git/veritier-pr-body-17a.md` and `.git/veritier-pr-body-17b.md` from the template. Owner's commands for Part A:
```powershell
git push -u origin docs/api-description
gh pr create --base main --head docs/api-description --title "feat: describe the api with openapi" --body-file .git/veritier-pr-body-17a.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D docs/api-description
```
Part B starts when the owner says that Part A is merged. Its commands:
```powershell
git push -u origin feat/short-outages
gh pr create --base main --head feat/short-outages --title "feat: go on after a short outage" --body-file .git/veritier-pr-body-17b.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/short-outages
```

## Report back
Preflight results; versions with links; test counts; the measurements; the screenshots' path; IDs assigned; deviations; anything not verified. End
each part with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #17"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| The OpenAPI document is generated, kept in the repository and compared by a test | ADR-0023; completes VT-D-141 |
| The document and Scalar exist only in Development | ADR-0023 |
| The web app loads data without a library for server state, and when that would change | ADR-0024; the owner asked for the record |
| A repeated write is safe because of versions and unique keys | ADR-0025 |
| 503 with `unavailable` when the database cannot be reached, and nothing is repeated in the api | ADR-0026 |
| The web app repeats reads and never writes | ADR-0026 |
| A final button stands apart from "Cancel" | ADR-0011; the owner closed a file by accident in the production test of Brief #16 |

| Risk | Mitigation |
| --- | --- |
| Many open pages ask at once when the database is back | Growing pauses with some chance in them, and the rate limit |
| The document says what the code declares, and a wrong declaration stays wrong | The test that compares it with real answers |
