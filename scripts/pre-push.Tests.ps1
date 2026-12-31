<#
.SYNOPSIS
    Pester tests for hooks/pre-push.ps1.

.DESCRIPTION
    The hook ends with `exit`, so each case runs it in a child process, the way
    git's sh wrapper does. The repositories hold an SDK-style project, and a
    stand-in dotnet.cmd first on PATH records the build and returns its result,
    so no case runs a real build.

    Run with: Invoke-Pester -Path scripts/pre-push.Tests.ps1
#>

BeforeAll {
    $script:HookPath = Join-Path $PSScriptRoot '..\hooks\pre-push.ps1'
    $script:TeamUrl = 'https://github.com/game-scrobbler/gs-playnite.git'
    $script:Zero = '0' * 40
    $script:SavedPath = $env:PATH

    function New-TemplateRepo {
        $repo = Join-Path ([System.IO.Path]::GetTempPath()) ([System.Guid]::NewGuid())
        New-Item -ItemType Directory -Path "$repo/tools" -Force | Out-Null
        Set-Content -Path "$repo/tools/dotnet.cmd" -Encoding ascii -Value "@echo built>>`"%~dp0built.txt`"`r`n@exit /b %FAKE_BUILD_EXIT%"
        Set-Content -Path "$repo/GsPlugin.csproj" -Encoding ascii -Value '<Project Sdk="Microsoft.NET.Sdk" />'
        Set-Content -Path "$repo/.gitignore" -Encoding ascii -Value 'tools/'
        git -C $repo init -q
        git -C $repo config user.name test
        git -C $repo config user.email test@example.com
        git -C $repo config core.autocrlf false
        Add-RepoCommit $repo '.gitignore'
        Add-RepoCommit $repo 'GsPlugin.csproj'
        git -C $repo update-ref refs/remotes/origin/main HEAD
        return $repo
    }

    # Copying one repository is much faster than creating one per case.
    function New-PushRepo {
        $repo = Join-Path ([System.IO.Path]::GetTempPath()) ([System.Guid]::NewGuid())
        Copy-Item -Recurse -Force -Path $script:TemplateRepo -Destination $repo
        return $repo
    }

    function Add-RepoCommit($Repo, $File) {
        $path = Join-Path $Repo $File
        New-Item -ItemType Directory -Path (Split-Path $path) -Force | Out-Null
        if (-not (Test-Path $path)) { Set-Content -Path $path -Value 'x' -Encoding ascii }
        git -C $Repo add -- $File
        git -C $Repo commit -q -m "add $File"
    }

    function Invoke-PrePushHook {
        param($Repo, $Sha, $RemoteRef = 'refs/heads/feat/x', $Url = $script:TeamUrl, $BuildExit = 0, $RemoteName = 'origin')
        if (-not $Sha) { $Sha = git -C $Repo rev-parse HEAD }
        $env:FAKE_BUILD_EXIT = $BuildExit
        $env:PATH = "$Repo\tools;$script:SavedPath"
        Push-Location $Repo
        try {
            $output = "refs/heads/x $Sha $RemoteRef $script:Zero" | & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $script:HookPath $RemoteName $Url *>&1 | Out-String
            return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Built = Test-Path "$Repo/tools/built.txt"; Output = $output }
        }
        finally {
            Pop-Location
            $env:PATH = $script:SavedPath
            Remove-Item Env:FAKE_BUILD_EXIT -ErrorAction SilentlyContinue
        }
    }

    if ($env:OS -eq 'Windows_NT') { $script:TemplateRepo = New-TemplateRepo }
}

AfterAll {
    if ($script:TemplateRepo) { Remove-Item -Recurse -Force $script:TemplateRepo }
}

Describe 'pre-push hook' -Skip:($env:OS -ne 'Windows_NT') {
    BeforeEach { $repo = New-PushRepo }
    AfterEach { Remove-Item -Recurse -Force $repo }

    It 'refuses a push to main of <Url>' -ForEach @(
        @{ Url = 'https://github.com/game-scrobbler/gs-playnite.git' }
        @{ Url = 'https://github.com/game-scrobbler/gs-playnite' }
        @{ Url = 'git@github.com:game-scrobbler/gs-playnite.git' }
    ) {
        (Invoke-PrePushHook $repo -RemoteRef 'refs/heads/main' -Url $Url).ExitCode | Should -Be 1
    }

    It 'refuses to delete main' {
        (Invoke-PrePushHook $repo -Sha $script:Zero -RemoteRef 'refs/heads/main').ExitCode | Should -Be 1
    }

    It 'lets a fork push its own main' {
        (Invoke-PrePushHook $repo -RemoteRef 'refs/heads/main' -Url 'https://github.com/someone/gs-playnite.git').ExitCode | Should -Be 0
    }

    It 'builds when <File> changed' -ForEach @(
        @{ File = 'View/Page.cs' }
        @{ File = 'View/Page.xaml' }
        @{ File = 'packages.config' }
        @{ File = 'extension.yaml' }
    ) {
        Add-RepoCommit $repo $File
        $result = Invoke-PrePushHook $repo
        $result.ExitCode | Should -Be 0
        $result.Built | Should -BeTrue
    }

    It 'refuses the push when the build fails' {
        Add-RepoCommit $repo 'View/Page.cs'
        (Invoke-PrePushHook $repo -BuildExit 1).ExitCode | Should -Be 1
    }

    It 'refuses the push when dotnet is missing' {
        Add-RepoCommit $repo 'View/Page.cs'
        Remove-Item "$repo/tools/dotnet.cmd"
        $saved = $script:SavedPath
        $script:SavedPath = (Split-Path (Get-Command git).Source) + ';' + (Split-Path (Get-Command powershell.exe).Source)
        try { (Invoke-PrePushHook $repo).ExitCode | Should -Be 1 }
        finally { $script:SavedPath = $env:PATH = $saved }
    }

    It 'builds when only a merge brought sources in' {
        $base = git -C $repo rev-parse HEAD
        git -C $repo checkout -q -b other
        Add-RepoCommit $repo 'View/Page.cs'
        git -C $repo checkout -q -b mine $base
        Add-RepoCommit $repo 'README.md'
        git -C $repo merge -q --no-edit other
        (Invoke-PrePushHook $repo).Built | Should -BeTrue
    }

    It 'does not build when only <File> changed' -ForEach @(
        @{ File = 'README.md' }
        @{ File = 'scripts/tool.cs' }
        @{ File = 'GsPlugin.Tests/PageTests.cs' }
    ) {
        Add-RepoCommit $repo $File
        $result = Invoke-PrePushHook $repo -BuildExit 1
        $result.ExitCode | Should -Be 0
        $result.Built | Should -BeFalse
    }

    It 'does not build commits the remote already has' {
        Add-RepoCommit $repo 'View/Page.cs'
        git -C $repo update-ref refs/remotes/origin/feat/y HEAD
        (Invoke-PrePushHook $repo).Built | Should -BeFalse
    }

    It 'builds when a source moved to the tests' {
        Add-RepoCommit $repo 'View/Page.cs'
        git -C $repo update-ref refs/remotes/origin/main HEAD
        New-Item -ItemType Directory -Path "$repo/GsPlugin.Tests" | Out-Null
        git -C $repo mv View/Page.cs GsPlugin.Tests/Page.cs
        git -C $repo commit -q -m 'move'
        (Invoke-PrePushHook $repo).Built | Should -BeTrue
    }

    It 'looks only at new commits when the remote is <Name>' -ForEach @(
        @{ Name = 'https://github.com/game-scrobbler/gs-playnite.git' }
        @{ Name = 'unfetched' }
    ) {
        Add-RepoCommit $repo 'README.md'
        (Invoke-PrePushHook $repo -RemoteName $Name).Built | Should -BeFalse
        Add-RepoCommit $repo 'View/Page.cs'
        (Invoke-PrePushHook $repo -RemoteName $Name).Built | Should -BeTrue
    }

    It 'names an uncommitted source with a space in its path' {
        Add-RepoCommit $repo 'View/Page.cs'
        Set-Content -Path "$repo/View/New Page.cs" -Value 'x' -Encoding ascii
        (Invoke-PrePushHook $repo).Output | Should -Match '- View/New Page\.cs'
    }

    It 'does not build a deleted branch, a tag or a commit that is not checked out' {
        Add-RepoCommit $repo 'View/Page.cs'
        $sha = git -C $repo rev-parse HEAD
        (Invoke-PrePushHook $repo -Sha $script:Zero).Built | Should -BeFalse
        (Invoke-PrePushHook $repo -RemoteRef 'refs/tags/v1').Built | Should -BeFalse
        git -C $repo checkout -q --detach 'HEAD~1'
        (Invoke-PrePushHook $repo -Sha $sha).Built | Should -BeFalse
    }
}
