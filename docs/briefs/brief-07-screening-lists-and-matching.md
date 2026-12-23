# Brief #07 — Screening lists and name matching

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-07-screening-lists-and-matching.md and execute it. Present your plan first and wait for my approval.`

## Goal
An admin publishes a version of the synthetic sanctions and PEP list, and everyone signed in can read it. Domain can
compare a customer with a list version and return explained hits, always the same ones for the same input. Nothing is
screened yet: Submit uses this in Brief #08.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 2–5, ADR-0001, ADR-0003, ADR-0010 and ADR-0011.
- `main` is at `9173227`: customer files, the audit chain and their screens are live.
- This is the first port with an adapter that is not the database. It shows why the architecture is hexagonal: a vendor's
  list could replace the synthetic one without touching Domain or Application.

## A change to a domain rule
The baseline compares the names with their tokens sorted, as one text (Jaro–Winkler, 0.88). Measured on 2026-12-23 with
invented names, that rule **misses real matches**, which is the worst error in screening:

| Customer | List | Sorted text | New rule |
| --- | --- | --- | --- |
| Zorvan Quillmar | Zorvan Quillmar Bestrane | 0.719 | 1.000 |
| Zorvan Quillmar | Zorvan Aldrec Quillmar Bestrane | 0.517 | 1.000 |
| Belmira Tostrevo | Velmira Tostrevo | 0.542 | 0.956 |
| Anselka Delatrovene | Anselka de la Trovene | 0.981 | 0.981 |
| Zorvan Quillmar | Zorvan Tostrevo | 0.585 | 0.585 |
| Zorvan Quillmar | Belmira Quillmar | 0.573 | 0.573 |

A missing second name or surname lowers the sorted score too much, and a typo in a first letter changes the order of the
tokens. On 60,000 unrelated pairs of a deliberately dense set, 0.88 gave 37 false pairs with the old rule and 53 with the
new one. More hits to dismiss is the accepted price of not missing one.

**New rule: the higher of two scores.**
1. *Sorted text*, as in the baseline.
2. *Token alignment*: pair each token of the shorter name with a different token of the longer one, taking the best pair
   first. The score is the average of the pairs, weighted by the length of the shorter name's tokens. It is 0 when the
   shorter name has fewer than two tokens or any pair scores below **0.80**.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | The rule above. The threshold stays at 0.88 and is stored with each list version | Sorted text alone (misses); alignment alone (misses joined particles and initials); a higher threshold now, before the seed data of Brief #09 can measure it |
| 2 | Best pair first, with ties decided by position | Trying every pairing: a long name would make it explode |
| 3 | The score is rounded to 4 decimals and **then** compared, so the number shown is the number that decided | Comparing the unrounded value |
| 4 | Port `IScreeningListSource`, implemented by a new project `VeriTier.Adapters.ScreeningLists` with the edition as an embedded JSON file | A file upload (the body limit is 64 KB, and it adds an attack surface); rows in a migration (publishing would be a deploy, without an author) |
| 5 | Publishing copies the edition into the database as a new version that never changes. The same edition cannot be published twice | Reading the source on every screening: past runs could not be explained |
| 6 | The newest version is the active one | An "active" switch, one more state to audit |
| 7 | A list entry has a reference, a kind (`Sanctions` or `Pep`), one main name, other names, and an optional date of birth and nationalities. At most one hit per entry, with its best name | One hit per name: the same person several times |
| 8 | The matching rule has a version number in code. Brief #08 stores it with each run | Only the list version: a later change to the code would silently change the meaning of old runs |
| 9 | Publishing writes one audit entry in the current format. The entity id is the version's id | A new audit format now; Brief #08 decides whether runs need one |

## Name normalization
In this order, the same for customers and list entries, and without the machine's culture:
1. Unicode decomposition, combining marks removed, lower case (invariant).
2. A fixed table for letters that do not decompose: ß→ss, æ→ae, œ→oe, ø→o, đ→d, ð→d, ł→l, þ→th, ı→i.
3. Apostrophes removed; hyphens, periods and any other non-letter become a space; split into tokens.
4. Honorifics removed only at the start, and only while at least two tokens remain: mr, mrs, ms, miss, dr, prof, sir, sr,
   sra, srta, don, dona, ing, lic.

Other alphabets stay as they are: there is no transliteration. Record it as a known limit.

Jaro–Winkler: prefix weight 0.1, up to 4 characters, applied only when Jaro is above 0.7. Reference values: MARTHA/MARHTA
0.9611, DWAYNE/DUANE 0.8400, DIXON/DICKSONX 0.8133.

## Hits
- **Strong:** the score reaches the threshold, and the date of birth or a nationality is the same.
- **Weak:** only the name reaches the threshold.
- A hit has the entry's reference and kind, the name that matched and whether it is the main one, the score, what
  corroborates it (date of birth, nationality) and its strength.
- Order: strong first, then score, then reference.

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint. The owner does that.
- Every name is **invented**, built from made-up syllables. Never copy or adapt a real list, a real person or a real case.
- Names on a list are treated as personal data: never in logs, traces, exceptions, URLs or titles.
- No new packages. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `9173227` or later and the tree is clean except for this brief. Create
   `feat/screening-lists-and-matching`.
2. How Npgsql and EF Core map a list of texts to a PostgreSQL array here, reads through `AsNoTracking` included.
3. Which architecture tests must learn about the new adapter project.
4. The numbers of the table above with your own implementation, before anything else is built. If one differs by more than
   0.001, stop and report.
5. Anything in this brief that contradicts an ADR, a rule file or the code.

## Tasks
### 1. Domain
- Normalization, similarity and matcher as above, with the matcher's version number.
- `ScreeningListVersion` with its entries, and `Screen(customer, list)` returning the hits. Nothing personal through
  `ToString()`.
- The cost is bounded: a 100-character name of one-letter tokens against the whole list must not block a request. Measure
  it.

### 2. Application
- Use cases: `GetAvailableEdition`, `PublishScreeningList`, `ListScreeningLists`, `ListScreeningEntries`.
- Ports: the source, a repository and a query port. The unit of work and its outcomes are shared now, so move them out of
  the customer files namespace.
- An edition that breaks the rules (a duplicate reference, an unknown country, an empty name) is not published. It is a
  fault of the source, so it throws, without the names in the message.

### 3. Adapters
- `VeriTier.Adapters.ScreeningLists`: edition `2026-12` with 240 entries, 160 sanctions and 80 PEP. Some have other names,
  diacritics, three or four names, and no date of birth or nationality. A committed script generates it from a fixed seed.
- A test pins the SHA-256 of the released file: an edition never changes; a correction is a new edition.
- Persistence: an additive migration `ScreeningLists`. Version number and edition are unique. Two admins who publish at the
  same time end with one version and one conflict.

### 4. Api
| Endpoint | Policy | Answers |
| --- | --- | --- |
| `GET /api/v1/screening-lists` | `SignedIn` | 200: versions, newest first, without entries |
| `GET /api/v1/screening-lists/{id}/entries?after={reference}` | `SignedIn` | 200: at most 50; 404 |
| `GET /api/v1/screening-lists/available` | Admin | 200: edition, date, number of entries, and whether it is published |
| `POST /api/v1/screening-lists` | Admin | 201; 409 `edition_already_published`, with the existing id; 409 `edition_changed` when the body names an edition that is not the available one |

New policy `PublishScreeningLists`, built on `SignedIn`. All answers are `no-store`.

### 5. Screens
- Navigation gets "Screening lists" for everyone signed in.
- `/screening-lists`: versions with number, edition, date, entries and threshold; the newest one marked as active. An
  Admin sees the available edition and publishes it in two steps on the page: the second one says that it cannot be undone.
- `/screening-lists/:id`: the entries with reference, kind, names, date of birth and nationalities, and "Show more". It
  says that every name is invented.
- Reuse the controls and patterns of Brief #06. No new colours.

### 6. Documents
- ADR-0012 "Name matching and screening lists", with the measurements. It replaces the comparison rule of ADR-0003; the
  rest of ADR-0003 stands. Baseline section 4 follows it.
- Rule files where a pattern is now fixed, `AGENTS.md` layout if needed, `README.md` status and the decisions delta.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | Reference values of Jaro and Jaro–Winkler, equal, empty and one-letter texts |
| Unit | Normalization: every row of the table, honorifics at the start only, "Don" as a real name with one surname, Turkish and Spanish machine cultures |
| Unit | **A table of at least 40 labelled pairs**, half the same person and half not, with the expected side of the threshold. Known errors are in it, labelled as such |
| Unit | Boundaries: score at 0.8799, 0.8800 and 0.8801; token pair just below, at and just above 0.80 |
| Unit | Strong and weak: date of birth only, nationality only, both, neither, and an entry without either |
| Unit | One hit per entry with its best name; the order; the same result when the entries are shuffled |
| Unit | `ToString()` of the new types shows no name |
| Integration | Publishing saves the version, all entries and one audit entry, or nothing; the race; the chain still verifies |
| Api | Every endpoint against no token, guest, Analyst, Reviewer and Admin; paging shows every entry once |
| Architecture | The new adapter references Application and Domain only, and the projects on disk are all listed |
| Privacy | The capturing test publishes, reads and fails without a list name in logs, traces or failure bodies |
| Vitest and E2E | An Admin publishes and sees it; others see no way to publish; axe in both themes; 320 px |

## Acceptance
- All suites, both smokes and the format checks pass; report the counts.
- The table of labelled pairs in the Close-out, with the score of each pair.
- Time of `Screen` for one customer against the 240 entries, and for the worst case.
- Screenshots of both pages in both themes, outside the repository, **before** the documentation commit.

## Out of scope
Submit, saved runs and hits, risk scoring, cases, a search box to try names, re-screening (Phase 4), transliteration,
editing a published list, uploading a list, and any real list.

## Commit plan
1. `docs: add brief 07`
2. `feat: compare names by sorted text and token alignment`
3. `feat: screen a customer against a list version`
4. `feat: publish versions of the synthetic screening list`
5. `feat: expose screening lists through the api`
6. `feat: show and publish screening lists in the web app`
7. `docs: record name matching and screening lists`

## PR
Title: `feat: add screening lists and explained name matching`

Write the body to `.git/veritier-pr-body-07.md` from the template. Owner's commands:
```powershell
git push -u origin feat/screening-lists-and-matching
gh pr create --base main --head feat/screening-lists-and-matching --title "feat: add screening lists and explained name matching" --body-file .git/veritier-pr-body-07.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/screening-lists-and-matching
```

## Owner steps after the merge
1. The deploy ends with `RESULT: PASS (8/8)`. No new variable is needed.
2. With the Admin account: Screening lists → publish edition `2026-12`. It cannot be undone, and Brief #08 needs it.
3. With the analyst and the guest: both see the list and cannot publish.

## Report back
Preflight results; test counts; the pairs table; timings; the screenshots' path; IDs assigned; deviations; anything not
verified. End with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #07"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| Names are compared by the higher of sorted text and token alignment (pair minimum 0.80); threshold 0.88 | ADR-0012; replaces the comparison rule of VT-D-006 |
| The list comes through a port from an embedded, synthetic edition; publishing copies it into an unchangeable version | ADR-0012 |
| The newest version is active; only an Admin publishes | |
| The matching rule has a version number, stored with each run from Brief #08 on | |

| Risk | Mitigation |
| --- | --- |
| Names in other alphabets do not match their Latin form | Known limit in ADR-0012; the synthetic list is in Latin letters |
| Common names give many weak hits | Measured with the seed data in Brief #09; the threshold belongs to the list version |
