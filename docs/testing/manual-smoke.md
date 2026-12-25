# Manual smoke

What to check by hand or with one command before a release. `[auto]` is for the agent and `[owner]` for the owner. The results are in
[Last run](#last-run).

## Development (L)

L1 is one command. **Run it before each release:** CI does not start it, and it fails when a page no longer shows what the README says. For the
others start `pwsh scripts/demo.ps1` and open <http://localhost:5173>. The first take is in the [README](../../README.md#try-it).

| # | Who | Step | Expected result |
| --- | --- | --- | --- |
| L1 | [auto] | Run `pwsh scripts/demo.ps1 -Screenshots` | Take 1 goes from the draft to the approval, the comparison and a clean check. It writes the 12 pictures in `docs/images`. Look at them before you commit them |
| L2 | [auto] | Start `pwsh scripts/demo.ps1` | "Customer files" shows 50 of 200 files, and the numbers are those that the script prints |
| L3 | [auto] | Create and submit take 1 as "Analyst" and finish its case as "Second analyst". Open the file as each of them | Both read why they cannot decide, and there is no button "Decide". The api answers 403 `prepared_by_you` and `worked_by_you` |
| L4 | [auto] | Sign in with each role | Only the Admin has "Retention" and "Audit". The others have the same six links |
| L5 | [auto] | Open the file as "Guest", and try to change something with the api | No button in the page. Deciding, creating, comparing, erasing, checking and publishing are a 403 |
| L6 | [auto] | As "Reviewer", select "Compare them now" in "Reviews" | "The comparison is complete. 12 approved files compared with version 2, 2 with new hits." |
| L7 | [auto] | As "Admin", erase the 21 files that are due in "Retention" | "The run is complete. 21 files erased." and "No file is due." |
| L8 | [auto] | Run the check in "Audit" | "Everything matches." and "21 files were erased. …" |
| L9 | [auto] | Open "Customer files", stop the database with the printed command, select "Apply", and start it again | One message, the list stays, and it goes on without a reload |
| L10 | [auto] | Open every page of the Admin in both themes and at 320 px | axe finds nothing, and nothing scrolls sideways |
| L11 | [auto] | Sign in, find a file by name, open it and approve it, with the keyboard only | It works, and the address never has the name |
| L12 | [auto] | Search the log of the api for the name parts of all files and the values of take 1 | None is there. The log is in `veritier-demo` in the folder for temporary files, while the demo runs |
| L13 | [auto] | End the demo with Enter, and another one with Ctrl+C | No container, no process, no log and no record is left |

## Compose (C)

| # | Who | Step | Expected result |
| --- | --- | --- | --- |
| C1 | [auto] | Run `pwsh scripts/compose-smoke.ps1` | "The Compose smoke passed every check." It covers the images, the migrations with an unprivileged role, the limits, the proxies, the headers, a loss of the database and the logs |
| C2 | [auto] | Read `deploy/compose/docker-compose.yaml` | Neither `api` nor `web` has `ports`. Only the smoke publishes one, for `web`, with its own overlay |

## Production (P)

**These steps change nothing.** Production keeps every file that is submitted, so take 1 belongs in the demo environment.

| # | Who | Account | Step | Expected result |
| --- | --- | --- | --- | --- |
| P1 | [owner] | None | Open the site in a private window; open `/version.json` and `/api/v1/version` | HTTPS, the home page, and both answers are the SHA of the release |
| P2 | [owner] | Guest | Sign in; open a file with a tier | Reads it, and there is no button that changes anything |
| P3 | [owner] | Analyst | Filter the files by tier, search for a name, open a case | The results fit, and the address never has the name |
| P4 | [owner] | Analyst | Set the browser to offline, select "Apply", go online again | One message, the list stays, and it goes on without a reload |
| P5 | [owner] | Reviewer | Open "Decisions" and a file that waits | The choices are there. **Do not decide** |
| P6 | [owner] | Admin | Open "Retention"; start erasing something and select "Cancel" | Nothing is erased |
| P7 | [owner] | Admin | Run the check in "Audit" with the newest kept head | "Everything matches." and "The kept head still matches." |
| P8 | [owner] | Any | Change the theme, reload, and use a phone | The theme stays and nothing overlaps |

## Last run

| Section | Date | Commit | Result |
| --- | --- | --- | --- |
| L1 | 2026-12-25 | `21b0445` | Passed, on Windows. The pictures differ from the committed ones only in the times of the run, so those stay |
| L | 2026-12-24 | The branch of Brief #18, Part A, before its merge | L1 to L13 passed, on Windows. An agent ran them with scripts, not by hand. L12 looked for 438 values |
| C | 2026-12-24 | The branch of Brief #18, Part A, before its merge | C1 and C2 passed |
| P | 2026-12-25 | `21b0445` | P1 to P8 passed, as the owner reported. P7: 488 entries, 203 files, no problems, and the kept head still matches |

**The commit of `v1.0.0` is a later one:** the merge of Part B of Brief #18. It changes only documents, so this table keeps the commit that was tested.
