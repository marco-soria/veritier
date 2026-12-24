#!/usr/bin/env pwsh
# Writes an edition of the synthetic screening list. Every name is invented: random syllables, never a real list or
# person. The same edition name, date and seed always give the same file. A published edition never changes, so this
# refuses to replace a file: a correction is a new edition.
#   2026-12:     pwsh scripts/new-screening-edition.ps1
#   2026-12-24:  pwsh scripts/new-screening-edition.ps1 -Edition 2026-12-24 -Date 2026-12-24 -Seed 20261224 -From 2026-12
[CmdletBinding()]
param(
    [ValidatePattern('^\d{4}-\d{2}(-\d{2})?$')]
    [string] $Edition = '2026-12',
    [ValidatePattern('^\d{4}-\d{2}-\d{2}$')]
    [string] $Date = '2026-12-01',
    [int] $Seed = 202612,
    # The earlier edition that this one is made from. Without it every entry is new.
    [string] $From,
    [string] $Directory = (Join-Path $PSScriptRoot '../src/backend/VeriTier.Adapters.ScreeningLists/Editions')
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$path = Join-Path $Directory "$Edition.json"
if (Test-Path $path) { throw "Edition $Edition exists. A correction is a new edition." }

$random = [System.Random]::new($Seed)
$starts = 'zor', 'quil', 'bes', 'vel', 'tos', 'ulv', 'hadr', 'mirv', 'osk', 'gren', 'drav', 'plev', 'sund', 'kelv', 'yst', 'fend', 'brux', 'tarv', 'olm', 'wex'
$middles = 'a', 'e', 'i', 'o', 'u', 'ona', 'eri', 'ila', 'ume', 'ovi'
$ends = 'dran', 'vask', 'mund', 'trel', 'quist', 'vorn', 'stra', 'lund', 'miro', 'shen', 'brek', 'dova', 'rix', 'theen', 'garn', 'plo'
$accents = @{ a = 'á'; e = 'é'; i = 'í'; o = 'ø'; u = 'ü' }
$countries = 'AR', 'BR', 'CL', 'CO', 'EC', 'ES', 'FR', 'IT', 'MX', 'PE', 'PT', 'UY'

function Select-One([string[]] $items) { $items[$random.Next($items.Count)] }
function Test-Chance([int] $percent) { $random.Next(100) -lt $percent }

function New-Word {
    $word = (Select-One $starts) + (Select-One $middles) + (Select-One $ends)
    if (Test-Chance 15) {
        $index = $random.Next(1, $word.Length)
        $letter = [string]$word[$index]
        if ($accents.ContainsKey($letter)) { $word = $word.Remove($index, 1).Insert($index, $accents[$letter]) }
    }
    $word.Substring(0, 1).ToUpperInvariant() + $word.Substring(1)
}

function New-Entry([string] $kind, [string] $reference) {
    $count = 2
    if (Test-Chance 35) { $count = 3 }
    if (Test-Chance 12) { $count = 4 }
    $words = @(1..$count | ForEach-Object { New-Word })
    if (Test-Chance 6) { $words[-1] = "de la $($words[-1])" }
    elseif (Test-Chance 6) { $words[-1] = "$($words[-1])-$(New-Word)" }
    elseif (Test-Chance 4) { $words[-1] = "O'$($words[-1])" }

    $others = [System.Collections.Generic.List[string]]::new()
    if (Test-Chance 30) { $others.Add("$(New-Word) $($words[-1])") }
    if (Test-Chance 12) { $others.Add("$($words[0]) $(New-Word)") }

    $birth = $null
    if (Test-Chance 80) { $birth = [datetime]::new(1940, 1, 1).AddDays($random.Next(22000)).ToString('yyyy-MM-dd', [cultureinfo]::InvariantCulture) }
    $nationalities = @()
    if (Test-Chance 85) { $nationalities = @(Select-One $countries) }
    if ($nationalities.Count -eq 1 -and (Test-Chance 10)) { $nationalities = @(@($nationalities[0], (Select-One $countries)) | Select-Object -Unique) }

    [ordered]@{
        reference = $reference; kind = $kind; name = $words -join ' '; otherNames = @($others)
        dateOfBirth = $birth; nationalities = @($nationalities)
    } | ConvertTo-Json -Compress
}

# What the next edition does with the demo customers (ADR-0021). Nothing that one of them hits is removed.
$hitByDemo = @(
    2, 4, 5, 6, 7, 11, 13, 23, 26, 30, 31, 33, 44, 46, 47, 48, 52, 59, 63, 64, 68, 74, 75, 77, 80 | ForEach-Object { 'PEP-{0:0000}' -f $_ }
    3, 19, 24, 27, 29, 30, 35, 38, 40, 46, 47, 50, 51, 53, 58, 86, 94, 95, 97, 103, 104, 111, 124 | ForEach-Object { 'SAN-{0:0000}' -f $_ }
)

# 6 removed, 6 changed (one planted) and 12 added (one planted).
function Get-NextEntries([string] $path) {
    $all = @((Get-Content -Raw -Encoding utf8 $path | ConvertFrom-Json).entries)
    $free = [System.Collections.Generic.List[string]]::new()
    $all.reference | Where-Object { $_ -notin $hitByDemo } | ForEach-Object { $free.Add($_) }
    $picked = @(1..11 | ForEach-Object { $index = $random.Next($free.Count); $free[$index]; $free.RemoveAt($index) })
    $removed = $picked[0..5]
    $changed = $picked[6..10]

    $kept = foreach ($entry in $all | Where-Object reference -NotIn $removed) {
        switch ([array]::IndexOf($changed, $entry.reference)) {
            0 { $entry.dateOfBirth = '1957-04-18' }
            1 { $entry.dateOfBirth = $null }
            2 { $entry.otherNames = @($entry.otherNames) + "$(New-Word) $(New-Word)" }
            3 { $entry.nationalities = @('EC', 'PT') }
            4 { $entry.name = "$($entry.name) $(New-Word)" }
        }
        # Planted: the demo customer with this name has this nationality, so a weak hit becomes a strong one.
        if ($entry.reference -eq 'SAN-0019') { $entry.nationalities = @('UY') }
        $entry | ConvertTo-Json -Compress
    }
    # Planted: the name of a demo customer who had no hit, with another date of birth.
    $planted = [ordered]@{
        reference = 'PEP-0081'; kind = 'Pep'; name = 'Blorihask Jaskihask'; otherNames = @(); dateOfBirth = '1971-09-14'; nationalities = @()
    } | ConvertTo-Json -Compress
    $added = @($planted) + @(82..84 | ForEach-Object { New-Entry 'Pep' ('PEP-{0:0000}' -f $_) }) `
        + @(161..168 | ForEach-Object { New-Entry 'Sanctions' ('SAN-{0:0000}' -f $_) })
    # By reference, which each line begins with.
    $lines = [string[]]($kept + $added)
    [array]::Sort($lines, [System.StringComparer]::Ordinal)
    $lines
}

$entries = $From ? (Get-NextEntries (Join-Path $Directory "$From.json")) : @(1..80 | ForEach-Object { New-Entry 'Pep' ('PEP-{0:0000}' -f $_) }) + @(1..160 | ForEach-Object { New-Entry 'Sanctions' ('SAN-{0:0000}' -f $_) })
$text = "{`n  `"edition`": `"$Edition`",`n  `"date`": `"$Date`",`n  `"entries`": [`n    $($entries -join ",`n    ")`n  ]`n}`n"
[System.IO.File]::WriteAllText($path, $text, [System.Text.UTF8Encoding]::new($false))
Write-Host "$path $((Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant())"
