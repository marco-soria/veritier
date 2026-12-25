# ADR-0011: Styling and themes

- Status: Accepted
- Date: 2026-12-23

## Context
The first customer screens need a form, a list and two themes. The CSP has no `unsafe-inline` (ADR-0007), so no part of
the page may bring inline scripts or styles. A form also holds typed values that a redirect to Entra would lose.

## Decision
- Tailwind CSS 4 with its Vite plugin, configured in `src/styles.css`. Its Prettier plugin checks the class order.
- Components use semantic colour tokens only. The default palette is removed, and `vite/colours.test.ts` refuses any
  other colour.
- Each token is one `light-dark()` value. `data-theme` on `<html>` chooses the theme, and CSS rules turn it into
  `color-scheme`: the build rewrites `light-dark()` and has to see those rules.
- Without a choice the app follows the system, live. One button switches to the other theme and stores it in
  `localStorage`.
- `public/theme.js`, a plain script in `<head>` of both pages, applies the stored theme before the first paint.
- Controls are native. The reusable ones are in `src/components/ui/` and know nothing about customer files or the api.
- There is no component library for now. shadcn/ui on Base UI was considered and postponed: native controls cover this
  form, some of its parts insert inline styles that the CSP blocks, and its tokens and `dark` class would need adapting.
  Reconsider it at the first modal dialog, tabs or searchable select, expected in Phase 3, and add components one by one.
- **Saving never redirects by itself.** For POST and PUT, `getAccessToken({ redirect: false })` rejects with
  `SignInRequiredError` when Entra needs the user. The form keeps the typed values, says that signing in clears them, and
  waits for the user. Reads may still redirect.
- **The confirmation of a final action has "Cancel" first and the final button apart from it** (`TwoSteps`). The focus goes to the question, so pressing Enter
  twice does nothing. The final button has the colour of danger when it ends or erases something: ending a relationship, erasing, rejecting. Its words always
  say what it does, so nobody needs the colour. The owner had closed a file by accident.

Contrast measured on 2026-12-23, the danger button on 2026-12-24. `vite/colours.test.ts` checks the text on filled buttons.
The minimum is 4.5 for text and 3 for borders and the focus ring:

| Token on background | Light | Dark |
| --- | --- | --- |
| ink on page / surface / danger surface | 17.71 / 16.11 / 16.19 | 19.06 / 16.97 / 15.48 |
| muted ink on page | 7.71 | 7.58 |
| accent on page / surface | 8.09 / 7.36 | 6.35 / 5.66 |
| accent hover on page | 10.05 | 9.89 |
| text on accent / accent hover | 8.09 / 10.05 | 6.35 / 9.89 |
| danger on page | 6.42 | 6.88 |
| text on danger, also with the pointer over it | 6.42 | 6.88 |
| danger button on surface | 5.84 | 6.13 |
| danger link on danger surface | 7.39 | 16.16 |
| control border on page | 4.82 | 4.12 |
| danger border on danger surface | 5.86 | 5.59 |
| focus ring on page / surface / danger surface | 8.09 / 7.36 / 7.39 | 6.35 / 5.66 / 5.16 |

## Consequences
- A colour without a version for both themes cannot be used. A new token needs its contrast in this table.
- The storage key is in `public/theme.js` and in `src/theme.ts`; a test runs both.
- After a choice there is no way back to the system's theme except clearing the site's data.
- Signing in again clears a form. Keeping it would need browser storage, which the privacy rules forbid.

## Rejected options
- **`dark:` variants on every element:** one forgotten variant is a broken theme.
- **`style.colorScheme` from script:** the CSS that the build writes cannot see it.
- **An inline theme script, or the theme applied in React:** the CSP forbids the first, and the second flashes.
- **A form library:** too much for one form.
