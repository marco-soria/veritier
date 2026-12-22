---
paths:
  - "src/backend/VeriTier.Api/**"
---

# Api

The reasons are in ADR-0001 and ADR-0005.

- An endpoint does three things: bind the request, call one use case, map the result to a response.
- Return failures as ProblemDetails. Its title, detail and extensions never repeat a submitted value.
- Identify resources in routes by opaque id. Send search terms that may be personal in a request body.
- Read token claims only in `Security/TokenClaims.cs`, which returns the Domain `Actor`. Ignore unknown role
  values; a user with no role is a guest.
- Pass Application the object id and the mapped roles, never a claims principal or another token type.
- Give every endpoint `RequireAuthorization` with a named policy. The only anonymous endpoints are `/health`, `/alive`,
  `/api/v1/version` and, in Development, `/dev/token`; adding one means changing the list in `HostingTests`.
- Register use cases in `UseCaseRegistration.cs`.
