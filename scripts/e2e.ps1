#!/usr/bin/env pwsh
# End-to-end tests with development sign-in: a throwaway PostgreSQL container, the api in Development and the Vite server
# on free ports, then Playwright; then the seed command and the tests of the seeded database; then the tests that publish
# a second list, those of "Retention" and those of an outage, each with a database, an api and a Vite server of their own. Runs the same
# way on Windows and in CI, and always stops what it started.
# It does not use the AppHost, so the owner's Entra secrets play no part.
# First run on a machine: `pnpm install` and `pnpm exec playwright install chromium` in src/frontend/veritier-web.
[CmdletBinding()]
param(
    # How many tests run at once. 0 leaves it to Playwright, which counts the cores: CI has fewer than a workstation.
    [ValidateRange(0, 64)]
    [int] $Workers = 0
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$web = Join-Path $root 'src/frontend/veritier-web'
$apiProject = Join-Path $root 'src/backend/VeriTier.Api'
$id = [guid]::NewGuid().ToString('N')
$container = "veritier-e2e-$id"
$outageContainer = "$container-outage"
$logs = Join-Path ([System.IO.Path]::GetTempPath()) "veritier-e2e-$id"
$processes = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$workerOption = $Workers -gt 0 ? @("--workers=$Workers") : @()

. (Join-Path $PSScriptRoot 'app-environment.ps1')

$passed = $false
New-Item -ItemType Directory -Path $logs | Out-Null
try {
    dotnet build $apiProject --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'The api did not build.' }

    # The same image as the AppHost.
    $databasePort = Start-Postgres $container

    $apiSettings = Start-App 'first' 'veritier'

    Push-Location $web
    try {
        pnpm run e2e --project=app @workerOption
        if ($LASTEXITCODE -ne 0) { throw 'The end-to-end tests failed.' }

        # Beside the running api, as in production. It needs the list that the tests published.
        $seed = Start-Process 'dotnet' -ArgumentList 'bin/Debug/net10.0/VeriTier.Api.dll', 'seed' -NoNewWindow -Wait `
            -PassThru -WorkingDirectory $apiProject -Environment $apiSettings
        if ($seed.ExitCode -ne 0) { throw "The seed command ended with $($seed.ExitCode)." }

        pnpm run e2e --project=seeded @workerOption
        if ($LASTEXITCODE -ne 0) { throw 'The end-to-end tests of the seeded database failed.' }

        # A second list changes the active one for everybody, so these tests share nothing with the others. Vite runs once for
        # each project folder, so the first ones stop here.
        Stop-Started
        docker exec $container createdb --host 127.0.0.1 --username postgres veritier_screening
        if ($LASTEXITCODE -ne 0) { throw 'The database of the second list was not created.' }
        Start-App 'screening' 'veritier_screening' | Out-Null
        pnpm run e2e --project=screening @workerOption
        if ($LASTEXITCODE -ne 0) { throw 'The end-to-end tests of the second list failed.' }

        Stop-Started
        docker exec $container createdb --host 127.0.0.1 --username postgres veritier_retention
        if ($LASTEXITCODE -ne 0) { throw 'The database of the retention was not created.' }
        $settings = Start-App 'retention' 'veritier_retention'
        Add-Files $settings.ConnectionStrings__veritier 'PastFiles'
        pnpm run e2e --project=retention @workerOption
        if ($LASTEXITCODE -ne 0) { throw 'The end-to-end tests of the retention failed.' }

        # A server that the tests stop and start.
        Stop-Started
        $databasePort = Start-Postgres $outageContainer
        $settings = Start-App 'outage' 'veritier'
        Add-Files $settings.ConnectionStrings__veritier 'PastFiles'
        $env:E2E_DATABASE_CONTAINER = $outageContainer
        pnpm run e2e --project=outage @workerOption
        if ($LASTEXITCODE -ne 0) { throw 'The end-to-end tests of an outage failed.' }
    }
    finally { Pop-Location }
    $passed = $true
}
finally {
    $env:E2E_BASE_URL = $null
    $env:E2E_API_URL = $null
    $env:VERITIER_E2E_DATABASE = $null
    $env:E2E_DATABASE_CONTAINER = $null
    Stop-Started
    docker rm --force --volumes $container $outageContainer 2>$null | Out-Null
    if (-not $passed) {
        Get-ChildItem $logs | ForEach-Object { Write-Host "--- $($_.Name)"; Get-Content $_ -Tail 40 | Write-Host }
    }
    Remove-Item -Recurse -Force $logs
}
