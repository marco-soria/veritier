# ADR-0019: Finding files

- Status: Accepted
- Date: 2026-12-23

## Context
Somebody who knows a customer's name had to select "Show more" until it appeared. A name is personal data: it must not be in an
address or a log. Database extensions are forbidden (baseline section 6). The limit of 120 requests a minute was a guess, and
one customer file made up to eight.

## Decision
1. **The text goes in the body of a POST,** `/api/v1/{customer-files,cases,decisions}/search`, with the filters, the order and the
   cursor. The same lists without a text are a GET. An address never has the text.
2. **The web app keeps the text of each list in memory** while it is open, so Back finds the list as it was, from its first page. A
   reload or signing out forgets it. The filters and the order are in the address.
3. **Every word that was typed starts a word of the full name,** in any order, without regard to case or accents. A text has at least 2
   letters or digits and at most 100 characters. The page says so beside the name: "rurix" does not find "Zorurix".
4. **PostgreSQL normalizes both sides with one expression** (`NameSearch`): `normalize` NFKD, without marks and apostrophes, `lower`, a few
   letters that do not decompose, such as `ø` and `ß`, and everything that is not a letter or a digit as a space. It differs from
   `NormalizedName` of ADR-0012, for example it keeps honorifics; that does no harm, because both sides use it. The ids that match are
   a subquery of the one statement of each list and never travel to the api.
5. **It searches when the user asks,** with the button of the filters.
6. **One order, by time,** newest or oldest first. Files start with the newest, cases and waiting files with the oldest, and decided files
   with the newest decision.
7. **The first page has the total.** It can change while somebody reads. The cursor still finds the end.
8. **"Decisions" shows files by their state,** at `/api/v1/decisions`: waiting, approved, rejected or information requested. It replaces
   `/api/v1/customer-files/waiting`.
9. **First the pages stopped asking twice, then the limit was set** from a measured session: 300 requests a minute for each signed-in
   user. The anonymous limit stays at 20.

**The collation is `pg_c_utf8`,** which PostgreSQL has built in since version 17. It does not depend on the libraries of the operating
system. Production, the AppHost and the tests run version 18, and a test fails with a clear message on a server without it.

**A cursor is a position, not a memory of the criteria.** With another order, other filters or the cursor of another list, the caller
gets the items on the other side of that position, or none. It is never an error 500. The page drops the cursor when anything changes.

**A decision keeps the case and the assessment on the page,** which it does not change, and loads the history, the decisions and the
options again. If a decision is possible but the case that the page loaded is not finished, somebody finished it meanwhile: the page
offers no decision until it has loaded the findings.

## Privacy depends on settings of PostgreSQL
The text is a parameter, so a statement in the log of the server has `$1` in its place. That holds while these settings have these
values. The owner checked them in production on 2026-12-23.

| Setting | Value | Otherwise |
| --- | --- | --- |
| `log_statement` | `none` | Each statement is logged with its parameters |
| `log_min_duration_statement`, `log_min_duration_sample` | `-1` | Slow statements are logged with their parameters |
| `log_transaction_sample_rate` | `0` | Whole transactions are logged with their parameters |
| `log_parameter_max_length_on_error` | `0` | A statement that fails or is cancelled is logged with its parameters |
| Preloaded libraries | none | A library such as `auto_explain` can log parameters |

A test in Production configuration searches with success, with an error, cancelled and without a database, and finds the text in no log,
trace, address or answer.

## Measurement
On 2026-12-23, on a development machine, Release build, one request after another, 200 for each row. 20,000 files are 100 copies of the
demo data. Not a load test. `SeededMeasurement` runs it again. p95 in ms, with a target of 300:

| List | Files or cases | No criteria | Filters | Text | Text and filters |
| --- | --- | --- | --- | --- | --- |
| Customer files | 20,000 | 2.8 | 4.8 | 96.6 | 31.3 |
| Cases | 7,000 | 2.7 | 8.5 | 97.5 | 107.7 |
| Decisions, waiting | 11,000 | 61.9 | 46.1 | 129.2 | 93.9 |
| Decisions, approved | 5,600 | 17.5 | 14.9 | 104.2 | 101.5 |
| Decisions, rejected | 2,700 | 12.1 | 12.7 | 105.4 | 102.9 |
| Decisions, information requested | 2,700 | 12.6 | 15.0 | 105.8 | 103.2 |

Each is a first page with its total. Files with a decision were measured on a database of their own, where the files without a case had
been decided.

**The session was a script with chosen pauses, not a person.** It drove the real web app: 2.5 s to read each page of a file or a case,
and about 3 s for each decision.

| Session | Requests | Time | Busiest 60 s |
| --- | --- | --- | --- |
| Queue, search, ten files with their cases, three decisions | 196 | 98 s | 139 |
| Fifteen files one after another, without reading | 99 | 23 s | About 258 at that pace |

A file with a finished case makes 7 requests.

## Consequences
- 300 a minute is about twice the busiest minute of the session. It still stops a loop after 300 requests, and opening 20,000
  files one by one takes over an hour. **It does not stop somebody who copies the lists:** a page has 50 names, so 203 files are 5 requests at any limit.
- A search reads every name, so its time grows with the files (VT-R-033). A stored, normalized column took 2.9 ms instead of 44 ms in the
  database with 20,000 files. It is not worth a column with a second copy of the name today.
- **Customer data is not cached anywhere.** The queries take milliseconds, and a cache would be one more place to erase names from. The
  answers keep `no-store`.
- Whoever can sign in can search all names (VT-R-032).

## Rejected options
- **The text in the query string:** it stays in the history of the browser and in proxies.
- **`sessionStorage` or `history.state`:** names written to the browser.
- **The fuzzy rule of ADR-0012:** it answers "could this be the same person?" and would show names that nobody typed.
- **`pg_trgm` or `unaccent`:** extensions. **Reading every file into memory:** it grows with the files.
- **A request for each key:** personal data on its way for nothing.
- **Sorting by name or points:** a second cursor for each column, without a need. **Numbered pages:** they shift when a file is created.
- **Only a higher limit:** it hides the repeated requests.
