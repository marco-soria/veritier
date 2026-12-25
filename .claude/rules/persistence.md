---
paths:
  - "src/backend/VeriTier.Adapters.Persistence/**"
---

# Persistence

The reasons are in ADR-0002, ADR-0004, ADR-0019, ADR-0020, ADR-0021, ADR-0022 and ADR-0026.

- Command side: implement repository ports that load and save whole aggregates.
- Query side: implement query ports with `AsNoTracking` and project straight to the read model.
- Only the erasure deletes, through `IErasureRepository` (ADR-0022); an architecture test checks it. A new table that says something about a
  customer is added to `ErasureRepository`, to `ErasedDataCleaner` and to the file of the gate in `ErasureTests`.
- Save the audit entry in the same transaction as the state change it records. Only `UnitOfWork` saves; it takes the audit
  lock before any row lock (ADR-0010).
- A commit reads only what the chain needs from the last audit entry, its sequence and hash, so a release tolerates
  entries written by a newer one.
- Tell unique violations apart by constraint name, and rethrow the ones that are not expected.
- `DatabaseOutage` is the only place that says what an outage is. Nothing repeats a command or a commit (ADR-0026).
- A process has 20 connections: 19 in the pool and the one of `DatabaseProbe`. Open none outside the pool.
- Migrations are additive: no dropped or renamed columns or tables that the running version still uses. They run at
  startup under an advisory lock.
- A new column of an existing table is nullable or has a default, because an older release still writes to it. A new
  stored value is taught in one release and written in a later one (VT-D-084).
- Runs and assessments never change, and hits keep references, never names (ADR-0013).
- Conventions do not reach the elements of a list: give each `PrimitiveCollection` its element converter.
- A case is written only by its own transitions; its outcome and findings never change after the end (ADR-0016).
- A decision never changes, and only the erasure of its file deletes it (ADR-0017). The decision, the file and the entry are saved together.
- A started review never changes, and only the erasure deletes it; one for each assessment, by a unique index (ADR-0020).
- A comparison with a new list never changes, and only the erasure deletes it; one for each assessment and list version, by a unique index. Which
  files wait and which have new hits is only in `ApprovedFiles.cs` (ADR-0021).
- A query port never loads an aggregate. Only two queries do, untracked: `decision-options`, through
  `IDecisionRepository.ReadBasisAsync` (ADR-0017), and the audit check, through `IAuditSnapshotSource` (ADR-0018). The erasure, a command,
  reads the rows of one file through the same source.
- `AuditSnapshotSource` finds unreadable values in SQL before it loads a row, because EF Core writes the value that it cannot
  convert to the log. It reads in pages inside one snapshot.
- Search names only with `IdsOfMatching` in `NameSearch.cs`. It stays a subquery, so the ids never leave the statement, and the text
  is always a parameter.
- A published screening list never changes: no update or delete path.
- Do not use database extensions (`pg_trgm`, `fuzzystrmatch` or any other).
- Store a document number only as its HMAC-SHA256 plus the last 4 characters (baseline section 6).
