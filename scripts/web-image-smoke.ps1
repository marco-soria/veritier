#!/usr/bin/env pwsh
# Checks the web image on its own: headers, routing, version, runtime config, log content, refused settings, and sign-in
# in a browser against a mocked Entra (no request leaves the machine). Runs the same way on Windows and in CI, and always
# removes its containers. First run on a machine: see scripts/e2e.ps1.
[CmdletBinding()]
param(
    # The commit baked into the image; "dev" for local builds.
    [ValidatePattern('^([0-9a-f]{40}|dev)$')]
    [string] $Sha = 'dev'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$web = Join-Path (Split-Path -Parent $PSScriptRoot) 'src/frontend/veritier-web'
$image = 'veritier-web:smoke'
$container = "veritier-web-smoke-$([guid]::NewGuid().ToString('N'))"
$settings = [ordered]@{
    ENTRA_CLIENT_ID    = '00000000-0000-4000-8000-0000000000b1'
    ENTRA_AUTHORITY    = 'https://example.ciamlogin.com/00000000-0000-4000-8000-0000000000e1'
    ENTRA_API_SCOPE    = 'api://00000000-0000-4000-8000-0000000000a1/access_as_user'
    TRUSTED_PROXY_CIDR = ''
}
$failures = [System.Collections.Generic.List[string]]::new()

function Check([string] $name, [bool] $passed, [string] $detail = '') {
    if ($passed) { Write-Host "PASS $name" } else { Write-Host "FAIL $name $detail"; $failures.Add($name) }
}

function Get-Url([string] $path, [string] $userAgent = 'veritier-smoke') {
    Invoke-WebRequest -Uri "$base$path" -UserAgent $userAgent -SkipHttpErrorCheck -TimeoutSec 20
}

function Get-Header($response, [string] $name) {
    $response.Headers.ContainsKey($name) ? ($response.Headers[$name] -join ', ') : $null
}

function Get-Logs { (docker logs $container 2>&1 | Out-String).Trim() }

# The base digests are multi-platform indexes, so the platform must be requested.
docker build --platform linux/amd64 --build-arg "VERITIER_SHA=$Sha" --tag $image $web
if ($LASTEXITCODE -ne 0) { throw 'The image did not build.' }

try {
    docker build --quiet --platform linux/amd64 --build-arg VERITIER_SHA=ABC123 $web *> $null
    Check 'A malformed VERITIER_SHA fails the build' ($LASTEXITCODE -ne 0)
    $revision = docker image inspect --format '{{ index .Config.Labels "org.opencontainers.image.revision" }}' $image
    Check 'The revision label is the commit' ($revision -ceq $Sha) $revision
    $platform = docker image inspect --format '{{ .Os }}/{{ .Architecture }}' $image
    Check 'The image is linux/amd64' ($platform -ceq 'linux/amd64') $platform

    # Each case changes one setting. The marker must not come back in the output.
    $marker = 'synthetic-marker'
    $bad = @(
        foreach ($name in 'ENTRA_CLIENT_ID', 'ENTRA_AUTHORITY', 'ENTRA_API_SCOPE') {
            @{ Name = $name; Value = ''; Hidden = $null }
            @{ Name = $name; Value = $marker; Hidden = $marker }
            @{ Name = $name; Value = "$marker`n$($settings[$name])"; Hidden = $marker }
        }
        @{ Name = 'TRUSTED_PROXY_CIDR'; Value = $marker; Hidden = $marker }
        @{ Name = 'TRUSTED_PROXY_CIDR'; Value = '999.1.1.1/24'; Hidden = '999.1.1.1' }
        @{ Name = 'TRUSTED_PROXY_CIDR'; Value = '0.0.0.0/0'; Hidden = '0.0.0.0' }
    )
    $refused = $bad | ForEach-Object -ThrottleLimit 6 -Parallel {
        $case = $_
        $original = $using:settings
        $name = "$($using:container)-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
        $arguments = foreach ($key in $original.Keys) {
            '--env'; "$key=$($key -eq $case.Name ? $case.Value : $original[$key])"
        }
        try {
            # Detached, so a container that wrongly starts fails the check instead of hanging the script.
            docker run --detach --name $name @arguments $using:image | Out-Null
            $exit = ''
            foreach ($attempt in 1..100) {
                $state = docker inspect --format '{{ .State.Status }} {{ .State.ExitCode }}' $name
                if ($state -like 'exited *') { $exit = $state.Split(' ')[1]; break }
                Start-Sleep -Milliseconds 100
            }
            @{ Case = $case; Exit = $exit; Output = (docker logs $name 2>&1 | Out-String) }
        }
        finally {
            docker rm --force $name 2>$null | Out-Null
        }
    }
    Check 'Every refused setting was tried' (@($refused).Count -eq $bad.Count)
    foreach ($result in $refused) {
        $case = $result.Case
        $shown = $case.Hidden -and $result.Output.Contains($case.Hidden)
        Check "$($case.Name)='$($case.Value -replace "`n", '\n')' stops the start and names only the variable" (
            $result.Exit -and $result.Exit -ne '0' -and $result.Output.Contains($case.Name) -and -not $shown) (
            "(exit '$($result.Exit)')")
    }

    $arguments = foreach ($key in $settings.Keys) { '--env'; "$key=$($settings[$key])" }
    docker run --detach --name $container --publish '127.0.0.1::8080' @arguments $image | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The container did not start.' }
    $base = "http://localhost:$(((docker port $container 8080) | Select-Object -First 1).Split(':')[-1])"
    foreach ($attempt in 1..50) {
        try { $index = Get-Url '/'; break } catch { Start-Sleep -Milliseconds 200 }
    }

    Check 'Runs as a non-root user' ((docker exec $container id -u) -ne '0')
    Check 'GET / serves the SPA' ($index.StatusCode -eq 200 -and $index.Content.Contains('<div id="root">'))
    $asset = [regex]::Match($index.Content, '/assets/[^"]+\.js').Value

    $policy = "default-src 'self'; connect-src 'self' https://*.ciamlogin.com; " +
        "frame-src 'self' https://*.ciamlogin.com; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors "
    # Path, status, Cache-Control. The bridge page differs in two headers (ADR-0007).
    $pages = @(
        @('/', 200, 'no-cache'),
        @('/privacy', 200, 'no-cache'),
        @($asset, 200, 'public, max-age=31536000, immutable'),
        @('/assets/missing.js', 404, 'no-cache'),
        @('/missing.png', 404, 'no-cache'),
        @('/dev/token', 404, 'no-cache'),
        @('/theme.js', 200, 'no-cache'),
        @('/version.json', 200, 'no-store'),
        @('/runtime-config.json', 200, 'no-store'),
        @('/redirect.html', 200, 'no-store'),
        # No api is running here. An extension in the path must not turn it into a missing file.
        @('/api/v1/anything.json', 502, $null)
    )
    foreach ($page in $pages) {
        $path, $status, $cache = $page
        $bridge = $path -eq '/redirect.html'
        $expected = [ordered]@{
            'Content-Security-Policy'    = $policy + ($bridge ? "'self'" : "'none'")
            'Cross-Origin-Opener-Policy' = $bridge ? $null : 'same-origin'
            'Strict-Transport-Security'  = 'max-age=31536000; includeSubDomains'
            'X-Content-Type-Options'     = 'nosniff'
            'Referrer-Policy'            = 'strict-origin-when-cross-origin'
            'Permissions-Policy'         = 'camera=(), microphone=(), geolocation=()'
            'Cache-Control'              = $cache
        }
        $response = Get-Url $path
        $wrong = @(if ($response.StatusCode -ne $status) { "status $($response.StatusCode)" }) +
            @($expected.Keys | Where-Object { (Get-Header $response $_) -cne $expected[$_] })
        Check "$path is $status with the right headers" ($wrong.Count -eq 0) "($($wrong -join '; '))"
    }

    # Browsers and phones ask for these two by name.
    foreach ($icon in @(@('/favicon.ico', 'image/x-icon'), @('/apple-touch-icon.png', 'image/png'))) {
        $response = Get-Url $icon[0]
        $type = Get-Header $response 'Content-Type'
        Check "$($icon[0]) is served as $($icon[1])" ($response.StatusCode -eq 200 -and $type -ceq $icon[1]) "($($response.StatusCode), $type)"
    }

    Check 'A client-side route serves the SPA' ((Get-Url '/privacy').Content -ceq $index.Content)
    Check '/version.json is exact' ((Get-Url '/version.json').Content.Trim() -ceq "{`"sha`":`"$Sha`"}")
    $config = '{"auth":{"mode":"entra","clientId":"' + $settings.ENTRA_CLIENT_ID + '","authority":"' +
        $settings.ENTRA_AUTHORITY + '","apiScope":"' + $settings.ENTRA_API_SCOPE + '"}}'
    Check '/runtime-config.json is exact' ((Get-Url '/runtime-config.json').Content.Trim() -ceq $config)

    # In the path, the query string and the user agent, on a served page and on a failed api call.
    $name = 'Synthia-Testperson'
    foreach ($path in "/$name", "/api/v1/$name") { Get-Url "${path}?name=$name" $name | Out-Null }

    $env:E2E_BASE_URL = $base
    Push-Location $web
    try { pnpm run e2e --project=image } finally { Pop-Location; $env:E2E_BASE_URL = $null }
    Check 'Browser checks against a mocked Entra' ($LASTEXITCODE -eq 0)

    $output = Get-Logs
    $entries = @($output -split "`r?`n" | ForEach-Object { try { $_ | ConvertFrom-Json } catch { $null } })
    Check 'Every log line is an access entry with five fields' (
        -not ($entries | Where-Object { -not $_ -or ($_.PSObject.Properties.Name -join ',') -cne 'time,method,status,upstreamStatus,requestTime' }))
    Check 'The logs have the 502 of the api call' ([bool]($entries | Where-Object { $_ -and $_.status -eq 502 }))
    Check 'The logs have no synthetic name' ($output -notmatch 'Synthia|Testperson')
    $gateway = docker inspect --format '{{ range .NetworkSettings.Networks }}{{ .Gateway }}{{ end }}' $container
    Check 'The logs have no client address' (-not $output.Contains($gateway) -and $output -notmatch '\d+\.\d+\.\d+\.\d+')
}
finally {
    docker rm --force $container 2>$null | Out-Null
}

if ($failures.Count -gt 0) { throw "$($failures.Count) check(s) failed: $($failures -join '; ')" }
Write-Host 'The web image passed every check.'
