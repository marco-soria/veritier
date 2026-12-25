# ADR-0024: Loading data in the web app

- Status: Accepted
- Date: 2026-12-24

## Context
Most React apps use a library for server state, such as TanStack Query. This one has `send` for every request, the hook `useLoad` (43 lines) and
`FindList` for lists. No document said why.

## Decision
**No library for server state for now.** `useLoad` loads when a component appears, cancels when it goes away and can load again. Customer data
is cached nowhere (ADR-0019).

The [defaults of TanStack Query](https://tanstack.com/query/latest/docs/framework/react/guides/important-defaults), read on 2026-12-24, are the
opposite of what this app decided:

| Default of the library | Here |
| --- | --- |
| Data stays in memory for 5 minutes after the last component that used it | Names go away with the page, and an erased customer is not kept |
| Old data is shown while new data loads | After a step of the user, the old state must not be on the page |
| It loads again when the window gets the focus, the network comes back or a component appears | Each request counts for the limit of 300 a minute, and what somebody reads does not change by itself |
| A failed read is repeated 3 times, and meanwhile the page looks as if it were still loading | The user sees what happens |

All of them can be changed. What stays then is a hook that loads, cancels and loads again, which we have.

## What we give up
- **Two components that need the same data ask twice.** Today a page gives the data to its parts, or each part has an endpoint of its own.
- **Nothing is refreshed by itself.** Somebody who leaves a page open sees the state of when it was loaded. A write with an old version is refused
  (ADR-0025), so nobody overwrites what they did not see.
- **Going back loads again.** The queries take milliseconds.
- **No tools to look at the cache, and no known pattern for a new developer.** They read one short hook instead.
- **Repeating a read during a short outage is ours to write** (ADR-0026). It lives in `api/outage.ts` (105 lines) and in `send` in `api/client.ts`, which grew from
  103 to 170 lines. `useLoad` only grew from 33 to 43.

## What would change the decision
Any one of these:
- Several parts of a page need the same data at once, and giving it down from the page becomes the harder way.
- A page has to refresh by itself, for example a queue that several people watch.
- A page shows a change before the api confirms it, and has to take it back when it is refused.
- `useLoad` starts to grow its own cache, or rules of its own for when data is old.

**Since ADR-0026 the last one is close.** `useLoad` has a `refresh` that keeps the old result while VeriTier cannot be reached. It is not there yet: the result
lives in the component and goes away with it, so there is still no cache, and nothing decides by itself that data is old. The user asks for the reload, and the
old result is shown only during an outage, with a message. A second rule of this kind would be the reason.

Then the library comes in with no cache time for customer data, no silent repeats and everything cleared on sign-out.

## Rejected options
- **Adding it to show it:** a dependency without a problem that it solves here.
- **SWR, RTK Query:** the same question with the same answer.
- **Loaders of the router:** they move the loading to the route. The parts of a page load on their own, so that one failure does not take the page.
