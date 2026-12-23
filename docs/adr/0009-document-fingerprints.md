# ADR-0009: Document fingerprints

- Status: Accepted
- Date: 2026-12-22

## Context
Two files for one document would send the same person through screening twice, so duplicates must be found. The document
number itself must not be stored (VT-D-010). Two countries can issue the same number.

## Decision
- There is one file per document. A second one is refused with the id of the existing file.
- The issuing country is captured, with the document type and number, only to tell documents apart.
- The fingerprint is HMAC-SHA256 over the canonical form of ADR-0010: the line `veritier-document-v1`, then type, issuing
  country and normalized number, each written as its length in UTF-8 bytes, a colon and the value.
- The normalized number has no spaces, hyphens or periods and is upper case. It exists only during the request; the file
  keeps the fingerprint and the last 4 characters.
- The key is `DocumentHash:Key`, from the environment: base64 of at least 32 bytes. The api does not start without it.
- `DocumentHasher` is a plain Application class that Api builds with the key.
- The key is not rotated: without the numbers, old fingerprints cannot be computed again.

## Consequences
- Editing a file without sending the number is possible only while type and issuing country stay the same.
- Losing the key ends duplicate detection for the files already saved, and nothing else.
- Whoever has both the key and the database can recover numbers by trying them. The key is never in VeriTier's
  database, that database's backups or the repository.
- Dokploy's own backup includes the environment, and so the key. It is in the same private bucket as the database backups,
  so whoever can read the whole bucket has both. This is accepted because all data is synthetic; real data would need
  separate buckets.
- If rotation is ever needed, a key id column can be added; every existing row has key 1.

## Rejected options
- **A plain SHA-256:** document numbers are few enough to try them all.
- **Hashing type and number only:** two people with the same number from two countries would look like one.
- **A warning instead of a refusal:** duplicates would reach screening.
- **A port and an adapter for the hash:** HMAC is in the base library and does no I/O. An external key service would
  justify them.
