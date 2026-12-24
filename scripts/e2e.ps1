#!/usr/bin/env pwsh
# End-to-end tests with development sign-in: a throwaway PostgreSQL container, the api in Development and the Vite server
# on free ports, then Playwright; then the seed command and the tests of the seeded database; then the tests that publish
# a second list, and those of "Retention", each with a database, an api and a Vite server of their own. Runs the same way on Windows and in CI, and always
# stops what it started.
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
$logs = Join-Path ([System.IO.Path]::GetTempPath()) "veritier-e2e-$id"
$processes = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$workerOption = $Workers -gt 0 ? @("--workers=$Workers") : @()

function Get-FreePort {
    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    try { $listener.LocalEndpoint.Port } finally { $listener.Stop() }
}

function Wait-Until([string] $what, [scriptblock] $ready) {
    $deadline = (Get-Date).AddSeconds(60)
    while (-not (& $ready)) {
        if ($processes | Where-Object HasExited) { throw "A process stopped while waiting for $what." }
        if ((Get-Date) -gt $deadline) { throw "Timed out waiting for $what." }
        Start-Sleep -Milliseconds 300
    }
}

function Test-Url([string] $url) {
    try { (Invoke-WebRequest $url -TimeoutSec 5 -SkipHttpErrorCheck).StatusCode -eq 200 } catch { $false }
}

function Start-Logged([string] $name, [string] $file, [string[]] $arguments, [string] $directory, [hashtable] $environment) {
    # An empty value removes a variable, so Entra settings from the caller's shell cannot leak in.
    $clean = @{
        ENTRA_CLIENT_ID = ''; ENTRA_AUTHORITY = ''; ENTRA_API_SCOPE = ''
        Authentication__Schemes__Bearer__Authority = ''; Authentication__Schemes__Bearer__Audience = ''
    }
    $processes.Add((Start-Process $file -ArgumentList $arguments -WorkingDirectory $directory -PassThru `
        -Environment ($clean + $environment) -RedirectStandardOutput (Join-Path $logs "$name.out.log") `
        -RedirectStandardError (Join-Path $logs "$name.err.log")))
}

function Stop-Started {
    foreach ($process in $processes) {
        if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit(10000) | Out-Null }
    }
    $processes.Clear()
}

# An api with its own database, and a Vite server in front of it. The tests that follow get both addresses.
function Start-App([string] $name, [string] $database) {
    $apiUrl = "http://localhost:$(Get-FreePort)"
    $settings = @{
        ASPNETCORE_ENVIRONMENT       = 'Development'
        ASPNETCORE_URLS              = $apiUrl
        ConnectionStrings__veritier  = "Host=127.0.0.1;Port=$databasePort;Database=$database;Username=postgres"
    }
    Start-Logged "$name-api" 'dotnet' @('bin/Debug/net10.0/VeriTier.Api.dll') $apiProject $settings
    Wait-Until "the api of $name" { Test-Url "$apiUrl/health" }

    $webPort = Get-FreePort
    # Node directly: stopping a pnpm process would leave Vite running.
    Start-Logged "$name-web" 'node' @('node_modules/vite/bin/vite.js') $web @{ PORT = "$webPort"; API_URL = $apiUrl }
    $env:E2E_BASE_URL = "http://localhost:$webPort"
    $env:E2E_API_URL = $apiUrl
    Wait-Until "the web app of $name" { Test-Url $env:E2E_BASE_URL }
    $settings
}

$passed = $false
New-Item -ItemType Directory -Path $logs | Out-Null
try {
    dotnet build $apiProject --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'The api did not build.' }

    # The same image as the AppHost. Trust: the server is empty, bound to loopback and gone after the run.
    docker run --detach --rm --name $container --publish '127.0.0.1::5432' --env POSTGRES_HOST_AUTH_METHOD=trust `
        --env POSTGRES_DB=veritier --tmpfs /var/lib/postgresql postgres:18-trixie | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL did not start.' }
    # Over TCP: the image's setup phase answers on the socket only.
    Wait-Until 'PostgreSQL' {
        docker exec $container pg_isready --quiet --host 127.0.0.1 --username postgres --dbname veritier 2>$null
        $LASTEXITCODE -eq 0
    }
    $databasePort = ((docker port $container 5432) | Select-Object -First 1).Split(':')[-1]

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

        # Files that are due. The api has the real clock, so an integration test with its own clock writes them.
        Stop-Started
        docker exec $container createdb --host 127.0.0.1 --username postgres veritier_retention
        if ($LASTEXITCODE -ne 0) { throw 'The database of the retention was not created.' }
        $settings = Start-App 'retention' 'veritier_retention'
        $env:VERITIER_E2E_DATABASE = $settings.ConnectionStrings__veritier
        Push-Location $root
        try {
            dotnet test --project tests/VeriTier.Api.IntegrationTests --explicit only `
                --filter-class VeriTier.Api.IntegrationTests.PastFiles
            if ($LASTEXITCODE -ne 0) { throw 'The files of the past were not written.' }
        }
        finally { Pop-Location }
        pnpm run e2e --project=retention @workerOption
        if ($LASTEXITCODE -ne 0) { throw 'The end-to-end tests of the retention failed.' }
    }
    finally { Pop-Location }
    $passed = $true
}
finally {
    $env:E2E_BASE_URL = $null
    $env:E2E_API_URL = $null
    $env:VERITIER_E2E_DATABASE = $null
    Stop-Started
    docker rm --force --volumes $container 2>$null | Out-Null
    if (-not $passed) {
        Get-ChildItem $logs | ForEach-Object { Write-Host "--- $($_.Name)"; Get-Content $_ -Tail 40 | Write-Host }
    }
    Remove-Item -Recurse -Force $logs
}
