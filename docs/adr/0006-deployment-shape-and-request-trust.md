# ADR-0006: Deployment shape and request trust

- Status: Accepted
- Date: 2026-12-22

## Context
VeriTier runs on a shared VPS behind two proxies: the platform's and the app's own `web` container. The database is a
separate server that the platform owns. Rate limits for anonymous callers depend on the client address, which only the
proxies can report.

## Decision
- The AppHost describes both local development and the published Compose file, which is generated and committed.
- The Compose file has no database, no dashboard and no host ports. Its subnet is fixed at `10.91.0.0/24`.
- Migrations run at startup, before the app listens, under a PostgreSQL advisory lock. An instance waits up to 60
  seconds for the lock and then fails its start.
- Each proxy trusts only the one in front of it. The api accepts forwarded headers from the networks in
  `ForwardedHeaders:KnownNetworks`, or from loopback when there are none, and reads only the last entry.
- The api always sets the trusted lists itself and adds the middleware once. The Compose file leaves out
  `ASPNETCORE_FORWARDEDHEADERS_ENABLED`, which clears those lists and adds the middleware a second time.
- There is no ServiceDefaults project. Telemetry, health and logging live in `VeriTier.Api/Hosting`.

## Consequences
- A change to the AppHost needs `scripts/compose-publish.ps1` and a commit of the result.
- A migration that fails or cannot get the lock stops the deployment; the app never serves an old schema.
- The first start on an empty database logs one EF Core error ("Failed executing DbCommand") because the migrations
  history table does not exist yet. It is harmless: the migration creates the table and the start continues.
- A new proxy or subnet must be added to the configuration, or its callers share one rate-limit partition.

## Rejected options
- **A hand-written Compose file:** a second description of the same system that can drift.
- **A migration job:** another container and an ordering rule for a single instance.
- **Trusting forwarded headers from any peer:** a client could choose its own address and avoid the rate limit.
- **A ServiceDefaults project:** a shared project for one service, with ASP.NET types outside Api.
