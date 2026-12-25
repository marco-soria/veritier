---
paths:
  - "src/backend/VeriTier.Api/**"
---

# Api

The reasons are in ADR-0001, ADR-0005, ADR-0016, ADR-0017, ADR-0018, ADR-0019, ADR-0020, ADR-0021,
ADR-0022, ADR-0023, ADR-0025 and ADR-0026.

- An endpoint does three things: bind the request, call one use case, map the result to a response.
- Return failures as ProblemDetails. Its title, detail and extensions never repeat a submitted value.
- Map every failure in `Endpoints/Problems.cs`.
- Describe every endpoint where it is mapped: `Answers<T>("One sentence.")`, `Fails(...)` with each failure of its use case, and
  `Criteria<T>()` for the query parameters of a list. A new text of a closed list goes in `Description/ClosedLists.cs`. Then write
  `docs/api/openapi.json` again; the command is in `AGENTS.md`.
- An endpoint declares the 503 `unavailable` by itself. One that never reads the database says `NeedsNoDatabase()`.
- A write names the version that the user saw or creates something with a unique key, so that a repeat is refused (ADR-0025).
- Give every failure a stable `code`; a 400 for invalid fields lists field and code. A 400 from the framework gets
  `malformed_request`.
- Bind dates and closed-list values as text, so that a bad one gets its field code.
- Identify resources in routes by opaque id. Send search terms that may be personal in a request body.
- A list is a GET with filters, an order and a cursor, and a POST to `…/search` with the same and a text. A search changes nothing.
- Read token claims only in `Security/TokenClaims.cs`, which returns the Domain `Actor`. Ignore unknown role
  values; a user with no role is a guest.
- Pass Application the object id and the mapped roles, never a claims principal or another token type.
- Give every endpoint `RequireAuthorization` with a named policy, built on `SignedIn`: a named
  policy replaces the fallback. The only anonymous endpoints are `/health`, `/alive`,
  `/api/v1/version` and, in Development, `/dev/token`, `/openapi/v1.json` and `/scalar`; adding one means changing the list in `HostingTests`.
- `SeedCommand.Parse` decides what an argument means. A new command or option is added there, with its exit code.
- The values of a customer go with a case only while they are the ones that were screened (ADR-0017).
- The id of a run, an assessment, a decision, a review, a comparison or a closing never leaves the api, also not in a cursor: it would open the
  evidence of an erased file (ADR-0022). A test checks every answer.
- User ids never leave the api. An answer says only whether **you** did something. The hash of an audit entry covers the user id, so
  only the whole trail of the Admin has it (ADR-0018).
- Register use cases in `UseCaseRegistration.cs`.
