# Demo data

Creates 200 invented customers in production, through the use cases of the api (ADR-0015). The owner runs it.

**It cannot be undone in one step.** The data of a demo customer can be erased like that of any other, file by file or after its period
([retention.md](retention.md)). The empty files and the audit entries stay.

## Before
1. The deploy of the release with this command ended with `RESULT: PASS (8/8)`.
2. A screening list is published. The numbers below are for edition `2026-12` alone; see [With a second edition](#with-a-second-edition).
3. Run the `veritier` backup job by hand in Dokploy and wait until it ends.

## Dry run
On the VPS:

```bash
API=$(sudo docker ps -q --filter name=veritier --filter label=com.docker.compose.service=api)
sudo docker exec "$API" dotnet VeriTier.Api.dll seed --dry-run; echo "exit code $?"
```

It writes nothing. Expected on a database without demo data:

```text
Dry run: nothing is written. Screening list version 1, edition 2026-12.
Planned: 200 files, 180 of them submitted
  Draft: 20
  Clean: 130
  PlantedSamePerson: 24
  PlantedOnlyTheName: 16
  DeclaredPep: 6
  InventedCountry: 4
Skipped, already there: 0
To create: 200
To submit: 180
Tiers, cases and hits: known after a real run
Time: 1.1 s
Result: ready
exit code 0
```

Continue only with `Result: ready` and exit code 0.

## The real run
```bash
sudo docker exec "$API" dotnet VeriTier.Api.dll seed; echo "exit code $?"
```

The first lines are the same. Then:

```text
Skipped, already there: 0
Created: 200
Submitted: 180
Tiers: Simplified 77, Standard 47, Enhanced 56
Files with a case: 70
Planted hits found: 40 of 40
Unplanned hits: 0; planted files that also hit another entry: 8
Time: 4.6 s
Result: complete
exit code 0
```

Only the time can differ. A second run shows 200 skipped, 0 created and 0 submitted, with the same tiers and hits.

## With a second edition
The seeder plans from the **oldest** published version, because the plan depends on every entry of the list. So the 200 customers are the
same after another edition is published, and a second run adds nothing. When another version is active, it says so in its second line:

```text
Screening list version 1, edition 2026-12.
The active list is version 2, edition 2026-12-24. The plan is of the oldest one.
```

New files are screened with the active version. Measured on 2026-12-24:

| | `2026-12` alone | Seeded first, then `2026-12-24` published, second run | Both published, then seeded |
| --- | --- | --- | --- |
| Skipped | 0 | 200 | 0 |
| Created, submitted | 200, 180 | 0, 0 | 200, 180 |
| Simplified, Standard, Enhanced | 77, 47, 56 | 77, 47, 56 | 76, 47, 57 |
| Files with a case | 70 | 70 | 71 |
| Planted hits found | 40 of 40 | 40 of 40 | 40 of 40 |
| Unplanned hits | 0 | 0 | 1 |

- The unplanned hit is the customer at position 2, on `PEP-0081`. That entry was planted for the comparison of approved files (ADR-0021).
- The customer at position 12 was planned with a weak hit on `SAN-0019`, and the second edition makes it a strong one. The seeder accepts a
  hit that is stronger than planned only when the active version is not the one of the plan.

## After
1. In the browser, filter the Enhanced files and open one, as an analyst and as a guest.
2. Repeat the restore drill with `DB=veritier` (`restore-drill.md` in `marcosoria-infra`). Now it compares real rows.

## After an erasure
- **A second run creates an erased demo customer again,** because the document is free. It is a new file with a new id.
- A closed demo customer is skipped until the file is erased.
- The 20 drafts are due 30 days after they were seeded, unless somebody changed them.

## When it does not end with 0
| What it says | What to do |
| --- | --- |
| `Refused: no screening list is published.` | Publish one on the page "Screening lists" |
| `Left alone, a draft that is not as it was seeded: file <id>` | Somebody edited that draft, or a real file has a `DEMO` number. Nothing was changed in it. Look at the file; running it again does not help |
| `Refused: customer <position> (<kind>)` | Another process changed something at the same moment. Run it again |
| `Stopped by an unexpected <type>.` | Read the logs of the api and the database, then run it again: it completes what is missing |
| The usage, with exit code 2 | The command was mistyped. Nothing was done |

## Memory
The container has a limit of 512 MiB for both processes. Measured on 2026-12-23 with images of the branch that added the
command (two of the seven runs with its final code), on a development machine, without swap, while four clients read the
list without a pause:

| | MiB |
| --- | --- |
| Peak of the api alone, under that load | 88 to 91; once 172 |
| Peak of the api and the seed together | 179 to 185 in six runs; 262 in the one that began at 172 |

The memory of the processes themselves (anonymous) was the same in the high run, 81 MiB at its end. There was no
out-of-memory event and no restart, and every one of the 20,424 requests of those runs got a 200. The peak is below the
400 MiB from which the seed would need a heap limit, so the command has none.

## Connections
The api and the seed are two processes, and each opens at most 20 connections to PostgreSQL (VT-D-100). The seed works on
one customer at a time and was seen with one.
