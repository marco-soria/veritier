# VeriTier

VeriTier is a KYC/AML onboarding workbench for individual customers. It is a portfolio project about a regulated
workflow: screening, explainable risk scoring, four-eyes approval and a tamper-evident audit trail.

> **All data is synthetic.** VeriTier uses no real customers and no real sanctions or PEP lists. It is not a compliance
> product and gives no legal advice.

## Status
The api creates, edits and lists customer files in draft, and every change adds one entry to a tamper-evident audit
trail in the same transaction. An admin publishes versions of a synthetic sanctions and PEP list. Submitting a file
screens it against the active list, scores it with a versioned risk policy and gives it a due-diligence tier, with
every point, rule and hit stored. A hit or an Enhanced tier opens a review case, which ends dismissed or escalated
once somebody has said what each hit is. Then a second person approves the file, rejects it or sends it back for
information. One rule in Domain refuses whoever prepared the file or worked on its case. An approved file has the date of its next
review: starting that review sends it through submission, screening, scoring and a decision by another person again. When
a new list is published, the approved files are compared with it, and one with new hits needs a review. When the relationship with a customer ends or a file is rejected, an admin erases the personal data after
a short demo period, and the audit trail still verifies. An admin checks the whole
trail against the rest of the database, and can keep its last hash outside the system to prove later that nothing
was removed. Commands create 200 invented customers and open missing cases through the same use cases.

The web app signs in with Entra External ID: analysts and reviewers list, open, create, edit and submit files, work
on cases, decide, compare approved files with a new list, start reviews and end relationships, everyone signed in finds files, cases, decisions and due reviews by name and filters, and reads the reasons for each
tier, the lists, the risk policy and the history of each file, and it has a light and a dark theme. Both are in a
generated Compose file, and every green commit on `main` publishes their tested images and deploys them to
<https://veritier.marcosoria.dev>.

## Run it locally
You need the .NET SDK from `global.json`, Docker, PowerShell 7, the Aspire CLI 17.0.1, Node 26 and pnpm 12.

```powershell
pwsh scripts/dev-session.ps1 -Snapshot      # note what is already running
pwsh scripts/dev-session.ps1 -StartAspire   # prints the dashboard address
pwsh scripts/dev-session.ps1 -Stop
```

Open <http://localhost:5173>. There are two kinds of sign-in, and the api and the web app always use the same one:

- **Development (default):** choose one of five identities. It needs no account and exists only on a development machine.
- **Entra External ID:** set four values in the AppHost's secret store. See the
  [Entra setup](docs/runbooks/entra-setup.md).

The first start on an empty database logs one harmless EF Core error about the missing migrations history table.

### Look at the api
[`docs/api/openapi.json`](docs/api/openapi.json) describes every endpoint: who may call it, what it answers and the codes of its errors. The
tests compare it with the real answers.

In Development the api also shows it with Scalar, at <http://localhost:5217/scalar>. To send a request there you need a token. This copies
one that is valid for an hour. The users are `analyst`, `analyst2`, `reviewer`, `admin` and `guest`:

```powershell
(Invoke-RestMethod http://localhost:5217/dev/token -Method Post -ContentType application/json -Body '{ "user": "analyst" }').accessToken | Set-Clipboard
```

Paste it as "Bearer Token" under "Authentication". It is gone after a reload. With Entra, `/dev/token` does not exist.

## Test it
All but the unit tests need Docker.

```powershell
dotnet test
pnpm --dir src/frontend/veritier-web install --frozen-lockfile
pnpm --dir src/frontend/veritier-web test
pnpm --dir src/frontend/veritier-web exec playwright install chromium   # once per machine
pwsh scripts/e2e.ps1               # the web app with the real api
pwsh scripts/web-image-smoke.ps1   # the web container with a mocked Entra
pwsh scripts/compose-smoke.ps1     # both images in the published Compose file
```

## Documentation
- [Baseline](docs/veritier-baseline.md): scope, domain rules and roadmap
- [The api](docs/api/openapi.json) (OpenAPI 3.1)
- [Architecture decision records](docs/adr/README.md)
- [Decisions log](docs/decisions.md)
- [Deployment conventions](docs/deployment-conventions.md)
- [Entra setup](docs/runbooks/entra-setup.md)
- [Release](docs/runbooks/release.md)
- [Demo data](docs/runbooks/demo-data.md)
- [Open the missing cases](docs/runbooks/open-cases.md)
- [Check the audit trail](docs/runbooks/audit-check.md)
- [Retention](docs/runbooks/retention.md)
- [Git workflow](docs/git-workflow.md)

## License
[MIT](LICENSE)
