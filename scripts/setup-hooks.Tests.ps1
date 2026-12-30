<#
.SYNOPSIS
    Pester tests for scripts/setup-hooks.ps1.

.DESCRIPTION
    The script works on the current directory, so each case runs it in its own
    folder. It runs in this process, so its coverage can be measured.

    Run with: Invoke-Pester -Path scripts/setup-hooks.Tests.ps1
#>

BeforeAll {
    $script:SetupPath = Join-Path $PSScriptRoot 'setup-hooks.ps1'
    $script:HooksSource = Join-Path $PSScriptRoot '..\hooks'

    function Invoke-Setup {
        & $script:SetupPath *> $null
        return $LASTEXITCODE
    }
}

Describe 'setup-hooks.ps1' {
    BeforeEach {
        $repo = Join-Path ([System.IO.Path]::GetTempPath()) ([System.Guid]::NewGuid())
        New-Item -ItemType Directory -Path $repo -Force | Out-Null
        Push-Location $repo
        Mock dotnet { $global:LASTEXITCODE = 0; '8.0.100' }
        $global:LASTEXITCODE = 0
    }

    AfterEach {
        Pop-Location
        Remove-Item -Recurse -Force $repo
    }

    It 'installs every file in hooks/' {
        git init -q
        # A template without hooks leaves the folder out.
        if (Test-Path .git/hooks) { Remove-Item -Recurse -Force .git/hooks }
        Copy-Item -Recurse $script:HooksSource hooks

        Invoke-Setup | Should -Be 0

        $expected = Get-ChildItem $script:HooksSource
        (Get-ChildItem .git/hooks).Count | Should -Be $expected.Count
        foreach ($file in $expected) {
            (Get-FileHash ".git/hooks/$($file.Name)").Hash | Should -Be (Get-FileHash $file.FullName).Hash
        }
        git config --local core.autocrlf | Should -Be 'false'
    }

    It 'fails outside a repository' {
        Invoke-Setup | Should -Be 1
    }

    It 'fails without a hooks folder' {
        git init -q
        Invoke-Setup | Should -Be 1
    }

    It 'fails when no hook is found' {
        git init -q
        New-Item -ItemType Directory hooks | Out-Null
        Invoke-Setup | Should -Be 1
    }

    It 'fails without a .NET SDK' {
        git init -q
        Copy-Item -Recurse $script:HooksSource hooks
        Mock dotnet { $global:LASTEXITCODE = 1 }
        Invoke-Setup | Should -Be 1
    }
}
