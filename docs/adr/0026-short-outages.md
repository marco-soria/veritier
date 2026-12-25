# ADR-0026: Short outages

- Status: Accepted
- Date: 2026-12-24

## Context
The database shares its server with other apps and is restarted now and then, and a deployment replaces the api. Before this decision a request without a
database was a 500 after 15 seconds, or had no answer after 45 when the database hung. A page said "could not be loaded", and only the user could go on.

## Decision
**The api says fast that it is not available, and repeats nothing.**
- A database that cannot be reached is a 503 with the code `unavailable` and `Retry-After: 2`. Connecting has 5 seconds and a command 10, unless the
  connection string says others. A database that hangs takes both: 15 seconds.
- `DatabaseOutage` decides by exception type and SQLSTATE, never by a message. A fault of ours, such as a broken constraint, stays a 500.
- A lost commit is a 503 too: the api cannot know whether it was saved. The whole of it was, or nothing (ADR-0010).
- The log has one line for each such request: `The database is not available`, with `CouldNotConnect`, `ConnectionLost` or `CommandTookTooLong`. Our own line replaces
  those of EF Core, which had the address of the server.
- These keep limits of their own: the lock and the commands of a migration, the audit check (30 seconds) and the cleanup after an erasure (60 seconds).

**`/health` has one connection of its own**, outside the pool, with 3 seconds. Everybody can call it without a limit, so all who ask at once share one attempt.
The pool has 19 connections, which makes the 20 for each process that the platform allows. When the connection string sets `Maximum Pool Size`, the one of
`/health` comes on top.

**The web app repeats a read and never a write.**
- "Not available" is a 502, 503 or 504, no connection, or a 404 that is not from our api. A 429 is not an outage and keeps its message.
- A read waits 2, 4, 8, 16 and 30 seconds, each up to half longer by chance and never shorter than `Retry-After`. Then it stops and waits for the user.
  A page that nobody sees does not ask.
- All parts of a page share one pause and one message: "VeriTier cannot be reached. Trying again…", with "Try now".
- What was on the page stays only when nothing was changed before the reload, and the message says that it can be out of date. After a submission, a decision, an
  end or an erasure the old state is never shown.
- A write is sent once. What was typed stays, and the page says that it may have been saved. When the next answer is a refusal, the page says that the
  change in the way may be the user's own (ADR-0025).
- "Reviews" and "Retention" stop their run and keep the sums. Only the user continues it.

## Measured
On 2026-12-24 on a development machine, with the same steps before and after:

| | Before | After |
| --- | --- | --- |
| Database stopped, a request | 500, mostly after 15 s | 503 after 0.02 to 2.0 s |
| Database stopped, `/health` | 503 after 15 s | 503 after 2.0 s |
| Database hangs, on an open connection | No answer in 45 s | 503 after 15.0 s |
| Database hangs, on a new connection | 500 after 15 s | 503 after 5.0 s |
| Database hangs, `/health` | No answer in 45 s | 503 after 3.0 s |
| No free connection on the server | 500 at once | 503 at once |
| Connection ended during the commit | 500, nothing saved | 503, nothing saved |
| A page says it | After about 15 s, two pages twice | After 0.2 to 2.4 s, once |
| A page goes on when the database is back | Only with "Try again" | By itself, after 1.1 to 7.3 s |

## Consequences
- **A command that is slow by our own fault looks like an outage to the visitor.** Only the log tells them apart: `CommandTookTooLong` while `/health` is healthy
  points at us. A full pool is `CouldNotConnect` there.
- **`/health` can say "Healthy" while the pool is full** and requests wait or fail. It says that the database answers, not that the api has a free connection.
- An erase run that loses the database takes up to 5 seconds more, because the cleanup tries to connect.
- A database that hangs during that cleanup holds the request for up to 60 seconds. nginx can answer 504 first, and the page treats it as an outage.
- When the database is back, every open page asks again. The part of chance in the pauses spreads them (VT-R-044).
- A new use of the database gets the 503 by itself. Its endpoint declares it, unless it says `NeedsNoDatabase()` (ADR-0023).

## Rejected options
- **Repeating in the api, with the execution strategy of EF Core:** it holds connections while the database is weak, the user waits without a word, and a commit whose
  answer was lost would run twice.
- **Repeating a write from the web app:** ADR-0025 makes it safe, but the refusal of the second one would hide that the first was saved.
- **Working offline or a queue of writes:** customer data would stay in the browser.
