---
paths:
  - "src/backend/VeriTier.Adapters.DemoData/**"
---

# Demo data

The reasons are in ADR-0015.

- Call use cases only, never a repository or the database, with one scope per customer.
- Print counts, file ids and list references. Never a name, a document or a date of birth.
- A change to the generator changes the pinned hash and does not reach the files already seeded in production.
- The two demo users never get the id of an account, in Entra or in Development.
