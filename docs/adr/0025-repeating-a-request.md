# ADR-0025: Repeating a request

- Status: Accepted
- Date: 2026-12-24

## Context
An answer can get lost after the commit: the user sees an error, and the change is saved. They send it again. Many apis have an
`Idempotency-Key` for this. No document said what happens here.

## Decision
**A repeated write is safe because of versions and unique keys.** Every command names the version that the user saw, or creates something
with a unique key. The first request changes the version or takes the key, so the second one is refused and nothing happens twice. There is no
`Idempotency-Key`.

`RepeatedRequestTests` sends each request twice, without a change, and fails when an endpoint that is not a GET is missing from its table.

| Request | What stops the second one | Answer to it |
| --- | --- | --- |
| Create a file | The fingerprint of the document is unique | 409 `duplicate_document`, with the id of the first |
| Edit, submit, decide, start a review, end the relationship | The version of the file | 409 `stale_version` |
| Start or finish a case | The version of the case | 409 `stale_version` |
| Erase a draft on request | An erased file is no draft | 409 `not_erasable` |
| Publish a list | The edition is unique | 409 `edition_already_published`, with the id of the first |
| Compare the approved files | One comparison for each assessment and list version | 200, **with the next files** |
| Erase the files that are due | An erased file is not due | 200, **with the next files** |
| Searches, the audit check | They change nothing | 200 again |

## Where a repeat is not the same
- **Creating again with another document number makes a second file.** The number is all that tells two customers apart. Somebody who got no answer,
  corrects the number and sends the form again has both files. After a lost answer the form says to keep the number.
- **Creating again after the first file was erased makes a second file.** The erasure also removes the fingerprint (ADR-0022), so that the same person can
  start again.
- **"Compare" and "Erase due files" go on.** The second request does the next 50 or 25 files. That is what a run is, and no file is done twice. Whoever
  wants to do exactly one request must not send it again.

## Consequences
- **The second answer is a refusal, not the first answer again.** `stale_version` does not tell the user's own lost change from the change of somebody
  else. The page has to load the file to show which it was.
- A new write needs a version or a unique key, and its row in the test and in the table above.
- Nothing in the api and nothing in the web app sends a write again by itself. The user decides.

## Rejected options
- **`Idempotency-Key` with a table of answers:** one more place with traces of customers, which an erasure would have to find, for a case that is covered.
- **Only the unique keys, without versions:** they do not stop a second edit.
- **The same answer for the second request:** the api would have to know that both are one, which is what the key above is for.
