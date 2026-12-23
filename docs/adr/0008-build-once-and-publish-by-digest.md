# ADR-0008: Build once and publish by digest

- Status: Accepted
- Date: 2026-12-22

## Context
The VPS runs images from GHCR and builds nothing. What it runs must be what was tested, and a rollback needs images that
never change. The platform moves its apps forward with the `main` tag.

## Decision
- The .NET SDK builds the api image on `aspnet:*-noble-chiseled-extra`, pinned by digest. It has ICU, which name
  normalization needs (ADR-0003). `web` keeps its Dockerfile. Both are `linux/amd64`.
- `images.yml` runs after CI is green on `main`. It builds each image once, runs the Compose smoke on those images and
  then pushes them with the full commit SHA as the tag. That tag is never overwritten. There is no `latest`.
- `main` then moves to the same digests, but only while the commit is still the head of the `main` branch. When the head
  cannot be read, the run fails.
- An image that is already published is pulled, not rebuilt. A registry error is never read as "missing".
- One script, `scripts/compose-smoke.ps1`, serves developers, CI and `images.yml`. It runs the generated Compose file with
  an overlay for what the platform provides: PostgreSQL with an unprivileged role that owns its database, and the memory
  limits.
- The deploy job is in the same workflow and does nothing until `DEPLOY_ENABLED` is `true` in the `production` environment.

## Consequences
- A missing database right, a wrong proxy setting or too little memory fails the pull request, not the deploy.
- The overlay is written by hand. It is never deployed and does not change what ADR-0006 says about the generated file.
- Dependabot does not see the api's base image; it changes by hand with the .NET version.
- The chiseled image has no shell, so the api is inspected from outside.
- Images of every commit stay in GHCR.

## Rejected options
- **A Dockerfile for the api:** a second build to maintain.
- **The smaller chiseled image without ICU:** culture data would be missing.
- **Building again to publish:** the published image would not be the tested one.
- **A smoke as the PostgreSQL superuser:** it hides a missing right until the first deploy.
- **Moving `main` on every run:** re-running CI on an old commit would take the next deploy back to it.
