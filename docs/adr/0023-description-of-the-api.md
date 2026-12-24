# ADR-0023: The description of the api

- Status: Accepted
- Date: 2026-12-24

## Context
Whoever opens the repository should see what the api does without starting it. Most handlers return `IResult`, so no metadata said what an
endpoint answers. A description that somebody writes by hand is soon wrong.

## Decision
1. **The OpenAPI 3.1 document is generated from the code** by `Microsoft.AspNetCore.OpenApi` and kept as
   [`docs/api/openapi.json`](../api/openapi.json). A test compares both. One command writes the file; it is in the summary of
   `ApiDescriptionTests.Write` and in `AGENTS.md`.
2. **Each endpoint declares its answers** where it is mapped: one sentence and the type of a success with `Answers`, and its failures with
   `Fails`. A failure is the object that the use case returns, so its status, code and title come from `Problems.From` and there is no second
   list. What the pipeline answers for every endpoint, and who may call it, is added from the policy.
3. **The closed lists are values in the document.** The types only say "text" (a bad value gets its field code), so `ClosedLists` says which
   text belongs to which list, with the values of Domain. A test fails for a text that has no list and is not known as free.
4. **The tests compare every answer with the file.** `ApiFactory` checks the status, the content type, the code, every field and every
   closed value that any integration test receives. An answer that the file does not have fails the test. Only the tests do this: the api
   has no code for it.
5. **The document and Scalar exist only in Development,** at `/openapi/v1.json` and `/scalar` of the api, without a token. Anywhere else no
   service is registered and both addresses are a 404. Both packages are in the image, unused: 2.7 MB of 173 MB.
6. **Scalar asks no host but the api.** Telemetry, its agent, its MCP server and the tools with "Share" and "Deploy" are off, and a token is gone
   after a reload. An end-to-end test watches the requests of the page.
7. **The web app keeps its own parsers.** No client is generated.

## Consequences
- A new endpoint needs its sentence, its answers and its file in the same change. Otherwise a test fails.
- A new version of either package can change the file. The command writes it again, and the difference is reviewed.
- **The comparison finds an answer that is not declared. It does not find a declared one that never comes** (VT-R-043). On 2026-12-24 a count of
  the answers of all tests found 11 of 131 declared codes that no test had received; they have a test now.
- Three things are less exact than the api. A number is described as a number, although the api also reads it in quotes. No field of a request
  is marked as required: the use case says which are missing, all at once. The cursor of the audit trail is a number in the answers, while the
  others are text; in every request a cursor is text that nobody should read.
- `/dev/token` is not in the document. It is not part of the api.

## Rejected options
- **Writing the document by hand:** it would lie soon.
- **Generating it in the build:** the tool starts the entry point, which needs a connection string and a key, and migrates the database.
- **Showing it in production:** the repository has the file, and the api of the demo needs a token anyway.
- **Typed results (`Results<Ok<T>, …>`) in every handler:** a union of types says the status and not the code, and would change every handler.
- **A generated client:** it trusts the api where the parsers check it.
