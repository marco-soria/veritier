# Brief #13 — Finding files, cases and decisions

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-13-finding-files.md and execute it. Present your plan first and wait for my approval.`

## Goal
Somebody who knows a customer's name, or the kind of case they need, finds it in one step. Today the owner has to select
"Show more" until it appears. The three lists get a search by name, more filters, an order and a total. A normal session no
longer comes near the rate limit.

It is a short slice between Phase 3, which is closed, and Phase 4.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 4 and 5, and ADR-0002, ADR-0006, ADR-0012, ADR-0016 and ADR-0017.
- `main` is at `6d1a4bc`. Production has 203 files, 71 cases and 5 decisions.
- A name is personal data. It must not be in an address, a query string or a log (`AGENTS.md`), so a search needs a body.
- The lists are paged by a cursor, 50 at a time. Their filters are closed lists in the address and stay there.
- The limit is 120 requests a minute for each user (`appsettings.json`). One page of a customer file already makes about eight.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | The search text goes in the **body of a POST**. It is never in the address, so a reload loses it and the page says nothing false about it | A query string, which stays in the browser's history and in proxies |
| 2 | While the app is open, the text of each list is kept in memory: Back from a file finds the list as it was. Signing out clears it | `sessionStorage` or `history.state`: names written to the browser |
| 3 | **What matches:** every word that was typed starts a word of the full name, in any order, without regard to case or accents. At least 2 characters and at most 100 | The fuzzy rule of ADR-0012: it answers "could this be the same person?", and here it would show names that nobody typed |
| 4 | Both sides are normalized by the same SQL expression, with what PostgreSQL has built in | `pg_trgm` or `unaccent` (extensions are forbidden, baseline section 6); reading every file into memory |
| 5 | The search runs when the user asks, with the same button as the filters | A request for each key: many requests and personal data on the way for nothing |
| 6 | One order by time, newest or oldest first. Each list keeps its present default | Sorting by name or points: a second cursor for each column, without a need |
| 7 | The first page has the **total** of what matches: "50 of 203 files". It may change while somebody reads, and the end of the list is still the cursor | Numbered pages: they shift when a file is created |
| 8 | "Decisions" shows files by their state: waiting for a decision (the default), approved, rejected or information requested | A filter on the queue alone, where every file has the same state |
| 9 | First the pages stop asking twice for the same thing; then the limit is set from a measured session, with room to spare | Only raising the number |

## Filters after this brief
| List | Search | Filters | Default order |
| --- | --- | --- | --- |
| Customer files | Name | State, tier | Newest first |
| Cases | Name | State (open), tier, hits: strong, only weak, none | Oldest first |
| Decisions | Name | State (waiting), tier, and for the waiting ones how the case ended: no case, dismissed, sent to a reviewer | Oldest first while waiting; newest decision first for the others |

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint.
- No new packages. Invented data only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `6d1a4bc` or later and the tree is clean except for this brief. Create `feat/finding-files`.
2. The SQL expression that normalizes a name, checked with accents, `ñ`, `ß`, `ø`, apostrophes, hyphens, full-width letters and
   another alphabet. Say where it differs from `NormalizedName` and whether that matters for a search.
3. Whether the expression can run in the query, or needs a generated column: time with 200 and with 20,000 files, with and
   without the total. A column is one more copy of a name; if it is needed, it must be computed by the database, so that an older
   release still writes and Phase 4 still erases it.
4. How the api can offer the search without two copies of each list: the present `GET` for filters and a `POST .../search` for the
   same use case, or a better proposal. Which rule or test about addresses must know it.
5. The requests of every page, counted in the browser, and which of them ask for the same thing twice.
6. What PostgreSQL, EF Core, nginx and the browser write when such a request fails. The text must be in none of them.
7. Anything in this brief that contradicts an ADR, a rule file or the code.

## Tasks
### 1. Api
- The three lists take: text, filters, order and cursor. The answer has the items, the next cursor and, on the first page, the
  total.
- `%`, `_`, `\` and quotes in the text are characters like any other. An invalid text gives a field code and never repeats it.
- A cursor belongs to its order. With another order it starts again.
- The waiting files still follow `DecisionRule` in one place of SQL (ADR-0017). The other states show the newest decision: its
  kind, reason, time and next review, and whether it was "by you".

### 2. Web
- One shared control for the three lists: the name, the filters, the order, "Apply" and "Clear". It works by keyboard, at 320 px
  and in both themes. The name has `autocomplete="off"` and `spellcheck="false"`.
- The result is announced: "50 of 203 files shown." and "3 files shown." Nothing found says which criteria were used, without
  repeating the name in the title of the page, and offers to clear them.
- The filters and the order are in the address; the text is not. After a reload the text is empty and the filters stay.
- An address with a filter still opens the list that it names, as today.

### 3. Requests and the limit
- Remove the repeated requests of preflight 5.
- Record a normal session of a reviewer: open the queue, search, open ten files with their cases, decide on three. Report the
  requests a minute at a fast but human speed.
- Propose a new limit from that number, and say why it still stops a loop or a copy of the whole database. The owner approves the
  number **before** you change it. The anonymous limit stays.
- When the limit is reached, a page says how long to wait and does not lose what was typed.

### 4. Documents
- ADR-0019 "Finding files": decisions 1 to 9, the expression, the measurements and the new limit. It explains why there is no
  cache of customer data.
- Baseline sections 4 and 5, rule files (`api.md`, `frontend.md`, `persistence.md`), `README.md`, `docs/deployment-conventions.md` row
  13, the decisions delta.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | The text: too short, too long, only signs, spaces at the ends |
| Integration | A table of names and texts: order of the words, accents, case, `ñ`, hyphen, apostrophe, the start of a word and not its middle, special characters of `LIKE` |
| Integration | Each list with every filter alone, in pairs and with a text; both orders; no file twice and none missing over several pages, also when files are created in between |
| Integration | The total equals what the pages give. The waiting list and `decision-options` never disagree |
| Privacy | The text is not in logs, traces, addresses or errors: a valid search, an invalid one, a database that is down and a cancelled request, in Production configuration |
| Api | Each endpoint for guest, Analyst, Reviewer and Admin; no user id in any answer |
| Vitest | The text survives Back and not a reload or a sign-out; the requests of a customer file, counted, so that a repeated one cannot return |
| E2E | Find a customer by a part of the name without its accent; find a weak hit of the Standard tier with two filters; find an approved file in "Decisions"; axe in both themes; 320 px |
| Seeded E2E | The six filters that the owner needs for the videos, on the 200 demo files |

## Acceptance
- All suites, both smokes and the format checks pass. `scripts/e2e.ps1` passes with 1, with 2 and with the default number of workers.
  Report the counts.
- With 20,000 files, the p95 of each list with a text, filters and the total, and of one without them. The target of the baseline is
  300 ms.
- Screenshots of the three lists with criteria, with a total, with nothing found and with the limit reached, in both themes and at
  1280 and 375 px, in `D:\dev\projects\veritier-review\brief-13`. Stop there for the owner's review, **before** the documentation commit.

## Out of scope
Searching by document number, date of birth or any other value; suggestions while typing; saved searches; sorting by other columns;
numbered pages; exports; OpenAPI and Scalar, and what the user sees when the database is down for a moment (both in Phase 5).

## Commit plan
1. `docs: add brief 13`
2. `feat: search, filter and order the lists through the api`
3. `feat: find files, cases and decisions in the web app`
4. `perf: stop asking twice for the same data`
5. `feat: set the rate limit from a measured session`
6. `docs: record how files are found`

## PR
Title: `feat: find files, cases and decisions by name and filters`

Write the body to `.git/veritier-pr-body-13.md` from the template. Owner's commands:
```powershell
git push -u origin feat/finding-files
gh pr create --base main --head feat/finding-files --title "feat: find files, cases and decisions by name and filters" --body-file .git/veritier-pr-body-13.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/finding-files
```

## Owner steps after the merge
1. The deploy ends with `RESULT: PASS (8/8)`.
2. As the analyst: search "zorurix", and then a part of another name without its accents or in another order. Open a file and
   go back: the search is still there. Reload: only the filters stay. Look at the address: it never has the name.
3. In "Cases": state open, tier Standard, only weak hits. In "Decisions": state approved.
4. As the reviewer: open about fifteen files one after another. No message about too many requests.
5. As the admin: run the audit check with the kept head. It must match.

## Report back
Preflight results; test counts; the measurements; the proposed limit; the screenshots' path; IDs assigned; deviations; anything not
verified. End with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #13"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| Names are searched by the start of their words, with a text that travels only in a body and is kept only in memory | ADR-0019 |
| The three lists share one way to search, filter, order and count | ADR-0019 |
| "Decisions" shows files by their state, the waiting ones by default | Extends ADR-0017 |
| The rate limit comes from a measured session | ADR-0019; with the old and the new number |
| Customer data is not cached anywhere | Confirms the present `no-store`; the queries take milliseconds |
| OpenAPI with Scalar in Development, and the behaviour during a short loss of the database, belong to Phase 5 | Agreed with the owner; changes baseline section 7 |

| Risk | Mitigation |
| --- | --- |
| Whoever can sign in can search the names of all customers | All data is synthetic, and guests already read every file; the limit slows a copy down |
| A search reads every name, so its time grows with the files | Measured with 20,000; an index only when a measurement asks for it |
