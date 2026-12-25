---
paths:
  - "src/frontend/**"
---

# Frontend

The reasons are in ADR-0007, ADR-0011, ADR-0019, ADR-0020, ADR-0021, ADR-0022, ADR-0024,
ADR-0025 and ADR-0026.

- Import MSAL only in `src/auth/msalSession.tsx` and `src/redirect.ts`; ESLint checks it. Everything else uses
  `useAuthSession()`.
- `/redirect.html` only finishes the redirect: no router, provider or api call.
- Put no personal data in URLs, the console, or storage beyond MSAL's own session cache. Never render or log the user's
  name or email.
- Call the api only through `src/api/`, where every request uses `send` in `client.ts`. Check the shape of every
  response, map each failure to one of its outcomes, and never show text from the server.
- Load with `useLoad`, or `FindList` for a list. No library for server state and no cache: ADR-0024 says what would change that.
- Reads are repeated during an outage only in `src/api/outage.ts`, through `send`. A write is never repeated. A POST that changes nothing says `isQuestion`.
- After a step of the user use `reload`. `refresh` keeps the old result during an outage: only for a reload that nothing was changed before.
- `src/components/OutageMessage.tsx` is the one message about an outage. A part of a page adds none; a write says that it may have been saved.
- A save never redirects: `send` asks for its token with `redirect: false`. Every failure keeps the typed values.
- A 401 offers a "Sign in again" button. Nothing redirects by itself after a rejected token.
- Read ids from `/runtime-config.json`, never from build-time variables. The three patterns are in
  `src/runtimeConfig.ts` and in `docker/40-veritier-config.sh`: change both together.
- Keep development sign-in out of the production bundle; `vite/productionBundle.test.ts` checks it.
- The CSP has no `unsafe-inline`: no inline scripts, `<style>` elements or `style` attributes in HTML.
- Set response headers only at server level in `docker/nginx.conf`: an `add_header` in a location drops all the others.
- The access log has five fields. Add none that carries an address, a path or text from the caller.
- Colours are the tokens in `src/styles.css` only; `vite/colours.test.ts` checks it. A new token has both themes and its
  contrast in ADR-0011.
- `public/theme.js` applies the stored theme before the first paint. It is not a module and shares its key with
  `src/theme.ts`.
- Reusable controls are in `src/components/ui/`, one file each, without knowledge of customer files or the api.
- Forms have `method="post"`, and personal fields have `autocomplete="off"` and `spellcheck="false"`.
- The api is the only validator. The SPA sends what was typed and owns the wording in `src/customerFiles/fieldMessages.ts`
  and, for findings, in `src/cases/findingMessages.ts`.
- Closed lists, countries and field codes are in `src/customerFiles/closedLists.json`; a .NET test compares it with Domain.
- An action that cannot be undone uses `src/components/TwoSteps.tsx`, with `isDanger` when it ends or erases something. A tier is always text, never colour alone.
- The lists of files, cases, decisions and reviews use `src/lists/FindList.tsx`. Filters are closed lists and live in the address, with the
  order. They offer only values that this release writes.
- The text of a search lives only in memory, in `src/lists/searchTexts.ts`. Never put it in the address, the history, the storage or a
  title.
- A page asks for the same thing once. A test counts the requests of a customer file.
- What a user can decide, the reasons, the statement and the next review date come from `decision-options`. The page repeats no
  rule; it owns the wording, in `src/customerFiles/decisionWords.ts`.
- Whether a review can start, its reasons and the days until it is due come from `review-options`. The wording is in
  `src/customerFiles/reviewWords.ts`.
- The comparison with a new list runs in `src/customerFiles/CompareWithList.tsx`. How many files are left comes from every answer. It stops
  on any failure and when an answer made no progress, so it never loops without end.
- An erasure runs in `src/pages/RetentionPage.tsx` until an answer has no cursor. Files that are refused stay due, so what is left never ends it.
- An erased file has no name, no cases and no links to them.
- The wording of audit actions, groups and failures is in `src/customerFiles/labels.ts`. Something unknown is "changed, or written by a
  newer release". "Everything matches." needs no failure **and** nothing left unchecked (ADR-0018).
- "Sign out" and the theme button stay on the first line of the header at every width, and at 1280 px so do all links of an Admin.
  `e2e/app/header.spec.ts` checks it.
- The header must work without the access: read it there with `useKnownAccess()`.
- `public/favicon.ico` and `public/apple-touch-icon.png` are made from `public/favicon.svg` by `scripts/render-icons.mjs`. Never edit them.
- Lists with pages use `src/components/PagedList.tsx`.
- A title never has personal data: give `PageHeading` a `title` when its heading does.
- One `PageHeading` per page: it sets the title and takes the focus. Use landmarks, real buttons and links, a visible
  focus and live regions for status messages.
- The contact address lives only in `src/contact.ts`. It is the one email address allowed in the repository.
- Pin exact versions. An install script needs an entry with its reason in `pnpm-workspace.yaml`.
