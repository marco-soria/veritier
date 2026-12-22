# ADR-0005: Identity, roles and demo access

- Status: Accepted
- Date: 2026-12-22

## Context
Visitors should be able to look around the public demo without damaging its data. The owner needs working roles to show
the flows. The application should hold as little personal data about its users as possible.

## Decision
- Identity comes from Entra External ID, tenant `veritierid`.
- The app roles `Analyst`, `Reviewer` and `Admin` are defined on "VeriTier API" and read from the access token's `roles`
  claim. Roles are additive and unknown values are ignored.
- A signed-in user with no role is a read-only guest over the shared synthetic data.
- Authorization is checked server-side on every endpoint.
- The API maps claims to application roles in one place. Application never sees token types.
- Only the object id identifies a user in the database and the audit trail.
- The MVP has no document uploads.

## Consequences
- The owner manages roles in Entra, so there is no admin screen for them.
- A role change applies when a new token is issued.
- Visitor emails live in the Entra tenant, not in VeriTier.
- Fallback: if the claim does not reach the API in the external tenant, only the mapping changes, to a role table. That
  needs a new ADR.

## Rejected options
- **A role table now:** the application would own user administration.
- **A `Guest` app role:** every sign-up would need an assignment.
- **A sandbox per visitor:** a workspace key on every table, close to multi-tenancy.
- **Shared writable data:** open to vandalism, and it needs a reset job.
