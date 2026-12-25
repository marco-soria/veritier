---
paths:
  - "tests/**"
  - "src/frontend/**/*.test.*"
---

# Testing

- Name tests `Method_Scenario_ExpectedResult`.
- Run database tests on PostgreSQL through Testcontainers. Never use an in-memory provider.
- Do not mock `DbContext`. Test the adapter against the database, or replace the port.
- To test a race, make the requests wait with `Database.RaceAsync`; do not rely on timing.
  `Database.WhileHeldAsync` holds one request at the audit lock while another runs to its end.
- `DatabaseLine` breaks the connection to the database at an exact moment, also inside a commit, and counts the connections.
- An E2E test that stops the database belongs to the Playwright project `outage`, which has a server of its own.
- Start or stop no container while a browser is open, also not one that ends by itself: on Linux the network changes, and Chromium cancels
  its requests. Stop the server inside the container.
- Use obviously synthetic values in test data and snapshots.
- A value that a test looks for where it must not be has a letter after F, or is long: ids and hashes have any four digits by chance.
  Check it with `SearchedValue.AssertNotByChance`.
- Give every threshold a boundary table: just below, exactly at and just above. This covers the name-match score, the
  risk score bands and the 18+ check.
- `AuditCheck.RunAsync` runs the check of the product (ADR-0018). Use it after a test that writes to the trail.
- `AuditScene` is a database with a full history; each test tampers with a copy of it. A new step gets a change that only it can find.
- Start the Api with `ApiFactory`. Get a token from `TestTokens.Create` (Production, local signing key) or from
  `POST /dev/token` (Development).
- A measurement is a `[Fact(Explicit = true)]` test: a normal run skips it. Its summary has the command.
- An E2E test never waits for another file. What it needs comes from a project dependency in `playwright.config.ts` or from
  its own setup. `e2e.ps1 -Workers 1` shows an order that was luck.
- The active screening list is shared by a whole database. A test that publishes another edition belongs to the Playwright project
  `screening`, which has a database of its own.
- An E2E test asserts on a locator with an assertion that retries, never on a value that it read once.
- A Vitest test that counts requests, or says that there was none, first waits for what the last answer shows and then for `settled()`.
  Never count inside `waitFor`: it accepts the count before a request too many.
- Run `e2e.ps1` and `web-image-smoke.ps1` one after the other: both write to `test-results`.
- `ApiFactory` compares every answer with `docs/api/openapi.json` (ADR-0023). When it fails, correct the declaration of the endpoint, not the
  test, unless the answer itself is wrong.
- A new endpoint that is not a GET gets a row in `RepeatedRequestTests`.
- `DemoStory` writes the story of `scripts/demo.ps1`, and `DemoStoryTests` pins its numbers and the five takes. The videos and the README use
  them: when one changes, change those too.
- The Playwright project `readme` runs only in `scripts/demo.ps1 -Screenshots`. No picture shows when a list was published.
- An unknown path returns 401 to an anonymous caller, because the fallback policy covers it. Test 404 with a token.
