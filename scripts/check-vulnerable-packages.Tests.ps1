#Requires -Version 7.0
#Requires -Modules @{ ModuleName = 'Pester'; ModuleVersion = '5.0.0' }
<#
.SYNOPSIS
    Pester 5 tests for check-vulnerable-packages.ps1:
    Invoke-Pester scripts/check-vulnerable-packages.Tests.ps1
    Fixtures are sample `dotnet list package --vulnerable --include-transitive --format json` outputs, or a stub in
    place of dotnet; nothing calls dotnet or NuGet.
#>

BeforeAll {
    $script:guard = Join-Path $PSScriptRoot 'check-vulnerable-packages.ps1'
    $script:high = 'https://github.com/advisories/GHSA-high-0000-0001'
    $script:other = 'https://github.com/advisories/GHSA-high-0000-0002'

    $script:noSuppress = Join-Path $TestDrive 'Empty.Build.props'
    Set-Content -Path $noSuppress -Value '<Project><PropertyGroup><NuGetAudit>true</NuGetAudit></PropertyGroup></Project>'
    $script:suppressHigh = Join-Path $TestDrive 'Suppress.Build.props'
    Set-Content -Path $suppressHigh -Value "<Project><ItemGroup><NuGetAuditSuppress Include=`"$high`" /></ItemGroup></Project>"

    # One project, net10.0; each finding is @(<topLevel|transitive>, <id>, <severity>, <advisory url>).
    function New-Report([object[]] $findings) {
        $framework = [ordered]@{ framework = 'net10.0' }
        foreach ($finding in $findings) {
            $key = if ($finding[0] -eq 'topLevel') { 'topLevelPackages' } else { 'transitivePackages' }
            if (-not $framework.Contains($key)) { $framework[$key] = @() }
            $framework[$key] += [ordered]@{
                id = $finding[1]; resolvedVersion = '1.2.3'
                vulnerabilities = @([ordered]@{ severity = $finding[2]; advisoryurl = $finding[3] })
            }
        }
        $project = [ordered]@{ path = '/repo/src/App/App.csproj' }
        if ($findings) { $project.frameworks = @($framework) }
        [ordered]@{ version = 1; parameters = '--vulnerable --include-transitive'; projects = @($project) } |
            ConvertTo-Json -Depth 10
    }

    # Runs the guard in a child pwsh (it calls exit) and returns its exit code and output.
    function Invoke-Guard {
        param([string] $Json, [string] $DotnetStub, [string] $BuildProps = $noSuppress)
        $arguments = @('-NoProfile', '-File', $guard, '-BuildProps', $BuildProps)
        if ($PSBoundParameters.ContainsKey('Json')) {
            $path = Join-Path $TestDrive "$([guid]::NewGuid().ToString('N')).json"
            Set-Content -Path $path -Value $Json
            $arguments += @('-JsonPath', $path)
        } else {
            $stub = Join-Path $TestDrive "$([guid]::NewGuid().ToString('N')).ps1"
            Set-Content -Path $stub -Value $DotnetStub
            $arguments += @('-Dotnet', $stub, '-Solution', 'Fake.slnx')
        }
        $env:GITHUB_STEP_SUMMARY = $null
        $output = (& pwsh @arguments 2>&1) -join "`n"
        [pscustomobject]@{ Code = $LASTEXITCODE; Output = $output }
    }
}

Describe 'check-vulnerable-packages.ps1' {
    It 'passes when no project has vulnerable packages' {
        $r = Invoke-Guard -Json (New-Report @())
        $r.Code | Should -Be 0
        $r.Output | Should -Match ([regex]::Escape('RESULT: PASS (0 blocking, 0 warnings, 0 suppressed)'))
    }

    It 'fails on one High advisory and prints package, version, severity and advisory' {
        $r = Invoke-Guard -Json (New-Report @(, @('topLevel', 'Pkg.High', 'High', $high)))
        $r.Code | Should -Be 1
        $r.Output | Should -Match ([regex]::Escape("ERROR: Pkg.High 1.2.3 (High, $high) in App"))
        $r.Output | Should -Match ([regex]::Escape('RESULT: FAIL (1 blocking, 0 warnings, 0 suppressed)'))
    }

    It 'fails on one Critical advisory in a transitive package' {
        $r = Invoke-Guard -Json (New-Report @(, @('transitive', 'Pkg.Transitive', 'Critical', $high)))
        $r.Code | Should -Be 1
        $r.Output | Should -Match ([regex]::Escape("ERROR: Pkg.Transitive 1.2.3 (Critical, $high)"))
    }

    It 'passes with warnings when only Low and Moderate advisories exist' {
        $r = Invoke-Guard -Json (New-Report @(@('transitive', 'Pkg.Low', 'Low', $high), @('topLevel', 'Pkg.Moderate', 'Moderate', $other)))
        $r.Code | Should -Be 0
        $r.Output | Should -Match ([regex]::Escape("warning: Pkg.Low 1.2.3 (Low, $high)"))
        $r.Output | Should -Match ([regex]::Escape("warning: Pkg.Moderate 1.2.3 (Moderate, $other)"))
        $r.Output | Should -Match ([regex]::Escape('RESULT: PASS (0 blocking, 2 warnings, 0 suppressed)'))
    }

    It 'passes when the only High advisory is in NuGetAuditSuppress, and lists it as suppressed' {
        $r = Invoke-Guard -Json (New-Report @(, @('transitive', 'Pkg.High', 'High', $high))) -BuildProps $suppressHigh
        $r.Code | Should -Be 0
        $r.Output | Should -Match ([regex]::Escape("suppressed (NuGetAuditSuppress): Pkg.High 1.2.3 (High, $high)"))
        $r.Output | Should -Match ([regex]::Escape('RESULT: PASS (0 blocking, 0 warnings, 1 suppressed)'))
    }

    It 'suppresses per advisory, not per package' {
        $r = Invoke-Guard -Json (New-Report @(@('transitive', 'Pkg.A', 'High', $high), @('transitive', 'Pkg.B', 'High', $other))) -BuildProps $suppressHigh
        $r.Code | Should -Be 1
        $r.Output | Should -Match ([regex]::Escape('RESULT: FAIL (1 blocking, 0 warnings, 1 suppressed)'))
    }

    It 'fails closed when dotnet prints nothing' {
        $r = Invoke-Guard -DotnetStub 'exit 0'
        $r.Code | Should -Be 1
        $r.Output | Should -Match 'printed nothing'
        $r.Output | Should -Match 'RESULT: FAIL'
    }

    It 'fails closed when the output is not JSON' {
        $r = Invoke-Guard -Json 'error: Unable to load the service index for source'
        $r.Code | Should -Be 1
        $r.Output | Should -Match 'not the expected JSON'
        $r.Output | Should -Match 'RESULT: FAIL'
    }

    It 'fails closed when dotnet exits non-zero, even with valid JSON' {
        $r = Invoke-Guard -DotnetStub "Write-Output '{`"version`":1,`"projects`":[]}'; exit 1"
        $r.Code | Should -Be 1
        $r.Output | Should -Match 'failed \(exit 1\)'
        $r.Output | Should -Match 'RESULT: FAIL'
    }

    It 'fails closed when dotnet reports problems' {
        $r = Invoke-Guard -Json '{"version":1,"problems":[{"text":"Unable to load vulnerability data","level":"error"}],"projects":[]}'
        $r.Code | Should -Be 1
        $r.Output | Should -Match 'Unable to load vulnerability data'
        $r.Output | Should -Match 'RESULT: FAIL'
    }
}
