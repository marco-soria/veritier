# Dependency updates

Once a month, in the week after Patch Tuesday (the second Tuesday), when Microsoft ships .NET servicing releases.
Take security updates when they arrive.

## Monthly routine
1. Review the Dependabot PRs. Read the release notes of anything that touches sign-in, telemetry or persistence.
2. Merge a PR when `ci-gate` is green. The PR title becomes the commit message.
3. Do the updates by hand below, in a branch of their own.
4. Check what Dependabot ignores or cannot see, below.
5. After a merge that changes the web image, or before a deploy, run `pwsh scripts/web-image-smoke.ps1`.

## What Dependabot covers
It runs monthly, titles its PRs `chore(deps): ...` and never proposes a major version.

- **github-actions**: actions pinned by SHA, in one PR.
- **dotnet-sdk**: `global.json`.
- **nuget**: minor and patch versions in one PR, except `Aspire.*`.
- **npm** (pnpm): minor and patch versions in one PR.
- **docker**: node and nginx in the web Dockerfile, in one PR, including updates that change only the digest.

NuGet, npm and Docker versions must be 3 days old. Security updates skip that wait.

## What is updated by hand
- **Aspire**: update the CLI and FinGuard first, then `AspireVersion` in `Directory.Packages.props` and the version in
  `README.md`. Run `pwsh scripts/compose-publish.ps1` and commit the generated file. Check whether the `YamlDotNet` pin
  is still needed.
- **pnpm**: change `packageManager` in `package.json` and the `ghcr.io/pnpm/pnpm` tag and digest in the web Dockerfile
  in one PR, to a version that is at least 3 days old.
- **.NET servicing version**: change `MicrosoftNet10Version` in `Directory.Packages.props`, the SDK in `global.json` and
  the tag and digest of `ContainerBaseImage` in `VeriTier.Api.csproj` in one PR. Dependabot proposes the first two
  separately and never the third; close those that yours replaces. The Compose smoke fails when the image runs another
  runtime. Stay on 10.x, and check whether the `Microsoft.Bcl.Cryptography` pin is still needed.
- **Pinned images outside the Dockerfile**: PostgreSQL in `PostgresFixture.cs` and `deploy/compose/compose.local.yml`
  (the same digest in both), and actionlint in `ci.yml`.

## Image digests
Pin the digest of the multi-platform index, never the one of a single platform. It is the first `Digest:` line of:

```powershell
docker buildx imagetools inspect node:26-alpine
```

An index follows the build machine's platform, so every Dockerfile build passes `--platform linux/amd64`, and the api
project sets `ContainerRuntimeIdentifier`.

## What the ignore rules hide
Dependabot's ignore rules also filter security updates, so read the release notes of Aspire and pnpm every month. CI
fails on High and Critical advisories in NuGet packages (`scripts/check-vulnerable-packages.ps1`) and on high and
critical ones in frontend packages (`pnpm audit`). It does not scan images.
