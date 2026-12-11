<#
.SYNOPSIS
    Pester tests for hooks/commit-msg.ps1.

.DESCRIPTION
    The hook ends with `exit`, so each case runs it in a child Windows
    PowerShell process (pwsh elsewhere), the way git's sh wrapper does, and
    checks the exit code. Messages are written as UTF-8 without a BOM, as git
    writes them. Dashes are built from code points so this file stays ASCII.

    Run with: Invoke-Pester -Path scripts/commit-msg.Tests.ps1
#>

BeforeAll {
    $script:HookPath = Join-Path $PSScriptRoot '..\hooks\commit-msg.ps1'
    $script:ScriptHost = if ($env:OS -eq 'Windows_NT') { 'powershell.exe' } else { 'pwsh' }
    $script:EmDash = [string][char]0x2014
    $script:EnDash = [string][char]0x2013

    function Invoke-CommitMsgHook {
        param(
            [Parameter(Mandatory)] [string]$Message,
            [string]$WorkingDirectory
        )

        if (-not $WorkingDirectory) {
            $WorkingDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ([System.Guid]::NewGuid())
            New-Item -ItemType Directory -Path $WorkingDirectory -Force | Out-Null
        }
        $messageFile = Join-Path $WorkingDirectory 'COMMIT_EDITMSG'
        [System.IO.File]::WriteAllText($messageFile, $Message, (New-Object System.Text.UTF8Encoding $false))
        Push-Location $WorkingDirectory
        try {
            & $script:ScriptHost -NoProfile -ExecutionPolicy Bypass -File $script:HookPath $messageFile *> $null
            return $LASTEXITCODE
        }
        finally {
            Pop-Location
        }
    }
}

Describe 'commit-msg hook' {
    It 'accepts a conventional message' {
        Invoke-CommitMsgHook "fix(sync): retry the v4 commit once`n`nBody text.`n" | Should -Be 0
    }

    It 'rejects a non-conventional message' {
        Invoke-CommitMsgHook "Fix the sync`n" | Should -Be 1
    }

    It 'rejects the wip type' {
        Invoke-CommitMsgHook "wip: half done`n" | Should -Be 1
    }

    It 'accepts a 72 character header and rejects 73' {
        $prefix = 'chore: '
        Invoke-CommitMsgHook ($prefix + ('a' * (72 - $prefix.Length)) + "`n") | Should -Be 0
        Invoke-CommitMsgHook ($prefix + ('a' * (73 - $prefix.Length)) + "`n") | Should -Be 1
    }

    It 'rejects an em dash in the header' {
        Invoke-CommitMsgHook "docs: rules $script:EmDash agents`n" | Should -Be 1
    }

    It 'rejects an en dash in the body' {
        Invoke-CommitMsgHook "docs: rules`n`nPages 1$($script:EnDash)3 changed.`n" | Should -Be 1
    }

    It 'ignores dashes in comment lines and below the scissors line' {
        $message = "docs: rules`n`n# a comment $script:EmDash here`n" +
            "# ------------------------ >8 ------------------------`n" +
            "+ diff line $script:EnDash here`n"
        Invoke-CommitMsgHook $message | Should -Be 0
    }

    It 'skips the dash check while a merge is in progress' {
        $repo = Join-Path ([System.IO.Path]::GetTempPath()) ([System.Guid]::NewGuid())
        New-Item -ItemType Directory -Path $repo -Force | Out-Null
        git -C $repo init -q 2>$null
        Set-Content -Path (Join-Path $repo '.git\MERGE_HEAD') -Value ('1' * 40)
        Invoke-CommitMsgHook "fix: take $script:EmDash theirs`n" -WorkingDirectory $repo | Should -Be 0
    }
}
