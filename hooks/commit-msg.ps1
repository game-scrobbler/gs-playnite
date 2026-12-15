# PowerShell commit-msg hook for Conventional Commits validation
# This script validates that commit messages follow the Conventional Commits specification
# See: https://www.conventionalcommits.org/

param(
    [Parameter(Mandatory=$true)]
    [string]$CommitMsgFile
)

Write-Host "Validating commit message format..." -ForegroundColor Yellow

# Read the commit message
if (-not (Test-Path $CommitMsgFile)) {
    Write-Host "Error: Commit message file not found: $CommitMsgFile" -ForegroundColor Red
    exit 1
}

# Read as UTF-8 explicitly: git writes the message as UTF-8 without a BOM, and
# Windows PowerShell 5.1's Get-Content would decode it with the ANSI code page,
# turning an em dash into three unrelated characters the dash check never sees.
$commitMsg = [System.IO.File]::ReadAllText((Resolve-Path $CommitMsgFile).Path, [System.Text.Encoding]::UTF8)

# Skip validation for the merge and revert commits git generates itself, which are
# always capitalized.
# -cmatch, not -match: PowerShell's -match is case-INSENSITIVE, so these guards
# also fired on lowercase text. A conventional "revert: undo X" commit skipped
# validation entirely because of it.
if ($commitMsg -cmatch "^Merge") {
    Write-Host "Merge commit detected, skipping validation." -ForegroundColor Green
    exit 0
}

if ($commitMsg -cmatch "^Revert") {
    Write-Host "Revert commit detected, skipping validation." -ForegroundColor Green
    exit 0
}

# The last value of a git config key, or $null when it is unset.
function Get-GitConfigValue([string]$Pattern) {
    $entries = @(git config --get-regexp $Pattern 2>$null)
    if ($LASTEXITCODE -ne 0 -or $entries.Count -eq 0) { return $null }
    return ($entries[-1] -replace '^\S+ ?', '')
}

# The text git keeps.
# The hook runs before git cleans the message up. Git runs it with GIT_EDITOR=:
# when no editor was opened (`-m`, `-F`, `--no-edit`), and then its default
# cleanup is `whitespace`, which keeps comment lines and the scissors line
# with the text below it. With the editor the default is `strip`, and git cuts
# at the scissors line only in `scissors` mode or with `--verbose`; the hook
# cannot see `--verbose`, so it cuts when commit.cleanup is `scissors` or when
# the first line after the scissors and its comment lines is the `diff --git`
# line `--verbose` adds. A scissors line typed by hand is checked through. `--cleanup`
# on the command line is not visible here, only `commit.cleanup`, so an
# explicit `--cleanup=strip` with `-m` checks more than git stores, never less.
$editorUsed = $env:GIT_EDITOR -ne ':'
$cleanup = Get-GitConfigValue '^commit\.cleanup$'
$cleanupMode = if ($cleanup) { $cleanup.ToLowerInvariant() } else { 'default' }
$stripComments = ($cleanupMode -eq 'strip') -or ($cleanupMode -eq 'default' -and $editorUsed)
# core.commentChar and core.commentString are one setting; the last one wins.
# `auto` makes git pick, per message, the first of these characters that no
# line starts with before the editor opens; lines typed in the editor can
# still start with it. Git's own hint line ("Lines starting with '#' will be
# ignored") names the character it picked, so the hook reads it from there
# and then treats it as core.commentChar. Git writes that line in its own
# block at the end, so a line counts only when every line after it, up to a
# scissors line, is blank or starts with the same character; a line typed
# above the message, like `; note ';'`, does not. Without it the choice is
# unknown: the hook strips no comment lines (checking more than git stores,
# never less), accepts a scissors line written with any of the characters,
# and takes the first non-blank line as the header, as git keeps it when it
# picked another character.
$commentString = Get-GitConfigValue '^core\.comment(char|string)$'
$autoComment = $commentString -and $commentString.ToLowerInvariant() -eq 'auto'
if (-not $commentString) { $commentString = '#' }
$scissorsTail = ' ------------------------ >8 ------------------------'
$commentCandidates = if ($autoComment) { @('#', ';', '@', '!', '$', '%', '^', '&', '|', ':') } else { @($commentString) }
$rawLines = @($commitMsg -split "`n" | ForEach-Object { $_.TrimEnd("`r") })
if ($autoComment) {
    $chosenComment = $null
    for ($index = 0; $index -lt $rawLines.Count; $index++) {
        $line = $rawLines[$index]
        foreach ($candidate in $commentCandidates) {
            if (-not ($line.StartsWith($candidate, [System.StringComparison]::Ordinal) -and $line.Contains("'" + $candidate + "'"))) { continue }
            $inGitBlock = $true
            for ($next = $index + 1; $next -lt $rawLines.Count; $next++) {
                $after = $rawLines[$next]
                if ($after.TrimEnd() -ceq ($candidate + $scissorsTail)) { break }
                if ($after.Trim() -ne '' -and -not $after.StartsWith($candidate, [System.StringComparison]::Ordinal)) { $inGitBlock = $false; break }
            }
            if ($inGitBlock) { $chosenComment = $candidate }
        }
    }
    if ($chosenComment) {
        $commentString = $chosenComment
        $commentCandidates = @($chosenComment)
        $autoComment = $false
    }
    else { $stripComments = $false }
}
$messageLines = @()
for ($index = 0; $index -lt $rawLines.Count; $index++) {
    $line = $rawLines[$index]
    $lineComment = $null
    foreach ($candidate in $commentCandidates) {
        if ($line.TrimEnd() -ceq ($candidate + $scissorsTail)) { $lineComment = $candidate; break }
    }
    if ($editorUsed -and $lineComment) {
        if ($cleanupMode -eq 'scissors') { break }
        $next = $index + 1
        while ($next -lt $rawLines.Count -and $rawLines[$next].StartsWith($lineComment, [System.StringComparison]::Ordinal)) { $next++ }
        if ($next -lt $rawLines.Count -and $rawLines[$next].StartsWith('diff --git ', [System.StringComparison]::Ordinal)) { break }
    }
    if ($stripComments -and $line.StartsWith($commentString, [System.StringComparison]::Ordinal)) { continue }
    $messageLines += $line
}

# No em dashes (U+2014) or en dashes (U+2013).
# They arrive unnoticed from smart-punctuation
# editors and generated text; plain punctuation reads the same everywhere.
# A merge, cherry-pick or revert in progress carries other people's text, so
# it is skipped.
$inProgress = $false
foreach ($marker in @('MERGE_HEAD', 'CHERRY_PICK_HEAD', 'REVERT_HEAD')) {
    $markerPath = git rev-parse --git-path $marker 2>$null
    if ($LASTEXITCODE -eq 0 -and $markerPath -and (Test-Path $markerPath)) { $inProgress = $true }
}
if (-not $inProgress) {
    $dashLines = @()
    for ($i = 0; $i -lt $messageLines.Count; $i++) {
        if ($messageLines[$i] -match '[\u2013\u2014]') { $dashLines += "  line $($i + 1): $($messageLines[$i])" }
    }
    if ($dashLines.Count -gt 0) {
        Write-Host "" -ForegroundColor White
        Write-Host "Commit message contains an em dash (U+2014) or en dash (U+2013):" -ForegroundColor Red
        $dashLines | ForEach-Object { Write-Host $_ -ForegroundColor Gray }
        Write-Host "Replace each em/en dash with a colon, comma, parentheses, or a plain hyphen (-)." -ForegroundColor Yellow
        Write-Host "" -ForegroundColor White
        exit 1
    }
}

# Header length, matching commitlint's header-max-length of 72 characters.
# Without an editor git has already applied its cleanup before this hook runs,
# so the header is measured as written. After the editor, every cleanup mode
# except verbatim strips trailing whitespace from each line (the ASCII set C's
# isspace() matches, so U+00A0 still counts) and drops leading blank lines
# before git stores the message, so the header is measured the same way.
$headerLines = $messageLines
if ($editorUsed -and $cleanupMode -ne 'verbatim') {
    $asciiSpace = [char[]]@(' ', "`t", "`r", "`n", "`f", "`v")
    $headerLines = @($messageLines | ForEach-Object { $_.TrimEnd($asciiSpace) } |
        Where-Object { $_ -ne '' } | Select-Object -First 1)
}
$header = if ($headerLines.Count -gt 0) { $headerLines[0] } else { '' }
if ($header.Length -gt 72) {
    Write-Host "" -ForegroundColor White
    Write-Host "Commit header is $($header.Length) characters; the limit is 72:" -ForegroundColor Red
    Write-Host "  $header" -ForegroundColor Gray
    Write-Host "Shorten the subject and move detail into the body." -ForegroundColor Yellow
    Write-Host "" -ForegroundColor White
    exit 1
}

# Conventional Commits pattern
# Format: <type>[optional scope]: <description>
# Optional: body and footer with BREAKING CHANGE
# The pattern is matched against the header git will store (see above), and
# the description must contain a non-space character, so `fix:  ` (which git
# stores as `fix:`) is rejected.
$conventionalCommitPattern = '^(build|chore|ci|docs|feat|fix|perf|refactor|revert|style|test)(\(.+\))?(!)?:\s+\S'

# Check if commit message matches the pattern.
# -cnotmatch, not -notmatch: the type must be lowercase. Case-insensitive matching
# accepted "Feat: x" here, which release-please does not parse as a release-worthy
# commit, so the version bump would go missing with nothing reporting an error.
if ($header -cnotmatch $conventionalCommitPattern) {
    Write-Host "" -ForegroundColor White
    Write-Host "============================================" -ForegroundColor Red
    Write-Host "  COMMIT MESSAGE DOES NOT FOLLOW" -ForegroundColor Red
    Write-Host "  CONVENTIONAL COMMITS FORMAT" -ForegroundColor Red
    Write-Host "============================================" -ForegroundColor Red
    Write-Host "" -ForegroundColor White
    Write-Host "Your commit message:" -ForegroundColor Yellow
    Write-Host "$commitMsg" -ForegroundColor Gray
    Write-Host "" -ForegroundColor White
    Write-Host "Valid format: <type>[optional scope]: <description>" -ForegroundColor Cyan
    Write-Host "" -ForegroundColor White
    Write-Host "Examples:" -ForegroundColor Cyan
    Write-Host "  feat: add new statistics dashboard" -ForegroundColor Gray
    Write-Host "  fix: resolve dependency version conflicts" -ForegroundColor Gray
    Write-Host "  fix(api): correct session tracking bug" -ForegroundColor Gray
    Write-Host "  feat!: redesign API interface" -ForegroundColor Gray
    Write-Host "  docs: update README with version info" -ForegroundColor Gray
    Write-Host "" -ForegroundColor White
    Write-Host "Valid types:" -ForegroundColor Cyan
    Write-Host "  feat:     A new feature (MINOR version bump)" -ForegroundColor Gray
    Write-Host "  fix:      A bug fix (PATCH version bump)" -ForegroundColor Gray
    Write-Host "  docs:     Documentation only changes" -ForegroundColor Gray
    Write-Host "  style:    Code style changes (formatting, etc.)" -ForegroundColor Gray
    Write-Host "  refactor: Code refactoring (no feature/fix)" -ForegroundColor Gray
    Write-Host "  perf:     Performance improvements" -ForegroundColor Gray
    Write-Host "  test:     Adding or updating tests" -ForegroundColor Gray
    Write-Host "  build:    Build system or dependencies" -ForegroundColor Gray
    Write-Host "  ci:       CI/CD configuration changes" -ForegroundColor Gray
    Write-Host "  chore:    Other changes (no production code)" -ForegroundColor Gray
    Write-Host "  revert:   Revert a previous commit" -ForegroundColor Gray
    Write-Host "" -ForegroundColor White
    Write-Host "Breaking changes:" -ForegroundColor Cyan
    Write-Host "  Add '!' after type or include 'BREAKING CHANGE:' in footer" -ForegroundColor Gray
    Write-Host "  Example: feat!: redesign API (MAJOR version bump)" -ForegroundColor Gray
    Write-Host "" -ForegroundColor White
    Write-Host "Fix the message and commit again. Never bypass this hook (--no-verify," -ForegroundColor Yellow
    Write-Host "core.hooksPath or editing the hook); see AGENTS.md." -ForegroundColor Yellow
    Write-Host "" -ForegroundColor White
    Write-Host "============================================" -ForegroundColor Red

    exit 1
}

# Additional validation: Check for proper capitalization and punctuation
$firstLine = ($commitMsg -split "`n")[0]
$description = ($firstLine -split ':\s+', 2)[1]

if ($description) {
    # Check if description starts with uppercase (should be lowercase).
    # -cmatch, not -match: with -match this '^[A-Z]' test is true for EVERY
    # description, so the warning fired on correctly-lowercased subjects and
    # became noise everyone learned to ignore.
    if ($description -cmatch '^[A-Z]') {
        Write-Host "" -ForegroundColor White
        Write-Host "Warning: Commit description should start with lowercase letter" -ForegroundColor Yellow
        Write-Host "Current: $description" -ForegroundColor Gray
        Write-Host "" -ForegroundColor White
    }

    # Check if description ends with period (shouldn't)
    if ($description.TrimEnd() -match '\.$') {
        Write-Host "" -ForegroundColor White
        Write-Host "Warning: Commit description should not end with a period" -ForegroundColor Yellow
        Write-Host "Current: $description" -ForegroundColor Gray
        Write-Host "" -ForegroundColor White
    }
}

Write-Host "Commit message format is valid!" -ForegroundColor Green
exit 0
