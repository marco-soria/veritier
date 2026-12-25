# Release

The reasons are in ADR-0008. This file holds names only, never values.

## What a merge does
1. CI runs on `main`. When it is green, the `images` workflow starts on the same commit.
2. It builds both images, runs the Compose smoke on them and pushes `ghcr.io/marco-soria/veritier-{api,web}:<full sha>`.
3. If the commit is still the head of `main`, the `main` tags move to the same digests. If not, the summary says so, the
   run stays green, nothing is deployed and the run of the newer commit moves them.
4. The deploy job runs its gate, asks Dokploy to deploy and runs `verify-release`. It says "Skipped: disabled" while
   `DEPLOY_ENABLED` is not `true`.

GitHub keeps one waiting run. When merges come faster than the workflow, a commit in between can end without images.

## Make a release
A release is a tag on a commit that is already deployed. Its notes are a file, `docs/release-notes/<tag>.md`, in the pull request that is merged last.

1. Before the merge, run the `[auto]` steps of the [manual smoke](../testing/manual-smoke.md), `pwsh scripts/demo.ps1 -Screenshots` among them.
2. Merge, and wait until the deploy job ends with `RESULT: PASS (8/8)`. **Merge and push nothing else until the tag exists.**
3. Compare the SHA of the site with the head of `main`, and tag that SHA. The command does nothing when they differ:

   ```powershell
   git switch main
   git pull --ff-only
   $sha = git rev-parse HEAD
   $live = (Invoke-RestMethod https://veritier.marcosoria.dev/version.json).sha
   if ($live -ceq $sha) {
     gh release create v1.0.0 --target $sha --title "VeriTier v1.0.0" --notes-file docs/release-notes/v1.0.0.md
   } else { "No release: the site runs $live, and main is at $sha." }
   ```

4. Open the release page and follow its links. Those to files of the tag work only from now on.

**When the deploy does not pass, there is no tag.** Fix it with another pull request and start again at step 1, with the commit of that merge. If the
site is broken meanwhile, [roll back](#roll-back) first. A tag that exists never moves: a fix after it is a new version.

## Read the digests
The summary of the `images` run lists image, tag and digest. To check a tag:

```powershell
docker buildx imagetools inspect ghcr.io/marco-soria/veritier-api:<full sha>
```

`main` shows the same digest while that commit is the released one.

## Run it by hand
Actions → `images` → Run workflow, on `main`. It publishes the head of `main`; images that exist are not rebuilt. It
deploys only with `deploy` checked and `DEPLOY_ENABLED` set to `true`.

## First deploy
Done on 2026-12-22 (VT-D-062) with `docs/runbooks/veritier-first-deploy.md` in `marcosoria-infra`. To repeat it on a new
server, follow that runbook with the full SHA of a green run. Two points differ from the older apps:
- Register two redirect URIs in Entra, `/redirect.html` and `/`, as in [entra-setup.md](entra-setup.md).
- `DOKPLOY_COMPOSE_ID` is a secret, because GitHub prints variables in the public log.

The first deploy is by hand. Then set `DEPLOY_ENABLED` to `true` and run the workflow once with `deploy` checked.

## Roll back
1. Set `DEPLOY_ENABLED` to `false`.
2. In Dokploy, set `IMAGE_TAG` to an earlier full SHA and deploy.
3. Run `verify-release.ps1` from `marcosoria-infra` with that SHA.
4. After the fix is merged, set `IMAGE_TAG` to `main`, deploy, verify, and set `DEPLOY_ENABLED` to `true`.

Migrations are not rolled back; they are additive, so the earlier version runs on the newer schema.

The audit trail sets a limit. After a newer release has written a new audit action, roll back only to
`aed45f54463b512bc024f8f0ea6b5d6c655c605a` (VT-D-079) or a later release. An older one cannot read that entry, so every
save fails. Publishing a screening list writes the first such action. This release was checked on 2026-12-23: it creates
and edits files on the newer schema after a list was published.

The status `Submitted` sets another limit. Once a customer file has been submitted, roll back only to
`b1ff35ba903a98ef299a2d24424850f9237f94fa` (VT-D-084) or a later release. An older one was measured on 2026-12-23 with such a file: it still lists and shows it, and
saves other files, but an edit of the submitted file is a 500. By its code, its web app shows the status as "Unknown" and
still offers "Edit".

That release was checked on 2026-12-23 on a database of the next one, after submissions. It starts, lists and shows the
submitted files without their tier, answers 409 to an edit of one, and creates and edits other files. The audit chain
verified after its entries and again after the return to the newer release.

A release before review cases opens none (ADR-0016). Release `bfecb01` was run on 2026-12-23 on a database of the next one
that had 70 cases: it starts, lists the files and submits one with a strong hit, without a case. After going back to a release
with cases, run `open-cases` as in [open-cases.md](open-cases.md). In that measurement it opened exactly the missing one.

A decision sets another limit. Once one is written, roll back only to `969e4bd0147b1796b6a84fa0abe9aa66f0343a99` or a later
release (ADR-0017). That release was run on 2026-12-23 on a database of the next one with an approved, a rejected and a
sent-back file. It starts, lists and shows them, answers 409 to an edit and to a submission of each, and creates and submits
other files. It cannot decide, and nobody can correct a file that was sent back until the newer release returns. The newer
release then decided on a file that the older one had submitted.

A started review sets another limit. Once one was started, roll back only to `9cda9038245b7d9e3c9a97785a80ae93e7fc9d6b`
or a later release (ADR-0020). That release was run on 2026-12-24 on a database of the next one with files in review, submitted again,
sent back during a review and approved again:
- It starts, and its lists and the pages of those files work.
- **Reviews wait there until the newer release returns.** An edit, a submission and a decision of a file in review are a 409.
- A file that was submitted again can be decided. Whoever started its review is still refused, with a 403.
- A file that was sent back can be submitted, and other files are created, submitted and approved.
- Its audit check reports one `unreadable_value` for each started review and counts what depends on it as not checked. That is
  expected there, and not a sign of tampering.

Back on the newer release, the check found no problem, and a review that had waited was submitted and approved.

A comparison with a new list sets another limit. Once one was saved, roll back only to
`3d2ab1f7620987eb5891abdada7b3f1929c11cdb` or a later release (ADR-0021). That release was run on 2026-12-24 on a database of the next one
with three compared files: two with new hits, one of them already in review with the reason `NewScreeningList`.
- It starts, and its lists, "Reviews" and the history of those files work. The history has the comparison as an action that it does not know.
- The file in review can be submitted. Other files are created, submitted and approved.
- **It does not show new hits.** A file that has some looks like any other approved file, and somebody can start its review as
  `RequestedEarly`: that was a 200. The history then hides why. It refuses `NewScreeningList` with a 400.
- Its audit check reports one `unreadable_value` for each comparison, and counts the state, the preparers and four eyes of those files as
  not checked. That is expected there, and not a sign of tampering.

**So do not start a review there of a file that had new hits. Wait for the newer release.** Before the rollback, write down which files
"Reviews" shows with the filter "New hits": the older release cannot tell.

Back on the newer release, the check found no problem.

The end of a relationship and an erasure set the current limit. Once a file was closed or erased, roll back only to
`44c942c3a4b5dfd9a1c3ce8a0cdde85ffb8b3ca6` or a later release (ADR-0022). An older one answers the whole list "Customer files" with a 500 because of
one erased file. That release was run on 2026-12-24 on a database of the next one with a closed, an erased and an approved file. The first two
had a hit, a case, a decision, a review and a comparison each:
- It starts, and its lists and the pages of those files work. The page of a removed case is a 404.
- An edit, a submission, a decision and a review of the closed and of the erased file are a 409. Other files are created and submitted.
- The history of the erased file is there without the entries of its cases.
- **Nobody can end a relationship or erase there.** Files that are due wait until the newer release returns.
- **Its audit check reported exactly 10 failures and 7 rows not checked,** all about those two files. That is expected there, and not a sign of
  tampering:

  | File | Failures |
  | --- | --- |
  | Closed | `unreadable_value` |
  | Erased | `unreadable_value` twice, and `assessment_missing`, `case_deleted`, `case_end_unmatched`, `comparison_unmatched`, `decision_unmatched`, `review_unmatched` and `four_eyes_unproven` once each |

  The numbers grow with the closed and erased files and with what each one had. A failure about any other file is not expected.

Back on the newer release, the check found no problem.

Never run `Down` of the migrations: with an erased file, the columns cannot be required again.

The audit check adds no stored value and only an index, so it does not move that limit. After a rollback and the return, run the
check as in [audit-check.md](audit-check.md).

## A file that nobody may decide on
Whoever prepared a file, started a review of it or worked on its case never decides on it. When the file also needs a reviewer, every
reviewer account can be ruled out. A review cannot be cancelled, so the way out is another account with the role Reviewer in Entra
([entra-setup.md](entra-setup.md)). Production has two.

## When the database cannot be reached
Pages say "VeriTier cannot be reached. Trying again…" and go on by themselves when it is back; nobody has to restart the api (ADR-0026). `/health` is a 503
within about 3 seconds, and `/alive` stays 200. The log of the api has one line for each request, `The database is not available`, with a reason:

| Reason | Look at |
| --- | --- |
| `CouldNotConnect` | Is PostgreSQL running, and has it free connections? With a healthy `/health`, the pool of the api is full: something of ours is slow |
| `ConnectionLost` | A restart of PostgreSQL. Saves of that moment are there whole or not at all |
| `CommandTookTooLong` | With a healthy `/health` it is probably a slow query or a lock of ours, not an outage |

## Variables of the Compose file
They are set in Dokploy; `deploy/compose/.env.example` lists them all. A release that adds a required variable needs it
there **before** the merge, because every green merge deploys and the api does not start without it.

`VERITIER_DOCUMENT_HASH_KEY` is the key of the document fingerprints (ADR-0009). Generate it once, keep it in the password
manager and never change it. Losing it ends duplicate detection for the files already saved. A restore on a new server
needs the same key.

## Settings of the `production` environment
| Name | Kind | For |
| --- | --- | --- |
| `TS_OAUTH_CLIENT_ID`, `TS_OAUTH_SECRET` | Secret | Joining the tailnet as `tag:ci` |
| `DOKPLOY_API_KEY`, `DOKPLOY_COMPOSE_ID` | Secret | Dokploy's deploy endpoint |
| `DOKPLOY_HOST` | Variable | Dokploy's name in the tailnet |
| `APP_URL` | Variable | The address that `verify-release.ps1` checks |
| `DEPLOY_ENABLED` | Variable | Only `true` lets the job deploy |

## Test it locally
`pwsh scripts/compose-smoke.ps1` builds both images and runs the same checks. `-SkipBuild` tests the images of the last
run. It needs Docker and the network `10.91.0.0/24` free.
