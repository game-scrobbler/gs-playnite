<#
.SYNOPSIS
    Pester tests for hooks/commit-msg.ps1.

.DESCRIPTION
    The hook ends with `exit`, so each case runs it in a child Windows
    PowerShell process (pwsh elsewhere), the way git's sh wrapper does, and
    checks the exit code. Messages are written as UTF-8 without a BOM, as git
    writes them. Dashes are built from code points so this file stays ASCII.
    Git config is isolated (no system file, an empty global file) so a
    developer's commit.cleanup or core.commentChar cannot change the result.

    Run with: Invoke-Pester -Path scripts/commit-msg.Tests.ps1
#>

BeforeAll {
    $script:HookPath = Join-Path $PSScriptRoot '..\hooks\commit-msg.ps1'
    $script:ScriptHost = if ($env:OS -eq 'Windows_NT') { 'powershell.exe' } else { 'pwsh' }
    $script:EmDash = [string][char]0x2014
    $script:EnDash = [string][char]0x2013
    $script:Scissors = ' ------------------------ >8 ------------------------'
    $script:SavedEnv = @{}
    foreach ($name in @('GIT_CONFIG_NOSYSTEM', 'GIT_CONFIG_GLOBAL', 'GIT_EDITOR')) {
        $script:SavedEnv[$name] = [Environment]::GetEnvironmentVariable($name)
    }
    $script:EmptyGlobalConfig = Join-Path ([System.IO.Path]::GetTempPath()) ([System.Guid]::NewGuid().ToString() + '.gitconfig')
    New-Item -ItemType File -Path $script:EmptyGlobalConfig -Force | Out-Null
    $env:GIT_CONFIG_NOSYSTEM = '1'
    $env:GIT_CONFIG_GLOBAL = $script:EmptyGlobalConfig
    # The editor case is the default; tests that model -m or -F set GIT_EDITOR=:.
    Remove-Item Env:GIT_EDITOR -ErrorAction SilentlyContinue

    function Invoke-CommitMsgHook {
        param(
            [Parameter(Mandatory)] [string]$Message,
            [string]$WorkingDirectory,
            # Git sets GIT_EDITOR=: for the hook when no editor ran (-m, -F).
            [switch]$NoEditor
        )

        if (-not $WorkingDirectory) {
            $WorkingDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ([System.Guid]::NewGuid())
            New-Item -ItemType Directory -Path $WorkingDirectory -Force | Out-Null
        }
        $messageFile = Join-Path $WorkingDirectory 'COMMIT_EDITMSG'
        [System.IO.File]::WriteAllText($messageFile, $Message, (New-Object System.Text.UTF8Encoding $false))
        Push-Location $WorkingDirectory
        if ($NoEditor) { $env:GIT_EDITOR = ':' }
        try {
            & $script:ScriptHost -NoProfile -ExecutionPolicy Bypass -File $script:HookPath $messageFile *> $null
            return $LASTEXITCODE
        }
        finally {
            Remove-Item Env:GIT_EDITOR -ErrorAction SilentlyContinue
            Pop-Location
        }
    }

    function New-TestRepo {
        $repo = Join-Path ([System.IO.Path]::GetTempPath()) ([System.Guid]::NewGuid())
        New-Item -ItemType Directory -Path $repo -Force | Out-Null
        git -C $repo init -q 2>$null
        return $repo
    }
}

AfterAll {
    foreach ($name in $script:SavedEnv.Keys) {
        [Environment]::SetEnvironmentVariable($name, $script:SavedEnv[$name])
    }
    Remove-Item -Path $script:EmptyGlobalConfig -Force -ErrorAction SilentlyContinue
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

    It 'measures the header after git strips trailing whitespace, except under verbatim' {
        $message = 'docs: rules' + (' ' * 70) + "`n"
        Invoke-CommitMsgHook $message | Should -Be 0
        $repo = New-TestRepo
        git -C $repo config commit.cleanup verbatim
        Invoke-CommitMsgHook $message -WorkingDirectory $repo | Should -Be 1
    }

    It 'measures a no-editor header as written, since git cleaned it already' {
        # Trailing spaces left in the file mean --cleanup=verbatim kept them.
        Invoke-CommitMsgHook ('docs: rules' + (' ' * 70) + "`n") -NoEditor | Should -Be 1
    }

    It 'counts a trailing no-break space toward the header length' {
        $message = 'chore: ' + ('a' * 65) + ([string][char]0x00A0) + "`n"
        Invoke-CommitMsgHook $message | Should -Be 1
    }

    It 'rejects an em dash in the header' {
        Invoke-CommitMsgHook "docs: rules $script:EmDash agents`n" | Should -Be 1
    }

    It 'rejects an en dash in the body' {
        Invoke-CommitMsgHook "docs: rules`n`nPages 1$($script:EnDash)3 changed.`n" | Should -Be 1
    }

    It 'ignores dashes in comment lines and below the --verbose scissors line' {
        $message = "docs: rules`n`n# a comment $script:EmDash here`n" +
            "# ------------------------ >8 ------------------------`n" +
            "# Do not modify or remove the line above.`n" +
            "# Everything below it will be ignored.`n" +
            "diff --git a/x b/x`n" +
            "+ diff line $script:EnDash here`n"
        Invoke-CommitMsgHook $message | Should -Be 0
    }

    It 'checks text below a hand-typed scissors line unless cleanup is scissors' {
        $message = "docs: rules`n`n#$script:Scissors`nkept text $script:EnDash here`n"
        Invoke-CommitMsgHook $message | Should -Be 1
        $repo = New-TestRepo
        git -C $repo config commit.cleanup scissors
        Invoke-CommitMsgHook $message -WorkingDirectory $repo | Should -Be 0
    }

    It 'checks comment lines and text below the scissors line when no editor ran' {
        # git commit -m / -F keep both under the default whitespace cleanup.
        Invoke-CommitMsgHook "docs: rules`n`n# heading $script:EmDash note`n" -NoEditor | Should -Be 1
        $message = "docs: rules`n`n#$script:Scissors`n" + "kept text $script:EnDash here`n"
        Invoke-CommitMsgHook $message -NoEditor | Should -Be 1
        Invoke-CommitMsgHook "docs: rules`n`n# plain comment`n" -NoEditor | Should -Be 0
    }

    It 'strips comment lines without an editor when commit.cleanup is strip' {
        $repo = New-TestRepo
        git -C $repo config commit.cleanup strip
        Invoke-CommitMsgHook "docs: rules`n`n# heading $script:EmDash note`n" -WorkingDirectory $repo -NoEditor |
            Should -Be 0
    }

    It 'uses core.commentChar for comment lines and the scissors line' {
        $repo = New-TestRepo
        git -C $repo config core.commentChar ';'
        $message = "docs: rules`n`n; a comment $script:EmDash here`n;$script:Scissors`n" +
            "diff --git a/x b/x`n+ diff line $script:EnDash here`n"
        Invoke-CommitMsgHook $message -WorkingDirectory $repo | Should -Be 0
        # With ';' as the comment character a '#' line is message text.
        Invoke-CommitMsgHook "docs: rules`n`n# kept $script:EmDash text`n" -WorkingDirectory $repo |
            Should -Be 1
    }

    It 'strips no comment lines when core.commentChar is auto' {
        $repo = New-TestRepo
        git -C $repo config core.commentChar auto
        # Git may pick ';' and keep a '#' line as text, so a dash there is checked.
        Invoke-CommitMsgHook "docs: rules`n`n# kept $script:EnDash text`n" -WorkingDirectory $repo |
            Should -Be 1
        # The --verbose diff below a scissors line in git's chosen character is still cut.
        $message = "docs: rules`n`n;$script:Scissors`n; comment`n" +
            "diff --git a/x b/x`n+ diff line $script:EnDash here`n"
        Invoke-CommitMsgHook $message -WorkingDirectory $repo | Should -Be 0
        # Without git's hint line the choice is unknown, and git may keep a
        # line above the message as the header, so that line is checked.
        Invoke-CommitMsgHook "; note`ndocs: rules`n" -WorkingDirectory $repo | Should -Be 1
    }

    It 'reads the character git chose for auto from its hint line' {
        $repo = New-TestRepo
        git -C $repo config core.commentChar auto
        # Git chose ';': its lines are stripped, dash included.
        $message = "; note`ndocs: rules`n`n; Please enter the commit message. Lines starting`n" +
            "; with ';' will be ignored.`n; aside $script:EmDash here`n"
        Invoke-CommitMsgHook $message -WorkingDirectory $repo | Should -Be 0
        # Git chose '#': the ';' line is kept and is the header.
        $message = "; note`ndocs: rules`n`n# Please enter the commit message. Lines starting`n" +
            "# with '#' will be ignored.`n"
        Invoke-CommitMsgHook $message -WorkingDirectory $repo | Should -Be 1
        # A line above the message that only looks like the hint names nothing.
        Invoke-CommitMsgHook "; note ';'`ndocs: rules`n" -WorkingDirectory $repo | Should -Be 1
    }

    It 'rejects a header whose description is only spaces' {
        # git stores `fix:  ` as `fix:`, which has no description.
        Invoke-CommitMsgHook "fix:  `n" | Should -Be 1
        Invoke-CommitMsgHook "fix:  `n" -NoEditor | Should -Be 1
        Invoke-CommitMsgHook "fix:  x`n" | Should -Be 0
    }

    It 'validates the first non-blank line after an editor ran' {
        Invoke-CommitMsgHook "`n`nfix: retry once`n" | Should -Be 0
    }

    It 'skips the dash check during a conflicted cherry-pick' {
        $repo = New-TestRepo
        Set-Content -Path (Join-Path $repo '.git\CHERRY_PICK_HEAD') -Value ('1' * 40)
        Invoke-CommitMsgHook "fix: take $script:EmDash theirs`n" -WorkingDirectory $repo | Should -Be 0
    }

    It 'skips the dash check while a merge is in progress' {
        $repo = New-TestRepo
        Set-Content -Path (Join-Path $repo '.git\MERGE_HEAD') -Value ('1' * 40)
        Invoke-CommitMsgHook "fix: take $script:EmDash theirs`n" -WorkingDirectory $repo | Should -Be 0
    }
}
