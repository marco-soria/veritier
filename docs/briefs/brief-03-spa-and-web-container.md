# Brief #03 — SPA skeleton, real sign-in and web container

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-03-spa-and-web-container.md and execute it. Present your plan first and wait for my approval.`

## Goal
A React SPA that signs in with Entra External ID (or a development identity), shows what the user may do from
`GET /api/v1/me`, and ships in one `web` container that serves it and forwards `/api`. The owner proves the `roles` claim
with a real sign-in, which settles VT-R-001. There are no customer, screening or case screens.

## Context
- Read `AGENTS.md`, ADR-0005, ADR-0006 and `docs/deployment-conventions.md`. This brief covers contract rows 2 and 10, the
  `web` side of rows 7, 9, 11 and 15.
- `main` is at Brief #02 (`d1a7bb9`): api with `/health`, `/alive`, `/api/v1/version`, `/api/v1/me` and `/dev/token`; the
  published Compose file has only `api`.
- FinGuard (`marco-soria/finguard`, public) runs the same container shape. Reference: its
  `src/frontend/finguard-web/Dockerfile` and `docker/`. Its SPA is Angular and has no redirect bridge, so do not copy
  its authentication.
- MSAL Browser v5 sends every flow through a redirect bridge page. That page must be served **without**
  `Cross-Origin-Opener-Policy`, outside the app and its `MsalProvider`.

## Owner steps before the checkpoint (Entra, "VeriTier Web" → Authentication → Single-page application)
Register these four URIs exactly. The first two receive the sign-in response; the other two receive the user after
sign-out. Keep ids out of chats and the repo.
1. `http://localhost:5173/redirect.html`
2. `https://veritier.marcosoria.dev/redirect.html`
3. `http://localhost:5173/`
4. `https://veritier.marcosoria.dev/`

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | Node 26 (Active LTS), in `.node-version`, `engines`, CI and the image | Node 24 (still LTS, but the older line) |
| 2 | pnpm pinned by `packageManager`. The image takes it from the official `ghcr.io/pnpm/pnpm` image by digest | Corepack (no longer shipped with Node 25 and later); installing pnpm with npm |
| 3 | TypeScript 6.0.x | TypeScript 7: `typescript-eslint` does not accept it yet |
| 4 | Redirect flow (`loginRedirect`) with the bridge at `/redirect.html`; MSAL cache in `sessionStorage` | Popups (blocked by browsers, worse on phones); `localStorage` (tokens outlive the tab) |
| 5 | One runtime config shape everywhere. The container writes it at start; in development a small Vite plugin serves it from the **same environment variables**, which the AppHost passes | A gitignored local JSON file (the api and the SPA could disagree); build-time `VITE_*` ids (one image per environment) |
| 6 | Development sign-in exists only in the development bundle (`import.meta.env.DEV`). The container accepts Entra only | An `AUTH_MODE=dev` switch in the image |
| 7 | Plain CSS with a few custom properties; no component library, data-fetching library or state library | Choosing a UI kit before the first real form and table (Phase 2) |
| 8 | Strict CSP without `unsafe-inline` | FinGuard's policy, which Angular needs |
| 9 | E2E runs in CI against the real api, started by one script that is also used locally | E2E only on the owner's machine (it stops being run) |
| 10 | Packages must be at least 3 days old (`minimumReleaseAge`), and dependency install scripts are denied by default | Taking releases published today |

## Environment rules
- Never push, open PRs, change GitHub settings, or call any cloud, VPS, Dokploy, Tailscale, Entra, DNS or R2 endpoint.
- **Never read, print or ask for the Entra ids.** The owner sets them. Do not run `aspire secret list` or open the user
  secrets file. The owner reports only the outcome of the sign-in.
- pnpm only: never npm, yarn, npx or pnpm dlx, also inside the Dockerfile and CI.
- Run Aspire only through `scripts/dev-session.ps1`.

## Preflight (report each result, then present the plan and wait)
1. `main` is clean and up to date except for this brief; create `feat/spa-and-web-container`.
2. `node --version` is 26.x and `pnpm --version` is 12.x. Pin the installed pnpm version.
3. Resolve versions with links: the newest stable release that is at least 3 days old. Values seen on 2026-12-22:

   | Package | Seen |
   | --- | --- |
   | `react`, `react-dom` | 19.3.1 |
   | `react-router` | 8.5.5 |
   | `@azure/msal-browser` / `@azure/msal-react` | 5.32.0 / 5.9.1 |
   | `vite` / `@vitejs/plugin-react` | 8.4.x / 6.3.1 |
   | `typescript` | 6.0.3 |
   | `vitest` / `jsdom` | 5.1.2 / 31.3.0 |
   | `@testing-library/react`, `jest-dom`, `user-event` | 16.3.3, 8.0.0, 14.6.15 |
   | `@playwright/test` / `@axe-core/playwright` | 1.66.1 / 4.14.1 |
   | `eslint` / `typescript-eslint` / `eslint-plugin-react-hooks` | 10.17.0 / 8.x / 7.1.1 |
   | `prettier` | 3.10.x |
   | `Aspire.Hosting.JavaScript` | 17.0.1 |

   Report any peer dependency conflict instead of overriding it.
4. Digests for `node:26-alpine`, `ghcr.io/pnpm/pnpm` (Alpine variant of the pinned version) and
   `nginxinc/nginx-unprivileged:stable-alpine`, all `linux/amd64`.
5. Action SHAs, dereferencing annotated tags: `actions/setup-node` v7.2.0, `pnpm/action-setup` v6.1.1,
   `actions/upload-artifact` v7.0.2.
6. How `AddViteApp` in Aspire 17 takes a fixed port. Its docs say not to call `WithHttpEndpoint` on a Vite resource, so
   change the existing `http` endpoint with `WithEndpoint`.

## Tasks
### 1. Project
- `src/frontend/veritier-web`: Vite, React and TypeScript with `strict` and `noUncheckedIndexedAccess`; ESLint flat
  config with type-checked rules and React hooks; Prettier. Scripts: `dev`, `build` (type check first), `lint`,
  `format:check`, `test`, `e2e`.
- `pnpm-workspace.yaml`: `minimumReleaseAge` of 3 days, install scripts denied unless listed with a reason.
- Vite: two HTML entries (`index.html`, `redirect.html`); port from `PORT`, default 5173, `strictPort`; proxy `/api` and
  `/dev/token` to `API_URL`; no source maps in production.

### 2. Runtime config
- Shape: `{ "auth": { "mode": "entra", "clientId", "authority", "apiScope" } }` or, in development only,
  `{ "auth": { "mode": "dev" } }`. The api is always on the same origin.
- The SPA fetches `/runtime-config.json` before rendering and validates it. An invalid or missing config shows a fixed
  message, never the values.
- The Vite plugin builds it from `ENTRA_CLIENT_ID`, `ENTRA_AUTHORITY` and `ENTRA_API_SCOPE`: all three give Entra, none
  gives development sign-in, and some but not all fails the start. These are the container's variable names too.

### 3. Sign-in
- An `AuthSession` interface with `signIn`, `signOut`, `getAccessToken` and a state (`loading`, `signedOut`, `signedIn`),
  with an MSAL and a development implementation. Components never import MSAL directly.
- MSAL: `redirectUri` is `<origin>/redirect.html`, `postLogoutRedirectUri` is `<origin>/`, `knownAuthorities` is the
  authority's host, cache in `sessionStorage`. Request only the api scope. Try `acquireTokenSilent`; on
  `InteractionRequiredAuthError` start a redirect. Branch on `errorCode`, never on message text.
- MSAL logging: errors only, PII off. Never render, log or store the user's name or email (VT-D-017).
- `redirect.html` only calls `broadcastResponseToMainFrame()` from `@azure/msal-browser/redirect-bridge` and has a title
  and a short text. No router, provider or api call. On failure it shows a fixed message with a link to `/`.
- Development sign-in: a page with the five identities, which calls `POST /dev/token` and keeps the token in memory.

### 4. Screens
| Route | Content |
| --- | --- |
| `/` signed out | What VeriTier is, the "all data is synthetic" notice, a sign-in button, a link to the privacy notice |
| `/` signed in | The user's roles, or "Guest: read-only access". Plain text that the workbench comes in a later phase |
| `/privacy` | Public. Sign-in emails are held by Microsoft Entra External ID to sign the user in; VeriTier stores only an opaque id; no other personal data is asked for; the customer data shown is synthetic; how to ask for the account's deletion (link to `https://marcosoria.dev`, no email address in the repo) |
| anything else | Not found page with a link home |

- Api client: adds the token, checks the shape of the response, and maps failures to four outcomes: sign in again (401),
  not allowed (403), too many requests (429, with the wait from `Retry-After`), and a generic error with a retry button.
  Never show ProblemDetails text or put values in URLs.
- Accessible by default: landmarks, one `h1` per page, focus moved to the heading after navigation, visible focus, status
  messages in a live region, light and dark from `prefers-color-scheme`.

### 5. Web container
`src/frontend/veritier-web/Dockerfile` with `docker/`, adapted from FinGuard:
- Multi-stage build, images by digest, non-root nginx, port 8080, `VERITIER_SHA` build argument (40 lowercase hex or
  `dev`, anything else fails the build), revision label, `/version.json` with only `{ "sha" }`.
- An entry script validates the three `ENTRA_*` values and `TRUSTED_PROXY_CIDR`, then writes `runtime-config.json`. A bad
  value stops the container; the message names the variable, never the value.
- nginx: SPA fallback to `index.html`; missing assets are 404; `/api/`, `/health` and `/alive` go to `api:8080` with one
  `X-Forwarded-For` value that replaces the caller's; `/dev/` is never forwarded and is 404; body limit 128 KB, so the
  api answers for its own 64 KB limit; hashed assets cached for a year, HTML `no-cache`, both JSON files `no-store`.
- Security headers on every response: CSP (`default-src 'self'`, no `unsafe-inline`, `connect-src` and `frame-src` limited
  to self and `https://*.ciamlogin.com`, `object-src 'none'`, `frame-ancestors 'none'`), HSTS, `nosniff`,
  `Referrer-Policy`, `Permissions-Policy`, and `Cross-Origin-Opener-Policy: same-origin`.
- `/redirect.html` differs in two headers: no `Cross-Origin-Opener-Policy`, and `frame-ancestors 'self'`, because silent
  renewal loads it in a hidden frame. It is `no-store`.

### 6. AppHost and Compose
- Run mode: `AddViteApp("web", …)` with pnpm and a frozen lockfile, on `http://localhost:5173` without the Aspire proxy,
  `API_URL` from the api's endpoint, waiting for the api. When `Entra:TenantId` is set, also pass the three `ENTRA_*` values
  (`Entra:WebClientId` is the new key), so both sides switch together.
- Publish mode: service `web` from the Dockerfile: `ENTRA_CLIENT_ID` from `${ENTRA_WEB_CLIENT_ID}`, authority
  `https://<subdomain>.ciamlogin.com/<tenant>`, scope `api://<api client id>/access_as_user`,
  `TRUSTED_PROXY_CIDR` empty by default, port 8080 exposed inside the network only, `depends_on` api, restart
  `unless-stopped`. **No host ports.** Regenerate the Compose file and extend `.env.example` and `PublishModelTests`.

### 7. Checkpoint: real sign-in
Stop when tasks 1–6 work with development sign-in. Report, and give me these commands to run myself. Each prompts for the
value:
```powershell
$appHost = "src/backend/VeriTier.AppHost/VeriTier.AppHost.csproj"
aspire secret set Entra:TenantId --apphost $appHost
aspire secret set Entra:TenantSubdomain --apphost $appHost
aspire secret set Entra:ApiClientId --apphost $appHost
aspire secret set Entra:WebClientId --apphost $appHost
```
Confirm first, from `aspire secret set --help`, that it prompts when the value is left out; if it does not, give me a form
that keeps the value out of the shell history. Also give me the command that goes back to development sign-in.

I then check and report pass or fail only:
| Account | Expected on `/` |
| --- | --- |
| Analyst, Reviewer and Admin accounts | That role |
| A new sign-up with no assignment | Guest: read-only access |
| Any account, after a page reload | Still signed in, no loop |
| Sign out, then the browser's Back button | Signed out |

If it fails, use this table; do not weaken a check to make it pass:
| Symptom | Likely cause |
| --- | --- |
| `redirect_uri_mismatch` or AADSTS50011 | A URI above is missing or differs in path or slash |
| 401 from `/me` | Audience, or the api app does not issue v2 tokens |
| 403 from `/me` | `scp` or `oid` missing from the token |
| Guest for an assigned account | Role assigned on another app or account, or the token is older than the assignment |

Continue with the remaining tasks when I approve.

### 8. E2E and CI
- `scripts/e2e.ps1`: starts a throwaway PostgreSQL container, the api in Development and the Vite server on free ports of its
  own (not 5173), runs Playwright (Chromium), and always cleans up what it started. The same script runs locally and in
  CI. It must not read the AppHost's secrets.
- `scripts/web-image-smoke.ps1`: builds the image, runs it alone and checks the container tests below.
- CI jobs `frontend` (frozen install, `pnpm audit` failing on high and critical, format, lint, test, build), `e2e` (report
  uploaded on failure) and `web-image`. `ci-gate` needs all of them.
- Dependabot: `npm` for `veritier-web` and `docker` for its Dockerfile, monthly, minor and patch grouped, no majors.

### 9. Documents
- `.claude/rules/frontend.md` (`src/frontend/**`, under 40 lines): MSAL only behind `AuthSession`, no personal data in
  storage, URLs or console, api access only through the client, runtime config instead of build-time ids, accessibility.
- `AGENTS.md`: frontend, E2E and image commands. `README.md`: status and local run with both kinds of sign-in.
- `docs/runbooks/entra-setup.md`: roles, "Assignment required" No, v2 tokens, the four URIs, the four secrets and the table
  of symptoms. Placeholders only.
- ADR-0007 "SPA sign-in and runtime configuration": redirect flow, bridge page and its headers, session storage, one image
  for every environment, development sign-in outside the production bundle. Status table and decisions delta.

## Tests
| Kind | Proves |
| --- | --- |
| Unit (Vitest) | Runtime config: valid, missing, partial, malformed, values never shown. Vite plugin: three, none or some variables. Api client: every outcome above, bad response shape, token added. MSAL session: silent success, interaction required starts a redirect, other errors do not loop |
| Component | Signed-out, guest, single-role and two-role views; error with retry; privacy page without a session; a name and email placed in the MSAL account never reach the page or the console |
| E2E (Playwright, development sign-in) | Each of the five identities sees the right access; sign-out; unknown route; reload in the signed-out state; axe finds no violations on every page in light and dark; keyboard-only sign-in |
| Production bundle | `dist` contains no `/dev/token`, development identity id or source map, and no inline script or style |
| Container | Headers on `/`, an asset, a 404 and `/redirect.html` (with its two differences); SPA fallback; missing asset 404; `/dev/token` 404; `/version.json` and `runtime-config.json` exact and `no-store`; each bad or missing variable stops the start without printing its value; runs as non-root |
| AppHost | Publish model has `api` and `web`, no host ports, no database; the committed Compose file matches; run mode without a tenant passes no `ENTRA_*` variables |
| Real sign-in (owner) | The checkpoint table |

Forwarding to a real api, and the visitor address through both proxies, are tested in Brief #04's Compose smoke.

## Acceptance
- All .NET tests still green; frontend checks, E2E and image smoke green locally (report counts).
- The checkpoint table passes, or the fallback of ADR-0005 is proposed as a new ADR and I decide.
- `scripts/compose-publish.ps1` run twice leaves no diff.
- `ci-gate` depends on every job.
- No ids, secrets, names or emails in the diff, the logs or the report.

## Out of scope
Compose smoke with both images, `images.yml`, memory and api image settings (Brief #04); DNS, Dokploy and deployment;
customer, case or admin screens; UI kit; generated api client; translations.

## Commit plan
1. `docs: add brief 03`
2. `build: add the web project and its tooling`
3. `feat: add runtime config, sign-in and the access page`
4. `feat: add the web container`
5. `feat: run and publish the web app from the AppHost`
6. `test: add end-to-end and web image checks`
7. `ci: check the web app, its image and the end-to-end flow`
8. `docs: record the web app decisions`

Unit and component tests go with the code they prove.

## PR
Title: `feat: add the web app with Entra sign-in and its container`

Write the body to `.git/veritier-pr-body.md` from the template. Owner's commands:
```powershell
git push -u origin feat/spa-and-web-container
gh pr create --base main --head feat/spa-and-web-container --title "feat: add the web app with Entra sign-in and its container" --body-file .git/veritier-pr-body.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/spa-and-web-container
```

## Report back
Preflight results with links; checkpoint report; test counts; bundle and image sizes; the generated Compose file; IDs
assigned; deviations; anything not verified. End with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #03")
| ID | Decision | Notes |
| --- | --- | --- |
| VT-D-035 | Node 26 LTS, TypeScript 6.0.x until `typescript-eslint` supports 7, pnpm pinned and never installed with npm | Completes VT-D-011 |
| VT-D-036 | Redirect sign-in through the MSAL v5 bridge page `/redirect.html`, served without COOP; tokens in `sessionStorage` | ADR-0007 |
| VT-D-037 | One runtime config from the same environment variables in development and in the container | ADR-0007 |
| VT-D-038 | Development sign-in is not in the production bundle, and `web` never forwards `/dev/` | ADR-0007 |
| VT-D-039 | CSP without `unsafe-inline`; no UI kit until Phase 2 | |
| VT-D-040 | E2E runs in CI against the real api with development sign-in | |
| VT-D-041 | Frontend packages must be 3 days old; install scripts are denied by default; `pnpm audit` fails on high and critical | |
| VT-D-042 | Result of the real sign-in with the `roles` claim (write what happened) | Closes or updates VT-R-001 |

| ID | Risk | Mitigation |
| --- | --- | --- |
| VT-R-007 | GitHub may raise no security alerts for a pnpm 12 lockfile written as two YAML documents | `pnpm audit` in CI; monthly servicing |
| VT-R-008 | CI cannot run a real Entra sign-in, so a tenant change can break it unseen | Owner repeats the checkpoint table after each deploy that touches sign-in |
