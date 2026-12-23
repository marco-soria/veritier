# Brief #06 — Customer file screens, Tailwind and themes

How to run it (Windows, PowerShell 7, repo root):
`Read docs/briefs/brief-06-customer-file-screens.md and execute it. Present your plan first and wait for my approval.`

## Goal
An analyst lists, opens, creates and edits customer files in the browser, and a guest reads them. The SPA moves to Tailwind
CSS with a light and a dark theme and gets VeriTier's own monogram. The api does not change.

## Context
- Read `AGENTS.md`, `.claude/rules/frontend.md`, ADR-0005, ADR-0007, ADR-0009 and Brief #05.
- `main` is at `149f463`: the four endpoints under `/api/v1/customer-files` are live, and production has no files yet.
- The SPA has a home page, an access page, a privacy page, 200 lines of hand-written CSS that follow the system theme, and
  a CSP without `unsafe-inline`.
- FinGuard has the owner's brand pattern (its D-333, D-335 and D-342): a monospace-style indigo monogram in the header that
  links home, and a favicon with the same letters on a dark tile. VeriTier follows it with its own letters.

## Decisions (with rejected options)
| # | Decision | Rejected |
| --- | --- | --- |
| 1 | Tailwind CSS 4 with its Vite plugin and configuration in CSS, plus its Prettier plugin so class order is checked. All are development dependencies, pinned | PostCSS setup; class order by taste |
| 2 | Components use **semantic colour tokens** only (`surface`, `ink`, `accent`, `danger`…). The default palette is removed, so a colour without a dark version cannot be used | `dark:` variants on every element: one forgotten variant is a broken theme |
| 3 | Each token is one `light-dark()` value. The theme is set by a `data-theme` attribute on `<html>`, and **CSS rules** turn it into `color-scheme` | Setting `style.colorScheme` from script: a build that rewrites `light-dark()` for older browsers cannot see it |
| 4 | Without a choice the app follows the system, live. One button switches to the other theme and stores it in `localStorage`, as in FinGuard | A three-way selector, which the owner replaced in FinGuard |
| 5 | A small same-origin script in `<head>`, not a module, applies the stored theme before the first paint, on both HTML pages | An inline script (the CSP forbids it); applying it in React (the wrong theme flashes) |
| 6 | Native form controls and a few components of our own | A component library or a form library for one form |
| 7 | **The server is the only validator.** The SPA sends what the user typed and shows the wording for each field code | Repeating the rules in TypeScript, where they drift |
| 8 | Closed lists, countries and codes live in one JSON file of the SPA, and a .NET test compares it with Domain. Labels belong to the SPA; country names come from `Intl.DisplayNames` | A reference-data endpoint: one more request and a loading state, and the labels would still be here |
| 9 | "Show more" adds the next page to the list | Numbered pages, which a cursor cannot give |
| 10 | Buttons a user may not use are not shown, and the page behind them says so. The api decides | Trusting the UI |

## Privacy rules of this slice
These are easy to miss, so each one has a test:
- The document title of a file's page is **"Customer file"**, never the customer's name: titles go to the browser's history.
  `PageHeading` gets a separate title for this. The heading may show the name.
- The form has `method="post"`. Without its script a form defaults to GET, which would put every field in the URL.
- Personal fields have `autocomplete="off"` and `spellcheck="false"`: some browsers send checked text to a service.
- No personal value in the URL, router state, `localStorage`, `sessionStorage` or the console.
- The form says that only invented data may be entered.

## Environment rules
- Never push, open PRs, or call any cloud, VPS, Dokploy, Entra, DNS or R2 endpoint. The owner does that.
- pnpm only. New packages: `tailwindcss`, `@tailwindcss/vite` and `prettier-plugin-tailwindcss`, stable, at least 3 days
  old. On 2026-12-23 the newest were 4.3.5, 4.3.5 and 0.8.1. Anything else: stop and ask.
- Synthetic values only. Start Aspire only through `scripts/dev-session.ps1`, and stop only what you started.

## Preflight (report each result, then present the plan and wait)
1. `main` is up to date at `149f463` or later and the tree is clean except for this brief. Create
   `feat/customer-file-screens`.
2. The three packages install under `minimumReleaseAge` and `strictDepBuilds` without an install script, and the image
   still builds on Alpine.
3. What the production build does to `light-dark()` with the current browser targets, and that decision 3 works on its
   output.
4. How Vite treats the non-module script of decision 5, in development and in the build, for both pages.
5. Whether MSAL returns a user to the page they opened before signing in. If it does not, they land on the start page;
   report it and do not build a mechanism.
6. Anything in this brief that contradicts an ADR, a rule file or the code.

## Tasks
### 1. Tailwind, tokens and themes
- Replace `styles.css`. Every existing page, the development sign-in and `redirect.html` move to Tailwind.
- Tokens: page, raised surface, ink, muted ink, line, control border, accent, accent hover, text on accent, danger, danger
  surface and focus. Accent as in FinGuard: Tailwind's indigo-700 in light and indigo-400 in dark, with indigo-800 and
  indigo-300 for hover.
- Contrast in both themes: text at least 4.5:1, control borders and focus ring at least 3:1. Measure and record them.
- Theme button in the header: its name says what it does ("Switch to dark theme"). A blocked `localStorage` breaks nothing.
  `theme-color` follows the system preference.
- The CSP and the headers do not change.

### 2. Monogram
- `Monogram.tsx`: this SVG, `fill="currentColor"`, hidden from assistive technology.
- Header: one link home with the monogram in the accent colour and the text "VeriTier". The name of the link is the text.
- `favicon.svg`: the same letters in `#818cf8` on a `#09090b` tile (`<rect width="32" height="32" rx="6"/>`).

```svg
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 32 32">
  <path d="M4.5 8H7.8L10.5 18.8L13.2 8H16.5L12.2 24H8.8Z" />
  <path d="M18 8H28V11H24.5V24H21.5V11H18Z" />
</svg>
```
In the header, crop the viewBox to the letters so that they align with the text. ICO and PNG icons wait for Phase 5.

### 3. Access, routes and navigation
| Route | Shows |
| --- | --- |
| `/` | Signed out: the introduction. Signed in: goes to `/customer-files`, replacing the history entry |
| `/customer-files` | The list |
| `/customer-files/new` | The form, for Analyst or Reviewer |
| `/customer-files/:id` | The detail |
| `/customer-files/:id/edit` | The form with the current values, for Analyst or Reviewer |
| `/access` | "Your access", without the sentence about a later phase |

- Signed-out visitors get the sign-in prompt on every signed-in route.
- Load `/api/v1/me` once per session and share it. While it loads or fails, show the states the access page has today.
- Header navigation with the current page marked. It stays usable at 320 px without horizontal scrolling.

### 4. Api client
- Add create, edit, get and list. Requests of a page that has gone away are cancelled.
- New outcomes: invalid fields (field and code), stale version, duplicate document (existing id), not found. Read only
  `code`, `errors[].field`, `errors[].code` and `existingId`, and check their shape. An unknown code or field becomes a
  general message, never a crash and never server text.

### 5. Screens
- **List:** name (link), status, created and updated. "Show more" while there is a next page; a live region says how many
  were added and the focus does not jump. An empty list says so, with a "New file" link for those who can create.
- **Detail:** personal details, document ("ends in 3456"), declared risk data, status and times. Labels instead of codes.
  "Edit" only for those who can. An unknown id shows a not-found message with a way back.
- **Form:** three groups, the same for create and edit.
  - Nothing is preselected, the PEP answer included.
  - On errors: a summary at the top takes the focus and links to each field; each field has its message and
    `aria-invalid`. Typed values stay.
  - Edit: the number starts empty, with its last 4 as a hint, and empty means "keep it". The request then leaves it out.
  - Stale version: say that the file changed, keep what was typed, and offer to load the current version.
  - Duplicate: say so and link to the existing file.
  - A second click while sending does nothing.
  - After saving: go to the detail and announce that it was saved.
- Dates of birth are calendar dates, never moved by the time zone. Times show in the user's zone.

### 6. Documents
- ADR-0011 "Styling and themes" (decisions 1–6). `frontend.md`: tokens only, theme script, titles without personal data,
  forms with `method="post"`, the JSON file of closed lists. `README.md` status. The privacy page adds that the chosen
  theme is kept in the browser. Decisions delta.

## Tests
| Kind | Proves |
| --- | --- |
| Vitest | The client maps every outcome, and a malformed answer is a general error |
| Vitest | Form: every code of every field has its own wording; errors, stale and duplicate keep the typed values; an empty number is left out of an edit; one request for two clicks |
| Vitest | Access: each role and a guest see the right buttons; opening `/new` or `/edit` without the role explains it |
| Vitest | Theme: no choice, stored choice, unknown stored value, blocked storage; the head script and React use the same key |
| Vitest | Calendar dates in a zone west and one east of UTC |
| .NET unit | The JSON file equals Domain's closed lists, countries and field codes, both ways |
| Production bundle | No inline script or style, no `data:` address, no `style` attribute in HTML; the development sign-in is still absent |
| E2E, app | An analyst creates a file, gets field errors, gets the duplicate link, edits it, and meets a stale version. The form works with the keyboard alone |
| E2E, app | A guest and an Admin read and see no way to write |
| E2E, app | "Show more" over more than 50 files shows each file once |
| E2E, app | After using the form: no personal value in the URL, title, storage or console |
| E2E, app | axe in both themes on the list, the detail, the form and the form with errors; no horizontal scrolling at 320 px |
| E2E, image | Under the production CSP: no console message, the theme follows the system, a stored theme is there at the first paint, and both pages have styles |

## Acceptance
- `format:check`, `lint`, `test`, `build`, `dotnet test`, E2E, the web image smoke and the Compose smoke pass; report counts.
- No colour outside the tokens in any component.
- Screenshots of the list, the detail and the form with errors, in both themes and at 1280 and 375 px, in a folder outside
  the repository for the owner's review. Give me the path **before** the documentation commit.
- The size of CSS and JavaScript (gzip) before and after.

## Out of scope
Submit, screening and risk; search and filters; deleting a file; a warning for unsaved changes; the audit timeline;
translations; other favicon formats; any change to the api or the CSP.

## Commit plan
1. `docs: add brief 06`
2. `feat: style the web app with Tailwind tokens and two themes`
3. `feat: add the VeriTier monogram and favicon`
4. `feat: list and show customer files`
5. `feat: create and edit customer files`
6. `docs: record styling and themes`

## PR
Title: `feat: add the customer file screens with light and dark themes`

Write the body to `.git/veritier-pr-body-06.md` from the template. Owner's commands:
```powershell
git push -u origin feat/customer-file-screens
gh pr create --base main --head feat/customer-file-screens --title "feat: add the customer file screens with light and dark themes" --body-file .git/veritier-pr-body-06.md
```
After the PR is merged:
```powershell
git switch main
git pull --ff-only
git branch -D feat/customer-file-screens
```

## Owner steps after the merge
1. The deploy ends with `RESULT: PASS (8/8)`.
2. Sign in with the analyst account and create **one** file with invented data. It cannot be deleted yet, and guests see it.
3. Check both themes, a phone, and that a guest cannot create.

## Report back
Preflight results; test counts; contrast table; sizes; the screenshots' path; IDs assigned; deviations; anything not
verified. End with the Close-out block, including the after-merge commands.

## Decisions delta (append to `docs/decisions.md` under the session's date and "Brief #06"; take the next free IDs)
| Decision | Notes |
| --- | --- |
| Tailwind CSS 4 with semantic tokens only; no component library | ADR-0011; closes the open part of VT-D-039 |
| Light and dark themes: the system's until the user chooses, applied before the first paint | ADR-0011 |
| VT monogram in FinGuard's style, as an SVG in the header and the favicon | |
| The server is the only validator; the SPA owns the wording of each code | Follows VT-D-068 |
| Closed lists are one JSON file in the SPA, compared with Domain by a test | |
| Page titles never carry personal data, and forms never use GET | |
