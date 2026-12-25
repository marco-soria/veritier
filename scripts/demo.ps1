#!/usr/bin/env pwsh
# The demo environment for the videos and the pictures of the README: a throwaway PostgreSQL container, the api in Development and the
# Vite server, with the same story every time (tests/VeriTier.Api.IntegrationTests/DemoStory.cs). Enter ends it and removes everything.
# A window that is closed cannot clean up, so the next start removes what that run recorded, and nothing else.
# First run on a machine: `pnpm install` in src/frontend/veritier-web, and for the pictures also `pnpm exec playwright install chromium`.
[CmdletBinding()]
param(
    # Takes the pictures of the README, in docs/images, and ends.
    [switch] $Screenshots
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$web = Join-Path $root 'src/frontend/veritier-web'
$apiProject = Join-Path $root 'src/backend/VeriTier.Api'
$tests = Join-Path $root 'tests/VeriTier.Api.IntegrationTests'
$webPort = 5173
# A fixed name, so the two commands for the outage are always the same.
$container = 'veritier-demo'
$label = 'dev.marcosoria.veritier=demo'
$logs = Join-Path ([System.IO.Path]::GetTempPath()) 'veritier-demo'
$processes = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
. (Join-Path $PSScriptRoot 'app-environment.ps1')
$record = Join-Path (git -C $root rev-parse --absolute-git-dir) 'veritier-demo.txt'

# The id alone is not enough: the system gives it to another process later.
function Get-Recorded([string] $kind) {
    if (-not (Test-Path $record)) { return }
    foreach ($line in Get-Content $record) {
        $name, $id, $ticks = $line -split ' '
        if ($name -ne $kind) { continue }
        $process = Get-Process -Id $id -ErrorAction Ignore
        if ($process -and $process.StartTime.ToUniversalTime().Ticks -eq [long] $ticks) { $process }
    }
}

function Get-PortOwner {
    $listeners = [System.Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
    if ($listeners.Port -notcontains $webPort) { return }
    $id = $IsWindows ? (Get-NetTCPConnection -State Listen -LocalPort $webPort -ErrorAction Ignore | Select-Object -First 1).OwningProcess : 0
    @{ Id = $id; Name = $id ? (Get-Process -Id $id).ProcessName : 'a process that this system does not name' }
}

# Everything is looked at before anything changes.
$running = @(Get-Recorded 'script')
if ($running) { throw "The demo already runs, in process $($running[0].Id). Press Enter in its window. Nothing was changed." }
$leftProcesses = @(Get-Recorded 'process')
$leftContainers = @(docker ps --all --quiet --filter "label=$label")
if ($LASTEXITCODE -ne 0) { throw 'Docker does not answer. Nothing was changed.' }
$owner = Get-PortOwner
if ($owner -and $owner.Id -notin @($leftProcesses | ForEach-Object Id)) {
    throw "Port $webPort is in use by $($owner.Name) (process $($owner.Id)). Stop it and start again. Nothing was changed."
}

foreach ($process in $leftProcesses) {
    Write-Host "Left by an earlier run, stopped: $($process.ProcessName) (process $($process.Id))"
    $process.Kill($true)
    $process.WaitForExit(10000) | Out-Null
}
foreach ($id in $leftContainers) {
    docker rm --force --volumes $id | Out-Null
    Write-Host "Left by an earlier run, removed: container $id"
}
if (Test-Path $record) {
    # The record exists, so the logs are of that run.
    if (Test-Path $logs) { Remove-Item -Recurse -Force $logs }
    Remove-Item $record
}

$clock = [System.Diagnostics.Stopwatch]::StartNew()
$passed = $false
$self = Get-Process -Id $PID
Set-Content $record "script $PID $($self.StartTime.ToUniversalTime().Ticks)"
try {
    New-Item -ItemType Directory -Path $logs | Out-Null
    Write-Host 'Building…'
    # It builds the api too.
    $output = dotnet build $tests --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { $output | Write-Host; throw 'The build failed.' }

    Write-Host 'Writing the story…'
    $databasePort = Start-Postgres $container @('--label', $label)
    # The test migrates the database, so the api starts on one that is ready.
    # The log gets each line while the test runs, so it also has the reason of a story that fails.
    Add-Files "Host=127.0.0.1;Port=$databasePort;Database=veritier;Username=postgres" 'DemoFiles' -NoBuild 2>&1 |
        ForEach-Object { Add-Content (Join-Path $logs 'story.log') $_ }

    Write-Host 'Starting the api and the web app…'
    Start-App 'demo' 'veritier' $webPort | Out-Null

    if ($Screenshots) {
        Push-Location $web
        try {
            pnpm run e2e --project=readme
            if ($LASTEXITCODE -ne 0) { throw 'The pictures were not taken.' }
        }
        finally { Pop-Location }
    }
    else {
        Write-Host @"

VeriTier is ready after $([math]::Round($clock.Elapsed.TotalSeconds)) seconds: http://localhost:$webPort

200 customer files: 167 submitted, 20 drafts, 12 approved, 1 closed. 21 are due in "Retention".
12 approved files wait to be compared with list version 2.

To stop the database and to start it again, in another window:
  docker exec --user postgres $container pg_ctl stop
  docker exec --user postgres $container pg_ctl start --log /dev/null

"@
        $passed = $true
        Read-Host 'Press Enter to end the demo and remove its data' | Out-Null
    }
    $passed = $true
}
finally {
    $env:E2E_BASE_URL = $null
    $env:E2E_API_URL = $null
    $env:VERITIER_E2E_DATABASE = $null
    Stop-Started
    docker rm --force --volumes $container 2>$null | Out-Null
    if (-not $passed) {
        Get-ChildItem $logs -ErrorAction Ignore | ForEach-Object { Write-Host "--- $($_.Name)"; Get-Content $_ -Tail 40 | Write-Host }
    }
    Remove-Item -Recurse -Force $logs, $record -ErrorAction Ignore
}
Write-Host 'The demo ended, and nothing of it is left.'
