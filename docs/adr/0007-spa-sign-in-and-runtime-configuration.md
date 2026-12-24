# ADR-0007: SPA sign-in and runtime configuration

- Status: Accepted; the choice of `sessionStorage` was reviewed on 2026-12-23 and stays
- Date: 2026-12-22

## Context
The SPA signs in with Entra External ID (ADR-0005) and is served by the app's own `web` container (ADR-0006). MSAL
Browser v5 sends every flow through a redirect bridge page. The same image must run in any environment, and developers
need to work without an Entra tenant.

## Decision
- Sign-in uses the redirect flow. Components see an `AuthSession` interface, never MSAL.
- `/redirect.html` is the bridge: a separate page that only passes the response on. It is `no-store`. It has no
  `Cross-Origin-Opener-Policy`, which would cut it off from the app, and allows framing by its own origin, because silent
  renewal loads it in a hidden frame. Every other page has `same-origin` and `frame-ancestors 'none'`.
- Tokens live in `sessionStorage`. MSAL's cache there includes the ID token, which can hold a name and an email. The app
  never shows or logs them, and the privacy notice says that they stay in the browser tab.
- A page that has just come back from Entra never goes there again by itself, and neither does a 401 from the api. The
  user gets a "Sign in again" button.
- The SPA reads `/runtime-config.json` before it renders. The container writes the file at start, and a Vite plugin serves
  the same shape in development, both from `ENTRA_CLIENT_ID`, `ENTRA_AUTHORITY` and `ENTRA_API_SCOPE`.
- Development sign-in is only in the development bundle. The container accepts Entra only and never forwards `/dev/`.
- The CSP has no `unsafe-inline`. Connections and frames are limited to the app and `https://*.ciamlogin.com`.
- The container's access log has the time, method, status, upstream status and request time, and nothing else.

## Consequences
- One image serves every environment, and a missing or malformed setting stops the container.
- Closing the tab signs the user out of the app, and a new tab asks for the sign-in. Reviewed with Brief #12 after a remark of
  the owner: with `localStorage` tokens would outlive the tab, and two accounts could not be open side by side in the demo.
- Each origin needs two registered URIs: `/redirect.html` and `/`.
- The api and the SPA switch between Entra and development sign-in together, because the AppHost sets both.
- A problem in production has to be found without addresses or paths in the web log.

## Rejected options
- **Popups:** browsers block them, and they work badly on phones.
- **`localStorage`:** tokens would outlive the tab.
- **Build-time `VITE_*` ids:** one image per environment.
- **An `AUTH_MODE=dev` switch in the image:** a setting could turn real sign-in off.
- **No access log:** a failing api would leave no trace in the entry container.
