---
paths:
  - "tests/**"
---

# Testing

- Name tests `Method_Scenario_ExpectedResult`.
- Run database tests on PostgreSQL through Testcontainers. Never use an in-memory provider.
- Do not mock `DbContext`. Test the adapter against the database, or replace the port.
- Use obviously synthetic values in test data and snapshots.
- Give every threshold a boundary table: just below, exactly at and just above. This covers the name-match score, the
  risk score bands and the 18+ check.
