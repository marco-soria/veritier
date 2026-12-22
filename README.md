# VeriTier

VeriTier is a KYC/AML onboarding workbench for individual customers. It is a portfolio project about a regulated
workflow: screening, explainable risk scoring, four-eyes approval and a tamper-evident audit trail.

> **All data is synthetic.** VeriTier uses no real customers and no real sanctions or PEP lists. It is not a compliance
> product and gives no legal advice.

## Status
The backend skeleton runs: health, version, sign-in with roles, database migrations and a generated Compose file. There
are no customer, screening or case features yet. The web app and the first deployment come next.

## Run it locally
You need the .NET SDK from `global.json`, Docker, PowerShell 7 and the Aspire CLI 17.0.1.

```powershell
pwsh scripts/dev-session.ps1 -Snapshot      # note what is already running
pwsh scripts/dev-session.ps1 -StartAspire   # prints the dashboard address
pwsh scripts/dev-session.ps1 -Stop
```

The dashboard shows the address of the api. In Development, `POST /dev/token` with `{ "user": "analyst" }` returns a
token for `GET /api/v1/me`. The other users are `analyst2`, `reviewer`, `admin` and `guest`.

The first start on an empty database logs one harmless EF Core error about the missing migrations history table.

Run the tests with `dotnet test`; they need Docker.

## Documentation
- [Baseline](docs/veritier-baseline.md): scope, domain rules and roadmap
- [Architecture decision records](docs/adr/README.md)
- [Decisions log](docs/decisions.md)
- [Deployment conventions](docs/deployment-conventions.md)
- [Git workflow](docs/git-workflow.md)

## License
[MIT](LICENSE)
