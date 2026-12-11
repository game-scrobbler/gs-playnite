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

# The text git keeps: comment lines are stripped, and everything below the
# scissors line (the `commit --verbose` diff) is discarded.
$messageLines = @()
foreach ($line in ($commitMsg -split "`n")) {
    $line = $line.TrimEnd("`r")
    if ($line -eq '# ------------------------ >8 ------------------------') { break }
    if ($line.StartsWith('#')) { continue }
    $messageLines += $line
}

# No em dashes (U+2014) or en dashes (U+2013), ported from gs-mono's
# scripts/check-no-dashes.mjs. They arrive unnoticed from smart-punctuation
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

# Header length, matching gs-mono's commitlint header-max-length: 72 characters.
$header = if ($messageLines.Count -gt 0) { $messageLines[0] } else { '' }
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
$conventionalCommitPattern = '^(build|chore|ci|docs|feat|fix|perf|refactor|revert|style|test)(\(.+\))?(!)?:\s.+'

# Check if commit message matches the pattern.
# -cnotmatch, not -notmatch: the type must be lowercase. Case-insensitive matching
# accepted "Feat: x" here, which release-please does not parse as a release-worthy
# commit, so the version bump would go missing with nothing reporting an error.
if ($commitMsg -cnotmatch $conventionalCommitPattern) {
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
