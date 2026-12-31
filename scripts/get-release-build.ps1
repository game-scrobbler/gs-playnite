param(
    # The commit this build was made from.
    [Parameter(Mandatory = $true)]
    [string]$Commit,

    # The version of the built GsPlugin.dll.
    [Parameter(Mandatory = $true)]
    [string]$BuiltVersion,

    # Whether release-please created a release on this run ("true"), or an empty string.
    [Parameter(Mandatory = $false)]
    [string]$ReleaseCreated = "",

    [Parameter(Mandatory = $false)]
    [string]$ManifestFile = ".release-please-manifest.json",

    [Parameter(Mandatory = $false)]
    [string]$OutputFile = $env:GITHUB_OUTPUT
)

# Tells build.yml whether this build is the one of the current release, and whether that
# release still needs its .pext. release-please reports release_created only on the run
# that creates the release, so a build that failed after that could not be completed by
# re-running it. The release and its tag say the same on every run.
#
# Outputs: tag (only for the release's own build) and needs_pext ("true" when it is missing).

$ErrorActionPreference = "Stop"
# The exit codes of gh are read below, so a failure must not throw by itself.
$PSNativeCommandUseErrorActionPreference = $false

$version = (Get-Content -Path $ManifestFile -Raw | ConvertFrom-Json).'.'
if (-not $version) {
    throw "Could not read the release version from $ManifestFile"
}

$tag = "GsPlugin-v$version"
$created = $ReleaseCreated -eq "true"

$answer = @(gh release view $tag --json assets 2>&1 | ForEach-Object { "$_" }) -join "`n"
if ($LASTEXITCODE -ne 0) {
    if (-not $created -and $answer -match 'release not found') {
        Write-Host "$tag has no release yet."
        exit 0
    }
    throw "Looking up release ${tag} failed: $answer"
}

$tagCommit = "$(gh api "repos/$env:GITHUB_REPOSITORY/commits/$tag" --jq .sha 2>&1)"
if ($LASTEXITCODE -ne 0) {
    throw "Looking up the commit of ${tag} failed: $tagCommit"
}

# An upload that broke off leaves an asset that is not in the state "uploaded".
$uploaded = @(($answer | ConvertFrom-Json).assets | Where-Object { $_.state -eq 'uploaded' } | ForEach-Object { $_.name })
$needsPext = $uploaded -notcontains "$tag.pext"
if ($tagCommit -ne $Commit) {
    # Never pack a later commit under the tag of an earlier one.
    if ($needsPext) {
        $message = "$tag has no .pext, so Playnite does not offer it. Re-run the Release Build of its commit $tagCommit. If that build is still running, wait for it instead."
        if ($created) {
            throw $message
        }
        Write-Host "::warning::$message"
    }
    else {
        Write-Host "$tag is complete and was built from $tagCommit."
    }
    exit 0
}

if ($BuiltVersion -ne $version) {
    throw "$tag does not match the built plugin version $BuiltVersion"
}

Write-Host "This is the build of $tag. Its .pext is $(if ($needsPext) { 'missing' } else { 'already there' })."
"tag=$tag" | Out-File -FilePath $OutputFile -Append -Encoding utf8
"needs_pext=$($needsPext.ToString().ToLowerInvariant())" | Out-File -FilePath $OutputFile -Append -Encoding utf8
exit 0
