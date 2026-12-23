#!/usr/bin/env pwsh
# Starts the published Compose file with a local PostgreSQL (compose.local.yml) and checks it from outside, with the
# platform's database role and memory limits (ADR-0008). Builds the images, or tests the ones it is given: images.yml
# passes the exact images it then publishes. Runs the same way on Windows and in CI. Synthetic values only.
# Always removes its containers and network; the stack has no volumes.
[CmdletBinding()]
param(
    # Local images to test instead of building: both or neither.
    [string] $ApiImage,
    [string] $WebImage,
    # The commit baked into the images; "dev" for local builds.
    [ValidatePattern('^([0-9a-f]{40}|dev)$')]
    [string] $Sha = 'dev',
    # Test the images of an earlier run.
    [switch] $SkipBuild
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ([bool]$ApiImage -ne [bool]$WebImage) { throw 'Pass both -ApiImage and -WebImage, or neither.' }

$root = Split-Path -Parent $PSScriptRoot
$directory = Join-Path $root 'deploy/compose'
$project = 'veritier-smoke'
$override = Join-Path ([System.IO.Path]::GetTempPath()) "veritier-smoke-$([guid]::NewGuid().ToString('N')).yml"
$failures = [System.Collections.Generic.List[string]]::new()
$syntheticName = 'Synthia-Testperson'

function Check([string] $name, [bool] $passed, [string] $detail = '') {
    if ($passed) { Write-Host "PASS $name" } else { Write-Host "FAIL $name $detail"; $failures.Add($name) }
}

function Invoke-Compose {
    # The example file as env file, so a developer's own .env plays no part.
    docker compose --progress quiet --project-name $project --env-file (Join-Path $directory '.env.example') `
        -f (Join-Path $directory 'docker-compose.yaml') -f (Join-Path $directory 'compose.local.yml') -f $override @args
    if ($LASTEXITCODE -ne 0) { throw "docker compose $($args[0]) failed with exit code $LASTEXITCODE." }
}

function Get-Url([string] $path, [string] $forwardedFor, [hashtable] $options = @{}) {
    $headers = $forwardedFor ? @{ 'X-Forwarded-For' = $forwardedFor } : @{}
    Invoke-WebRequest -Uri "$base$path" -Headers $headers -SkipHttpErrorCheck -TimeoutSec 20 @options
}

function Get-Header($response, [string] $name) {
    $response.Headers.ContainsKey($name) ? ($response.Headers[$name] -join ', ') : ''
}

# Compose's own name for the only container of a service; asking Compose each time is slow.
function Get-Container([string] $service) { "$project-$service-1" }

function Get-State([string] $service, [string] $format) { docker inspect --format $format (Get-Container $service) }

function Get-LogLines([string] $service) {
    docker logs (Get-Container $service) 2>&1 | ForEach-Object { "$_" } | Where-Object { $_ }
}

function ConvertFrom-LogLine([string] $line) { try { $line | ConvertFrom-Json } catch { $null } }

function Get-Errors([string[]] $lines) {
    @($lines | Where-Object { (ConvertFrom-LogLine $_)?.PSObject.Properties['LogLevel']?.Value -in 'Error', 'Critical' })
}

function Wait-Healthy([string] $what) {
    $deadline = (Get-Date).AddSeconds(60)
    while ($true) {
        try { if ((Get-Url '/health').StatusCode -eq 200) { Write-Host "PASS /health is 200 through web: $what"; return } } catch { }
        if ((Get-State 'api' '{{ .RestartCount }}') -ne '0') { throw "The api stopped and was restarted: $what." }
        if ((Get-Date) -gt $deadline) { throw "/health was not 200 within 60 seconds: $what." }
        Start-Sleep -Milliseconds 300
    }
}

# New api and web containers, so the rate limit counters start at zero. PostgreSQL keeps running.
function Start-Round([string] $name, [string] $trustedProxy, [int] $anonymousPerMinute) {
    Write-Host "--- $name"
    $env:TRUSTED_PROXY_CIDR = $trustedProxy
    # 0 keeps the production limit.
    $anonymousPerMinute -eq 0 ? 'services: {}' : @"
services:
  api:
    environment:
      RateLimiting__AnonymousPerMinute: "$anonymousPerMinute"
"@ | Set-Content $override
    Invoke-Compose up --detach --wait postgres
    Invoke-Compose up --detach --force-recreate --no-deps api web
    Wait-Healthy $name
}

# Before the containers are replaced: their logs and state go with them.
function Complete-Round {
    foreach ($service in 'api', 'web') {
        $state = Get-State $service '{{ .RestartCount }} {{ .State.OOMKilled }} {{ .State.Running }}'
        Check "$service was not restarted or killed for memory" ($state -ceq '0 false true') "($state)"
        $lines = @(Get-LogLines $service)
        Check "Every $service log line is JSON" (
            $lines.Count -gt 0 -and -not ($lines | Where-Object { -not (ConvertFrom-LogLine $_) }))
        Check "The $service log has no synthetic name" (-not ($lines -match 'Synthia|Testperson'))
    }
    # Stops here so the logs of the failed round are still there to print.
    if ($failures.Count -gt 0) { throw "$($failures.Count) check(s) failed: $($failures -join '; ')" }
}

function Get-FreePort {
    $listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    try { $listener.LocalEndpoint.Port } finally { $listener.Stop() }
}

$build = -not $ApiImage -and -not $SkipBuild
if (-not $ApiImage) { $ApiImage = 'veritier-api:smoke'; $WebImage = 'veritier-web:compose-smoke' }
if ($build) {
    $failed = 'api', 'web' | ForEach-Object -Parallel {
        if ($_ -eq 'api') {
            dotnet publish (Join-Path $using:root 'src/backend/VeriTier.Api') -c Release -t:PublishContainer --nologo `
                -p:ContainerImageTags=smoke "-p:VeriTierSha=$using:Sha" | Out-Host
        }
        else {
            docker build --quiet --platform linux/amd64 --provenance=false --build-arg "VERITIER_SHA=$using:Sha" `
                --tag $using:WebImage (Join-Path $using:root 'src/frontend/veritier-web') | Out-Host
        }
        if ($LASTEXITCODE -ne 0) { $_ }
    }
    if ($failed) { throw "These images did not build: $($failed -join ', ')." }
}

$port = Get-FreePort
# Not localhost: it tries IPv6 first, and the port is published on IPv4 only.
$base = "http://127.0.0.1:$port"
$password = [guid]::NewGuid().ToString('N')
$tenant = '00000000-0000-4000-8000-0000000000e1'
$apiClient = '00000000-0000-4000-8000-0000000000a1'
$webClient = '00000000-0000-4000-8000-0000000000b1'
$variables = @{
    API_IMAGE                     = $ApiImage
    WEB_IMAGE                     = $WebImage
    LOCAL_WEB_PORT                = "$port"
    LOCAL_POSTGRES_PASSWORD       = $password
    VERITIER_DB_CONNECTION_STRING = "Host=postgres;Database=veritier;Username=veritier;Password=$password;Timeout=5"
    VERITIER_DOCUMENT_HASH_KEY    = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    ENTRA_TENANT_ID               = $tenant
    ENTRA_TENANT_SUBDOMAIN        = 'example'
    ENTRA_API_CLIENT_ID           = $apiClient
    ENTRA_WEB_CLIENT_ID           = $webClient
    TRUSTED_PROXY_CIDR            = ''
}
$saved = @{}
foreach ($key in $variables.Keys) {
    $saved[$key] = [Environment]::GetEnvironmentVariable($key)
    [Environment]::SetEnvironmentVariable($key, $variables[$key])
}

$passed = $false
try {
    Set-Content $override 'services: {}'
    # What a killed run may have left. Only this project's containers.
    Invoke-Compose down --remove-orphans

    foreach ($image in $ApiImage, $WebImage) {
        $facts = docker image inspect --format `
            '{{ .Os }}/{{ .Architecture }} {{ index .Config.Labels "org.opencontainers.image.revision" }}' $image
        Check "$image is linux/amd64 with revision label $Sha" ($facts -ceq "linux/amd64 $Sha") "($facts)"
    }
    $runtime = ([xml](Get-Content -Raw (Join-Path $root 'Directory.Packages.props'))).SelectSingleNode('//MicrosoftNet10Version').InnerText
    $runtimes = @(docker run --rm --entrypoint dotnet $ApiImage --list-runtimes)
    Check "The api image runs .NET $runtime" ([bool]($runtimes -match "^Microsoft\.AspNetCore\.App $([regex]::Escape($runtime)) ")) "($runtimes)"

    Start-Round 'No trusted proxy, two anonymous requests per minute' '' 2
    $errors = @(Get-Errors (Get-LogLines 'api'))
    Check 'The first start logs at most the known history-table error' (
        $errors.Count -le 1 -and -not ($errors -notmatch '__EFMigrationsHistory')) "($($errors.Count))"
    $owner = docker exec (Get-Container 'postgres') psql --username postgres --dbname veritier --tuples-only --no-align --command `
        "SELECT rolname, rolsuper, rolcreatedb, rolcreaterole FROM pg_class JOIN pg_roles ON pg_roles.oid = relowner WHERE relname = '__EFMigrationsHistory'"
    Check 'The unprivileged role ran the migrations' ($owner -ceq 'veritier|f|f|f') "($owner)"
    $refused = docker exec (Get-Container 'postgres') psql --username veritier --dbname veritier --command 'TRUNCATE audit_entries' 2>&1
    Check 'The audit triggers refuse even the role that owns the table' ("$refused" -match 'audit_entries is append-only') "($refused)"
    $statuses = foreach ($visitor in '203.0.113.1', '203.0.113.2', '203.0.113.3') { (Get-Url '/api/v1/version' $visitor).StatusCode }
    Check 'Forwarded addresses are ignored: all callers share one limit' ("$statuses" -ceq '200 200 429') "($statuses)"
    Complete-Round

    # A published port is reached through the network's gateway, which stands in for the platform's proxy here.
    $gateway = docker network inspect --format '{{ (index .IPAM.Config 0).Gateway }}' "${project}_aspire"
    if (-not $gateway) { $gateway = Get-State 'web' '{{ range .NetworkSettings.Networks }}{{ .Gateway }}{{ end }}' }
    Start-Round 'Trusted proxy, one anonymous request per minute' "$gateway/32" 1
    $statuses = foreach ($visitor in '203.0.113.1', '203.0.113.1', '203.0.113.2', '198.51.100.1, 203.0.113.1') {
        (Get-Url '/api/v1/version' $visitor).StatusCode
    }
    Check 'Each visitor has a limit, and an address added on the left does not make a new one' (
        "$statuses" -ceq '200 429 200 429') "($statuses)"
    Complete-Round

    Start-Round 'Production settings' '' 0
    foreach ($service in 'api', 'web') {
        $users = @(docker top (Get-Container $service) -eo pid,uid | Select-Object -Skip 1 | ForEach-Object { $_.Trim().Split()[-1] })
        Check "$service runs as a non-root user" ($users.Count -gt 0 -and $users -notcontains '0') "($users)"
    }
    # A second process beside the api, as the owner starts it on the server (docs/runbooks/demo-data.md). There is no list yet.
    $user = Get-State 'api' '{{ .Config.User }}'
    Check 'docker exec runs in the api container as its non-root user' ($user -and $user -notin '0', 'root') "($user)"
    $answer = "$(docker exec (Get-Container 'api') dotnet VeriTier.Api.dll seed --dry-run 2>&1)"
    Check 'seed --dry-run without a list refuses with exit code 1' (
        $LASTEXITCODE -eq 1 -and $answer.StartsWith('Refused: no screening list is published.')) "($LASTEXITCODE $answer)"
    $answer = "$(docker exec (Get-Container 'api') dotnet VeriTier.Api.dll open-cases --dry-run 2>&1)"
    Check 'open-cases --dry-run finds nothing to open with exit code 0' (
        $LASTEXITCODE -eq 0 -and $answer -match 'Checked: 0 .*Result: ready') "($LASTEXITCODE $answer)"
    $answer = "$(docker exec (Get-Container 'api') dotnet VeriTier.Api.dll synthetic 2>&1)"
    Check 'An unknown command shows the usage with exit code 2' (
        $LASTEXITCODE -eq 2 -and $answer.StartsWith('Usage:')) "($LASTEXITCODE $answer)"
    foreach ($path in '/version.json', '/api/v1/version') {
        $response = Get-Url $path
        $content = $response.Content -is [byte[]] ? [Text.Encoding]::UTF8.GetString($response.Content) : $response.Content
        Check "$path is $Sha and no-store" ($response.StatusCode -eq 200 -and $content.Trim() -ceq "{`"sha`":`"$Sha`"}" -and
            (Get-Header $response 'Cache-Control') -match 'no-store') "($($response.StatusCode) $content)"
    }
    $index = Get-Url '/'
    Check '/ serves the SPA with the CSP' ($index.StatusCode -eq 200 -and $index.Content.Contains('<div id="root">') -and
        (Get-Header $index 'Content-Security-Policy') -match "^default-src 'self'; connect-src 'self' https://\*\.ciamlogin\.com;")
    Check '/privacy falls back to the SPA' ((Get-Url '/privacy').Content -ceq $index.Content)
    Check '/dev/token is 404' ((Get-Url '/dev/token').StatusCode -eq 404)
    $config = '{"auth":{"mode":"entra","clientId":"' + $webClient + '","authority":"https://example.ciamlogin.com/' + $tenant +
        '","apiScope":"api://' + $apiClient + '/access_as_user"}}'
    Check '/runtime-config.json has the values given' ((Get-Url '/runtime-config.json').Content.Trim() -ceq $config)

    $me = Get-Url '/api/v1/me'
    Check '/api/v1/me is 401 as ProblemDetails' (
        $me.StatusCode -eq 401 -and (Get-Header $me 'Content-Type') -match '^application/problem\+json') "($($me.StatusCode))"
    # Over the api's 64 KB and under nginx's 128 KB. No anonymous endpoint reads a body, so authentication answers first.
    $large = Get-Url '/api/v1/me' '' @{ Method = 'Post'; Body = 'x' * 100KB; ContentType = 'application/json' }
    Check 'The api, not nginx, answers an oversized body (401 before the 413)' (
        $large.StatusCode -eq 401 -and (Get-Header $large 'Content-Type') -match '^application/problem\+json') "($($large.StatusCode))"
    foreach ($path in "/$syntheticName", "/api/v1/$syntheticName") {
        Get-Url "${path}?name=$syntheticName" $syntheticName @{ UserAgent = $syntheticName } | Out-Null
    }

    # Before the database is stopped: that empties it, and the next start would be a first one again.
    $seen = @(Get-LogLines 'api').Count
    Invoke-Compose restart --no-deps api
    Wait-Healthy 'second start'
    $lines = @(Get-LogLines 'api' | Select-Object -Skip $seen)
    Check 'The second start logs no error' ($lines.Count -gt 0 -and @(Get-Errors $lines).Count -eq 0)

    $started = Get-State 'api' '{{ .State.StartedAt }}'
    Invoke-Compose stop postgres
    $statuses = foreach ($path in '/health', '/alive') { (Get-Url $path).StatusCode }
    Check 'Without PostgreSQL /health is 503 and /alive 200' ("$statuses" -ceq '503 200') "($statuses)"
    Invoke-Compose start postgres
    Wait-Healthy 'PostgreSQL is back'
    Check 'The api recovered without a restart' ((Get-State 'api' '{{ .State.StartedAt }}') -ceq $started)

    foreach ($service in 'api', 'web') {
        $limit = Get-State $service '{{ .HostConfig.Memory }}'
        Check "$service has the platform's memory limit" ($limit -eq @{ api = 512MB; web = 64MB }[$service]) "($limit)"
    }
    docker stats --no-stream --format 'MEMORY {{ .Name }} {{ .MemUsage }}' (Get-Container 'api') (Get-Container 'web')
    Complete-Round
    $passed = $true
}
finally {
    try {
        if (-not $passed) { Invoke-Compose logs --no-color --tail 80 }
    }
    finally {
        try { Invoke-Compose down --remove-orphans }
        finally {
            Remove-Item -Force $override -ErrorAction SilentlyContinue
            foreach ($key in $saved.Keys) { [Environment]::SetEnvironmentVariable($key, $saved[$key]) }
        }
    }
}
Write-Host 'The Compose smoke passed every check.'
