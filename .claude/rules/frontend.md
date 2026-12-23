---
paths:
  - "src/frontend/**"
---

# Frontend

The reasons are in ADR-0007.

- Import MSAL only in `src/auth/msalSession.tsx` and `src/redirect.ts`; ESLint checks it. Everything else uses
  `useAuthSession()`.
- `/redirect.html` only finishes the redirect: no router, provider or api call.
- Put no personal data in URLs, the console, or storage beyond MSAL's own session cache. Never render or log the user's
  name or email.
- Call the api only through `src/api/client.ts`. Check the shape of every response, map each failure to one of its
  outcomes, and never show text from the server.
- A 401 offers a "Sign in again" button. Nothing redirects by itself after a rejected token.
- Read ids from `/runtime-config.json`, never from build-time variables. The three patterns are in
  `src/runtimeConfig.ts` and in `docker/40-veritier-config.sh`: change both together.
- Keep development sign-in out of the production bundle; `vite/productionBundle.test.ts` checks it.
- The CSP has no `unsafe-inline`: no inline scripts, `<style>` elements or `style` attributes in HTML.
- Set response headers only at server level in `docker/nginx.conf`: an `add_header` in a location drops all the others.
- The access log has five fields. Add none that carries an address, a path or text from the caller.
- One `PageHeading` per page: it sets the title and takes the focus. Use landmarks, real buttons and links, a visible
  focus and live regions for status messages.
- The contact address lives only in `src/contact.ts`. It is the one email address allowed in the repository.
- Pin exact versions. An install script needs an entry with its reason in `pnpm-workspace.yaml`.
