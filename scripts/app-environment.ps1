# What scripts/e2e.ps1 and scripts/demo.ps1 share: a throwaway PostgreSQL container, the api in Development and the Vite server.
# Dot-source it. The caller sets $root, $web, $apiProject, $logs and $processes, and stops what was started.

# A file that gets a line for each process. Only scripts/demo.ps1 sets it.
$record = $null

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
    $process = Start-Process $file -ArgumentList $arguments -WorkingDirectory $directory -PassThru `
        -Environment ($clean + $environment) -RedirectStandardOutput (Join-Path $logs "$name.out.log") `
        -RedirectStandardError (Join-Path $logs "$name.err.log")
    $processes.Add($process)
    if ($record) { Add-Content $record "process $($process.Id) $($process.StartTime.ToUniversalTime().Ticks)" }
}

function Stop-Started {
    foreach ($process in $processes) {
        if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit(10000) | Out-Null }
    }
    $processes.Clear()
}

# An api with its own database, and a Vite server in front of it. The tests that follow get both addresses.
function Start-App([string] $name, [string] $database, [int] $webPort = 0) {
    $apiUrl = "http://localhost:$(Get-FreePort)"
    $settings = @{
        ASPNETCORE_ENVIRONMENT       = 'Development'
        ASPNETCORE_URLS              = $apiUrl
        ConnectionStrings__veritier  = "Host=127.0.0.1;Port=$databasePort;Database=$database;Username=postgres"
    }
    Start-Logged "$name-api" 'dotnet' @('bin/Debug/net10.0/VeriTier.Api.dll') $apiProject $settings
    Wait-Until "the api of $name" { Test-Url "$apiUrl/health" }

    if ($webPort -eq 0) { $webPort = Get-FreePort }
    # Node directly: stopping a pnpm process would leave Vite running.
    Start-Logged "$name-web" 'node' @('node_modules/vite/bin/vite.js') $web @{ PORT = "$webPort"; API_URL = $apiUrl }
    $env:E2E_BASE_URL = "http://localhost:$webPort"
    $env:E2E_API_URL = $apiUrl
    Wait-Until "the web app of $name" { Test-Url $env:E2E_BASE_URL }
    $settings
}

# Trust: the server is empty, bound to loopback and gone after the run. It runs beside the process that keeps the container alive, so a test
# can stop it and the container stays, with the data, the port and the network interface. Returns the port.
function Start-Postgres([string] $name, [string[]] $options = @()) {
    docker run @options --detach --rm --init --name $name --publish '127.0.0.1::5432' --env POSTGRES_HOST_AUTH_METHOD=trust `
        --env POSTGRES_DB=veritier --tmpfs /var/lib/postgresql postgres:18-trixie sleep infinity | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The container of PostgreSQL did not start.' }
    docker exec --detach $name docker-entrypoint.sh postgres
    if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL did not start.' }
    # Over TCP: the image's setup phase answers on the socket only.
    Wait-Until 'PostgreSQL' {
        docker exec $name pg_isready --quiet --host 127.0.0.1 --username postgres --dbname veritier 2>$null
        $LASTEXITCODE -eq 0
    }
    ((docker port $name 5432) | Select-Object -First 1).Split(':')[-1]
}

# The api has the real clock, so an explicit integration test with its own clock writes files of the past.
function Add-Files([string] $connection, [string] $writer, [switch] $NoBuild) {
    $build = $NoBuild ? @('--no-build') : @()
    $env:VERITIER_E2E_DATABASE = $connection
    Push-Location $root
    try {
        dotnet test --project tests/VeriTier.Api.IntegrationTests @build --explicit only `
            --filter-class "VeriTier.Api.IntegrationTests.$writer"
        if ($LASTEXITCODE -ne 0) { throw 'The files of the past were not written.' }
    }
    finally { Pop-Location }
}
