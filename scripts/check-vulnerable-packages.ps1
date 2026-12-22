#!/usr/bin/env pwsh
#Requires -Version 7.0
<#
.SYNOPSIS
    Fails on High or Critical NuGet advisories, read from the package metadata. Run after `dotnet restore`.

.DESCRIPTION
    Second guard beside NuGetAudit (NU1903/NU1904 are errors in Directory.Build.props). NuGetAudit reads NuGet's
    vulnerability database, which can lag the per-package metadata that `dotnet list package --vulnerable` reads: on
    2026-12-09 GHSA-jhxf-6qff-p2jg was in the metadata and not in the database, so restore passed.
    - High or Critical: listed, exit 1. Low or Moderate: listed as warnings, exit 0.
    - Advisories in <NuGetAuditSuppress Include="<advisory URL>" /> in Directory.Build.props are skipped (one list).
    - Fails closed: if `dotnet list` exits non-zero (for example the source cannot be reached), prints nothing, prints
      something that is not the expected JSON, or reports problems, exit 1.
    One line per finding, then `RESULT: PASS|FAIL (<n> blocking, <n> warnings, <n> suppressed)`.
    Writes the result to $GITHUB_STEP_SUMMARY when it is set.
    Tests (Pester 5): Invoke-Pester scripts/check-vulnerable-packages.Tests.ps1 (they pass -JsonPath, -Dotnet and
    -BuildProps).
#>
[CmdletBinding()]
param(
    # Read this saved `dotnet list ... --format json` output instead of running dotnet (tests).
    [string] $JsonPath,
    [string] $BuildProps = (Join-Path (Split-Path -Parent $PSScriptRoot) 'Directory.Build.props'),
    [string] $Solution = (Join-Path (Split-Path -Parent $PSScriptRoot) 'VeriTier.slnx'),
    # The dotnet command to run (tests pass a stub script).
    [string] $Dotnet = 'dotnet'
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$lines = [System.Collections.Generic.List[string]]::new()
$blocking = 0; $warnings = 0; $suppressedCount = 0
function Finish([int] $code, [string] $headline) {
    $verdict = if ($code) { 'FAIL' } else { 'PASS' }
    $result = "RESULT: $verdict ($blocking blocking, $warnings warnings, $suppressedCount suppressed)"
    $text = @("### Vulnerable NuGet packages", '', $headline) + $lines + @('', $result)
    $text | ForEach-Object { Write-Host $_ }
    if ($env:GITHUB_STEP_SUMMARY) { $text | Add-Content -Path $env:GITHUB_STEP_SUMMARY }
    exit $code
}

if ($JsonPath) {
    $raw = Get-Content -Raw -Path $JsonPath
} else {
    $raw = (& $Dotnet list $Solution package --vulnerable --include-transitive --format json 2>&1) -join "`n"
    if ($LASTEXITCODE -ne 0) {
        $lines.Add('```'); $lines.Add($raw); $lines.Add('```')
        Finish 1 "FAIL: ``dotnet list package --vulnerable`` failed (exit $LASTEXITCODE); is the NuGet source reachable? Failing closed."
    }
}

if ([string]::IsNullOrWhiteSpace($raw)) {
    Finish 1 'FAIL: `dotnet list package --vulnerable` printed nothing. Failing closed.'
}
try { $report = $raw | ConvertFrom-Json -AsHashtable } catch { $report = $null }
if ($report -isnot [hashtable] -or -not $report.ContainsKey('projects')) {
    Finish 1 'FAIL: the output of `dotnet list package --vulnerable` is not the expected JSON. Failing closed.'
}
# Problems reported by dotnet list (for example an unreachable vulnerability source) also fail closed.
$problems = @(@($report['problems']) + @($report['projects'] | ForEach-Object { $_['problems'] }) | Where-Object { $_ })
if ($problems) {
    $problems | ForEach-Object { $lines.Add("- $($_['level']): $($_['text'])") }
    Finish 1 'FAIL: `dotnet list package --vulnerable` reported problems. Failing closed.'
}

$suppressed = @(([xml](Get-Content -Raw -Path $BuildProps)).SelectNodes('//NuGetAuditSuppress') | ForEach-Object { $_.Include })

$found = foreach ($project in $report['projects']) {
    foreach ($framework in @($project['frameworks'] | Where-Object { $_ })) {
        foreach ($package in @($framework['topLevelPackages']) + @($framework['transitivePackages']) | Where-Object { $_ }) {
            foreach ($vulnerability in @($package['vulnerabilities'] | Where-Object { $_ })) {
                [pscustomobject]@{
                    Project  = [IO.Path]::GetFileNameWithoutExtension($project['path'])
                    Package  = "$($package['id']) $($package['resolvedVersion'])"
                    Severity = $vulnerability['severity']
                    Url      = $vulnerability['advisoryurl']
                }
            }
        }
    }
}
foreach ($item in $found) {
    $entry = "$($item.Package) ($($item.Severity), $($item.Url)) in $($item.Project)"
    if ($suppressed -contains $item.Url) { $lines.Add("- suppressed (NuGetAuditSuppress): $entry"); $suppressedCount++ }
    elseif ($item.Severity -in 'High', 'Critical') { $lines.Add("- ERROR: $entry"); $blocking++ }
    else { $lines.Add("- warning: $entry"); $warnings++ }
}

if ($blocking) { Finish 1 "FAIL: $blocking High or Critical advisory finding(s). Update the package or pin a fixed version in Directory.Packages.props." }
Finish 0 'PASS: no High or Critical advisories.'
