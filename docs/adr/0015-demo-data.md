# ADR-0015: Demo data

- Status: Accepted
- Date: 2026-12-23

## Context
An empty demo shows nothing. The data must follow the same rules as the work of a person, must be invented, and must not
stop the owner from approving files in Phase 3 (ADR-0004). The api container has no shell and publishes no port, and
nothing could be deleted when this was decided, so a mistake in production stayed.

## Decision
**A command.** `dotnet VeriTier.Api.dll seed` builds the same services as the api, works and ends. It opens no port and
does not migrate. `seed --dry-run` writes nothing. The api still starts without arguments or with settings as
`--key=value`; anything else shows the usage. Exit codes: 0 complete, 1 refused or incomplete, 2 wrong usage.

**An adapter.** `VeriTier.Adapters.DemoData` is a second driving adapter beside the endpoints. It calls the use cases, one
scope per customer, and never a repository or the database. Only Api refers to it. `FindCustomerFileByDocument` is a
use case that reads and has no endpoint.

**The customers.** 200, in fixed groups, the same for the same list edition; a test pins their hash. The plan is always made from
the **oldest** published version, because it depends on every entry: with the next edition 39 of the 200 would be others, and a
second run would add them (2026-12-24, Brief #15). Each file is still screened with the active list.
- Names are made of invented syllables. The planted ones come from the synthetic list.
- The age fits the occupation on every day of 2026: students 18 to 30, retired people 62 to 90, everybody else 22 to 67.
  A planted file of the same person keeps the date of birth of the entry and gets an occupation that fits it.
- Document numbers start with `DEMO`.

**Two demo users.** One creates and the other submits. No account has their ids, in Entra or in Development, so everybody
else can decide on these files.

**Real times.** Every entry says when it happened.

**One exception, outside production (2026-12-24, Brief #18).** `scripts/demo.ps1` starts a throwaway database for the videos and the pictures
of the README, and there the story begins 60 days ago. An explicit integration test writes it (`DemoFiles`), through the use cases and with a clock
of its own. **No command of the api can do this,** the database is gone when the script ends, and `seed` and production keep real times. The README
says beside the pictures that the older dates are invented.

**Running it again.** An existing document is skipped. A draft is submitted only if it is in its first version and equals
the plan in every field that can be read. Any other one belongs to somebody: it is left alone and reported.

**Output.** Counts, file ids and references to the list. Never a name, a document or a date of birth.

## Consequences
- The files pass the same validation, screening, scoring and audit as any other.
- All files have almost the same date, so the list does not look like months of work.
- The seed is a second process in the container of the api, within its memory limit. The peak of both is in
  `docs/runbooks/demo-data.md`.
- A demo customer can be erased like any other (ADR-0022). A second run then creates the customer again, because the document is free.
- When the active version is not the one of the plan, a planted hit can be stronger than planned, because a later edition can know more
  about an entry. With one version the check stays exact.
- A change to the generator changes the plan. A newer list edition does not. A file that was already submitted is skipped; a
  seeded draft that no longer equals the plan is reported as somebody's.
- The ages fit in 2026. In later years some students will be older than 30.

## Rejected options
- **An endpoint:** a permanent way to write 200 files.
- **Seeding at the start:** a surprise after a restart.
- **An SQL file or test helpers:** they skip the rules, the audit trail and the fingerprint key.
- **Dates spread over past months:** an audit trail with invented times contradicts its purpose. This holds for every database that stays.
- **The id of a real user:** that person could never approve these files.
- **A "seeded" flag in the database:** a column for something that the document number already says.
- **Lists of real first names and surnames:** a random pair is probably a real person.
