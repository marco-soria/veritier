# Brief #05 — Customer files in draft and the audit trail

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-05-customer-files-and-audit.md and execute it. Present your plan first and wait for my approval.`

## Goal
An analyst creates and edits a customer file in `Draft` through the api, everyone signed in can read it, and every change
writes one entry in a tamper-evident audit trail in the same transaction. This is the first slice with personal data, so
it sets the patterns the rest of Phase 2 copies: value objects, Result, ports, one transaction, privacy tests.

## Context
- Read `AGENTS.md`, `.claude/rules/`, baseline sections 2–6, ADR-0001, ADR-0002, ADR-0004 and ADR-0005.
- `main` has the deployed skeleton: `GetMyAccess`, an empty first migration, the policy `SignedIn`, Production tests with
  `TestTokens`, a capturing privacy test and the Compose smoke with an unprivileged database role.
- Every green merge to `main` deploys. This brief adds one required environment variable, so **the owner prepares the
  platform before merging** (see "Owner steps").

Phase 2 in slices. Only the first is designed here:

| Brief | Slice |
| --- | --- |
| **#05** | Customer files in draft and the audit trail (api) |
| #06 | Files in the SPA: list, detail and form |
| #07 | Screening: list versions, name normalization, similarity and hits |
| #08 | Risk policy, and Submit, which screens and assesses in one transaction |
| #09 | Seed tool, demo data and the phase's exit gate end to end |

Submit waits for #08 so that no file can be `Submitted` without its screening run and its assessment.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | A saved draft is complete and valid | Partial drafts: every later rule would have to handle missing values |
| 2 | One file per document. The second one is refused with a conflict that carries the id of the existing file | A warning only: duplicates would reach screening |
| 3 | The document's **issuing country** is captured. New personal field; purpose: two countries can issue the same number, and without it two people could look like duplicates | Hashing type and number only |
| 4 | Fingerprint: HMAC-SHA256 over a versioned, unambiguous encoding of type, issuing country and normalized number. The key comes from the environment. The number exists only in the request; hash and last 4 are stored | Plain SHA-256: document numbers are few enough to try them all |
| 5 | The hasher is a plain Application class built with its key by Api, because HMAC is in the BCL and does no I/O | A port and an adapter project with one implementation. An external key service would justify them |
| 6 | No key rotation. The numbers are not kept, so old hashes cannot be recomputed. Losing the key loses duplicate detection for existing files, nothing else | A key id column now: it can be added later, when every existing row has key 1 |
| 7 | The aggregate records its **preparers**: whoever created or edited it. Four-eyes (Phase 3) needs them (VT-D-008) | The creator only: an analyst could edit a file and then approve it |
| 8 | Saving needs an audit fact: the unit of work's commit takes it as a parameter, so no change can be saved without one | Trusting each use case to remember a separate call |
| 9 | Appending takes a transaction-level advisory lock, then reads the last entry in a **separate statement**, then inserts. Isolation stays Read Committed | A trigger that computes the hash (logic outside Domain and its unit tests); serializable transactions with retries |
| 10 | Each entry stores the previous entry's hash and its own | Only the previous hash: a change to the last entry would go unseen until the next one |
| 11 | Edits carry the version the user saw; an old version is a conflict | Last write wins, which hides another analyst's change |
| 12 | Validation returns a **code per field**, never text or the value. The SPA owns the wording | Server messages, which the frontend rules forbid showing |
| 13 | Paging by id: ids are UUIDv7 made from the clock, so their order is creation order to the millisecond | Offset paging, which repeats or skips rows while files are added |

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint. The owner does that.
- Synthetic values only. No real key in the diff: the development key is a readable constant, and tests make their own.
- No new packages. If one seems necessary, stop and ask.
- Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `6faef53` or later and the tree is clean except for this brief. Create
   `feat/customer-files-and-audit`.
2. Whether the installed Npgsql provider translates "id lower than the cursor" for `Guid` to a `uuid` comparison. If not,
   propose an alternative that stays in LINQ.
3. How EF Core reports a unique violation and a stale version here, and what each one logs at the configured levels.
4. Anything in this brief that contradicts an ADR, a rule file or the code.

## Tasks
### 1. Domain
- `CustomerFile` aggregate: id, status, version, personal details, document, declared risk data, created and updated
  times, preparers. Declare only the states that exist now; `Draft` is the only one.
- Fields and rules. All are required:

| Field | Rule |
| --- | --- |
| Given name, family name | Trimmed, Unicode NFC, 1–100 characters; letters, combining marks, spaces, apostrophes, hyphens and periods, with at least one letter |
| Date of birth | Exact `yyyy-MM-dd`; at least 18 years old and at most 120 on the current UTC date. Someone born on 29 February turns 18 on 1 March |
| Nationality, country of residence, issuing country | ISO 3166-1 alpha-2, upper case, from a fixed list in Domain (not from the machine's culture data) |
| Document type | `Passport`, `NationalId`, `ResidencePermit` |
| Document number | Spaces, hyphens and periods removed, upper case; then 6–20 ASCII letters or digits |
| Occupation | `Salaried`, `PublicSector`, `SelfEmployed`, `BusinessOwner`, `CashIntensiveTrade`, `Student`, `Retired`, `NotEmployed` |
| Expected monthly volume (USD) | `Under1000`, `From1000To4999`, `From5000To19999`, `From20000` |
| Source of funds | `Salary`, `BusinessIncome`, `Savings`, `Investments`, `Pension`, `FamilySupport`, `Inheritance`, `PropertySale` |
| PEP self-declaration | Yes or no; missing is an error, never "no" |

- Closed lists match by exact name. Numbers and other casing are errors, as in `TokenClaims`.
- One small Result type, no library. Expected failures: invalid fields, not found, stale version, duplicate document.
- **No personal value may leave through `ToString()`.** A C# record prints all its members, so any type that holds one
  is a class or overrides it. This covers requests, commands, value objects, the aggregate and the read models.
- `AuditEntry`, with its canonical form and hash computed in Domain:
  - Fields: sequence, time (UTC), actor id, actor roles in declared order, action, entity type, entity id, state before,
    state after, previous hash. Policy and list versions join when something uses them; the format version makes that
    possible.
  - The canonical form is UTF-8 text with a format version, a fixed field order and an explicit marker for "none". Two
    different entries never give the same text.
  - Time is cut to **microseconds before hashing**, because PostgreSQL keeps no more. Otherwise a stored entry would
    not verify.
  - The first entry has a fixed previous hash.

### 2. Application
- Use cases: `CreateCustomerFile`, `EditCustomerFile`, `GetCustomerFile`, `ListCustomerFiles`.
- Ports, named after the need: a repository that loads and adds whole aggregates, a query port that returns read models,
  and the unit of work of decision 8.
- Edit replaces every field. An omitted document number keeps the stored one, which is allowed only while type and
  issuing country are unchanged, because the fingerprint covers all three.
- Duplicates are checked before saving; the unique index catches two requests that race. Both give the same failure.
- Read models never include the fingerprint.

### 3. Persistence
- Migration `CustomerFilesAndAudit`: `customer_files`, its preparers and `audit_entries`. Closed-list values are stored
  as text, hashes as `bytea`, the fingerprint has a unique index, and the version is a concurrency token.
- `audit_entries`: the sequence is the key and has no gaps; the previous hash is unique, so the chain cannot fork. There
  is no foreign key to `customer_files`: entries outlive what they describe.
- Triggers reject `UPDATE` and `DELETE`, and also `TRUNCATE`, which needs its own statement-level trigger. The function
  fixes its `search_path`.
- Commit: transaction, advisory lock with its own key, last entry, insert, save. Take the lock before any row lock so
  that two commits cannot deadlock. A failed commit leaves neither the change nor the entry.

### 4. Api
| Endpoint | Policy | Answers |
| --- | --- | --- |
| `POST /api/v1/customer-files` | Analyst or Reviewer | 201 with `Location`, 400, 409 duplicate |
| `PUT /api/v1/customer-files/{id}` | Analyst or Reviewer | 200, 400, 404, 409 stale or duplicate |
| `GET /api/v1/customer-files/{id}` | `SignedIn` | 200, 404 |
| `GET /api/v1/customer-files?after={id}` | `SignedIn` | 200: at most 50, newest first, with the next cursor |

- An Admin without another role reads but does not write (baseline section 2). Guests read.
- Every answer is `no-store`. Failures are ProblemDetails with a stable `code`; a 400 lists field and code; a duplicate
  carries only the existing file's id.
- Bind dates and closed-list values as text, so a bad one gets its field code instead of a generic binding error.
- `DocumentHash:Key`: base64 of at least 32 bytes. Missing or malformed stops the start and names the key, never the
  value. `appsettings.Development.json` has a fixed development key; no other environment has a default.

### 5. Deployment files
- AppHost, publish mode: `DocumentHash__Key` from `${VERITIER_DOCUMENT_HASH_KEY}`; regenerate the Compose file. **Keep
  both names exactly:** the platform's file uses them.
- `.env.example`: the variable, how to generate a key, a warning to keep it in the password manager, and a placeholder
  that is not valid base64, so a copied example cannot start.
- The Compose smoke generates its own key. `PublishModelTests` covers the new variable.

### 6. Documents
- ADR-0009 "Document fingerprints" (decisions 2–6) and ADR-0010 "Appending to the audit chain" (decisions 8–10). ADR-0010
  states the limits: a database owner can drop the triggers or rebuild the chain, and deleting entries from the end is
  not visible in the chain alone.
- Baseline section 4: the issuing country with its purpose, the closed lists, and "preparer" as in decision 7.
- `docs/runbooks/release.md` (the new variable), `docs/deployment-conventions.md` rows 3 and 8, the `README.md` status,
  rule files where a pattern is now fixed, and the decisions delta.

## Tests
| Kind | Proves |
| --- | --- |
| Unit | Boundary tables: 18 years (day before, day, day after, 29 February), 120 years, name length and characters, number length after normalization; every closed list refuses numbers and other casing |
| Unit | Fingerprint: the same document in different formatting gives one value; another type, country, number or key gives another; last 4 come from the normalized number |
| Unit | Audit: a **golden vector** fixes the canonical form and the hash; changing any field changes the hash; none and a present value differ |
| Unit | Create and edit record the preparer; editing twice records them once; an omitted number with another type or country is refused |
| Unit | `ToString()` of every type that carries a personal value shows none |
| Integration | One change, one entry; a refused change writes neither; a failure while saving the entry undoes the change |
| Integration | 20 creations at the same time give sequences without gaps and a chain that verifies from the **stored** rows |
| Integration | `UPDATE`, `DELETE` and `TRUNCATE` on `audit_entries` fail |
| Integration | Two creations of one document at the same time: one 201, one 409, one entry. Two edits from one version: one 200, one 409 |
| Integration | The migration runs on a database that has only `InitialCreate` |
| Api | Each endpoint against no token, guest, Analyst, Reviewer and Admin; paging over more than one page with no repeated or missing file |
| Api | Start with a missing, malformed or short key fails without showing it |
| Architecture | Existing rules green |
| Privacy | The capturing test creates, edits, sends invalid and malformed bodies, repeats a document and forces the race. No personal value appears in logs, traces, headers or **failure** bodies. A success body holds what the caller may read |
| Privacy | After those calls, no column of any table contains the full document number |

## Acceptance
- All suites, the Compose smoke and `dotnet format --verify-no-changes` pass locally; report the counts.
- The smoke's unprivileged role runs the new migration, function and triggers included.
- The previous release still runs on the new schema, because the migration only adds.
- Nobody can read a full document number from the api, the database or the logs.

## Out of scope
Submit, screening, risk and cases; the SPA; the seed tool; search by name; the audit timeline and the chain-check endpoint
(Phase 3); retention and erasure (Phase 4); deleting a draft.

## Commit plan
1. `docs: add brief 05`
2. `feat: add the customer file aggregate and its value objects`
3. `feat: add the audit entry with its canonical form and hash`
4. `feat: persist customer files and audit entries in one transaction`
5. `feat: expose customer files through the api`
6. `build: require the document hash key in the Compose file`
7. `docs: record document fingerprints and the audit chain`

## PR
Title: `feat: add customer files in draft with a tamper-evident audit trail`

Write the body to `.git/veritier-pr-body-05.md` from the template. Its first line under Summary says: **Do not merge before
the platform has `VERITIER_DOCUMENT_HASH_KEY`.** Owner's commands:
```powershell
git push -u origin feat/customer-files-and-audit
gh pr create --base main --head feat/customer-files-and-audit --title "feat: add customer files in draft with a tamper-evident audit trail" --body-file .git/veritier-pr-body-05.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/customer-files-and-audit
```

## Owner steps before the merge
The architect prepares the change in `marcosoria-infra`; the order matters:
1. Generate the key, store it in the password manager and add it in Dokploy as `VERITIER_DOCUMENT_HASH_KEY`. Save, do not
   deploy.
2. Merge the infra PR that passes the variable to the api.
3. Merge this PR. The deploy must end with `RESULT: PASS (8/8)`.

## Report back
Preflight results; test counts; smoke output; the canonical form with its golden vector; what a duplicate and a stale edit
log; IDs assigned; deviations; anything not verified. End with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #05"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| Phase 2 is delivered in five slices, Briefs #05–#09; Submit arrives with the risk policy | No file is `Submitted` without screening and assessment |
| One file per document; the issuing country is captured to tell documents apart | ADR-0009; changes baseline section 4 |
| Fingerprint: HMAC-SHA256 with a key from the environment, without rotation | ADR-0009; completes VT-D-010 |
| A preparer is anyone who created or edited the file | Refines VT-D-008 |
| A commit requires its audit fact; appends are serialized with an advisory lock; `TRUNCATE` is rejected too | ADR-0010; completes VT-D-009 |
| Drafts are complete and valid; edits carry a version; failures are codes per field | |
| Closed lists for occupation, volume, source of funds and document type | Their weights come in Brief #08 |

| Risk | Mitigation |
| --- | --- |
| Losing the document hash key ends duplicate detection for existing files | Password manager; ADR-0009 |
| Whoever has both the key and the database can recover document numbers by trying them | The key never sits in the database, its backups or the repository; all data is synthetic |
| Audited writes run one at a time | Short transactions; measured with the seed data in Brief #09 |
