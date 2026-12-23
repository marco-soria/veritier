# Open the missing cases

Opens a review case for every file that an earlier release submitted without one (ADR-0016). The owner runs it, once after
the release with review cases and again after a rollback (`release.md`).

**It cannot be undone.** Each case adds an entry to the audit trail, which cannot be corrected.

## Before
1. The deploy of the release with this command ended with `RESULT: PASS (8/8)`.
2. Run the `veritier` backup job by hand in Dokploy and wait until it ends.

## Dry run
On the VPS:

```bash
API=$(sudo docker ps -q --filter name=veritier --filter label=com.docker.compose.service=api)
sudo docker exec "$API" dotnet VeriTier.Api.dll open-cases --dry-run; echo "exit code $?"
```

It writes nothing. Expected in production, after one line `To open: file <id>` for each case:

```text
Checked: 181
To open: 71
Already there: 0
Not needed: 110
Result: ready
exit code 0
```

- 70 of them come from the demo files. The other one is the file that the owner submitted: the restore drill counted 49
  hits in 181 runs, and the demo files explain 48 hits in 180.
- The numbers can be higher if files were submitted since. Those that this release submits already have their case.
- `Checked` is always `To open` + `Already there` + `Not needed`.

Continue only with `Result: ready` and exit code 0.

## The real run
```bash
sudo docker exec "$API" dotnet VeriTier.Api.dll open-cases; echo "exit code $?"
```

It says `Opened` instead of `To open`, and `Result: complete`. **`Opened` must be the same number as `To open` in the dry
run**, unless somebody submitted a file in between with the earlier release. A second run shows `Opened: 0`, and the same
number under `Already there`.

It took 1.9 s for 180 files on a development machine.

## After
In the browser:
1. As an analyst, dismiss a case with a weak hit and escalate one with a strong hit.
2. As a guest, read both.

Do not start cases with the reviewer's account: whoever works on a case cannot decide on it later.

## When it does not end with 0
| What it says | What to do |
| --- | --- |
| `Refused: file <id> (<reason>)` and `Result: INCOMPLETE` | Nothing was written for that file, and it is not in `Checked`. Run it again; if it stays, look at the file |
| `Stopped by an unexpected <type>.` | Read the logs of the api and the database, then run it again: it completes what is missing |
| The usage, with exit code 2 | The command was mistyped. Nothing was done |
