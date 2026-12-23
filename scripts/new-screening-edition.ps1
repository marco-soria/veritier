#!/usr/bin/env pwsh
# Writes an edition of the synthetic screening list. Every name is invented: random syllables, never a real list or
# person. The same edition name, date and seed always give the same file. A published edition never changes, so this
# refuses to replace a file: a correction is a new edition.
[CmdletBinding()]
param(
    [ValidatePattern('^\d{4}-\d{2}$')]
    [string] $Edition = '2026-12',
    [ValidatePattern('^\d{4}-\d{2}-\d{2}$')]
    [string] $Date = '2026-12-01',
    [int] $Seed = 202612,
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

$entries = @(1..80 | ForEach-Object { New-Entry 'Pep' ('PEP-{0:0000}' -f $_) }) + @(1..160 | ForEach-Object { New-Entry 'Sanctions' ('SAN-{0:0000}' -f $_) })
$text = "{`n  `"edition`": `"$Edition`",`n  `"date`": `"$Date`",`n  `"entries`": [`n    $($entries -join ",`n    ")`n  ]`n}`n"
[System.IO.File]::WriteAllText($path, $text, [System.Text.UTF8Encoding]::new($false))
Write-Host "$path $((Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant())"
