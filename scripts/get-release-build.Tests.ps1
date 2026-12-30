<#
.SYNOPSIS
    Pester tests for scripts/get-release-build.ps1.

.DESCRIPTION
    The script runs in-process with `&`, so that `gh` can be mocked and its
    coverage measured (see CLAUDE.md "Code Scanning").

    Run with: Invoke-Pester -Path scripts/get-release-build.Tests.ps1
#>

BeforeAll {
    $script:ScriptPath = Join-Path $PSScriptRoot 'get-release-build.ps1'

    # Mock needs a command to replace, also where gh is not installed.
    function gh { }

    function Invoke-Script {
        param([string]$Commit = 'aaa', [string]$BuiltVersion = '3.0.0', [string]$ReleaseCreated = '')

        $outputFile = Join-Path $TestDrive "$([guid]::NewGuid()).txt"
        New-Item -ItemType File -Path $outputFile | Out-Null
        $log = & $script:ScriptPath -Commit $Commit -BuiltVersion $BuiltVersion -ReleaseCreated $ReleaseCreated `
            -ManifestFile $script:ManifestFile -OutputFile $outputFile *>&1
        [pscustomobject]@{ Outputs = @(Get-Content $outputFile); Log = $log -join "`n" }
    }
}

Describe 'get-release-build.ps1' {
    BeforeEach {
        $script:ManifestFile = Join-Path $TestDrive 'manifest.json'
        '{ ".": "3.0.0" }' | Set-Content $script:ManifestFile

        # Global, because the mock runs in the scope of the script under test.
        $global:FakeGh = @{ Assets = @(); ReleaseError = $null; CommitError = $null }
        Mock gh {
            $asked = "$args"
            if ($asked -like 'release view GsPlugin-v3.0.0 *') { $failure, $answer = $global:FakeGh.ReleaseError, (@{ assets = @($global:FakeGh.Assets) } | ConvertTo-Json -Depth 3) }
            elseif ($asked -like 'api repos/*/commits/GsPlugin-v3.0.0 *') { $failure, $answer = $global:FakeGh.CommitError, 'aaa' }
            else { throw "Unexpected: gh $asked" }
            $global:LASTEXITCODE = [int][bool]$failure
            if ($failure) { $failure } else { $answer }
        }
    }

    AfterAll { Remove-Variable FakeGh -Scope Global }

    It 'asks for the .pext on the run that creates the release' {
        (Invoke-Script -ReleaseCreated 'true').Outputs | Should -Be @('tag=GsPlugin-v3.0.0', 'needs_pext=true')
    }

    It 'asks for it again when that build is re-run without it' {
        $global:FakeGh.Assets = @(@{ name = 'something-else.zip'; state = 'uploaded' })
        (Invoke-Script).Outputs | Should -Be @('tag=GsPlugin-v3.0.0', 'needs_pext=true')
    }

    It 'asks for it again when its upload broke off' {
        $global:FakeGh.Assets = @(@{ name = 'GsPlugin-v3.0.0.pext'; state = 'starter' })
        (Invoke-Script).Outputs | Should -Be @('tag=GsPlugin-v3.0.0', 'needs_pext=true')
    }

    It 'leaves a .pext that is already there alone' {
        $global:FakeGh.Assets = @(@{ name = 'GsPlugin-v3.0.0.pext'; state = 'uploaded' })
        (Invoke-Script).Outputs | Should -Be @('tag=GsPlugin-v3.0.0', 'needs_pext=false')
    }

    It 'never uploads a later commit, and warns when the .pext is missing' {
        $result = Invoke-Script -Commit 'bbb'
        $result.Outputs | Should -BeNullOrEmpty
        $result.Log | Should -Match '::warning::GsPlugin-v3.0.0 has no .pext.*aaa'
    }

    It 'says nothing alarming about a later commit once the release is complete' {
        $global:FakeGh.Assets = @(@{ name = 'GsPlugin-v3.0.0.pext'; state = 'uploaded' })
        $result = Invoke-Script -Commit 'bbb' -BuiltVersion '9.9.9'
        $result.Outputs | Should -BeNullOrEmpty
        $result.Log | Should -Not -Match '::warning::'
    }

    It 'fails when this run created the release of an earlier commit' {
        { Invoke-Script -Commit 'bbb' -ReleaseCreated 'true' } | Should -Throw '*Re-run the Release Build of its commit aaa*'
    }

    It 'does nothing before the first release of a version' {
        $global:FakeGh.ReleaseError = 'release not found'
        (Invoke-Script).Outputs | Should -BeNullOrEmpty
    }

    It 'fails when a release that was just created cannot be found' {
        $global:FakeGh.ReleaseError = 'release not found'
        { Invoke-Script -ReleaseCreated 'true' } | Should -Throw '*release not found*'
    }

    It 'fails when the release cannot be looked up' {
        $global:FakeGh.ReleaseError = 'HTTP 502'
        { Invoke-Script } | Should -Throw '*HTTP 502*'
    }

    It 'fails when the commit of the tag cannot be looked up' {
        $global:FakeGh.CommitError = 'HTTP 503'
        { Invoke-Script } | Should -Throw '*HTTP 503*'
    }

    It 'fails when the built plugin has another version' {
        { Invoke-Script -BuiltVersion '2.10.0' } | Should -Throw '*does not match the built plugin version 2.10.0*'
    }

    It 'fails without a version in the manifest' {
        '{}' | Set-Content $script:ManifestFile
        { Invoke-Script } | Should -Throw '*Could not read the release version*'
    }
}
