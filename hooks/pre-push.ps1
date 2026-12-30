# PowerShell pre-push hook: refuses a push to main and builds the plugin when its
# sources changed. The tests are left to CI, they are too slow for every push.
#
# Git runs hooks from the root of the worktree that pushes. The installed copy is
# shared by all worktrees of a clone, so it builds the old-style project of main
# and the SDK-style project of playnite11.

param(
    [string]$RemoteName,
    [string]$RemoteUrl
)

# Windows PowerShell turns a native command's stderr into error records.
$ErrorActionPreference = 'Continue'

function Find-MSBuild {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
        if ($found) { return $found }
    }
    $command = Get-Command MSBuild.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    return $null
}

# Each line on stdin is "<local ref> <local sha> <remote ref> <remote sha>".
$pushes = @([Console]::In.ReadToEnd() -split "`n" | ForEach-Object { $_.Trim() } | Where-Object { $_ } | ForEach-Object {
        $fields = $_ -split ' '
        [pscustomobject]@{ LocalSha = $fields[1]; RemoteRef = $fields[2] }
    })

# A fork's own main is its owner's business.
$isTeamRepository = $RemoteUrl -match '[:/]game-scrobbler/gs-playnite(\.git)?/?$'
if ($isTeamRepository -and @($pushes | Where-Object { $_.RemoteRef -ceq 'refs/heads/main' }).Count -gt 0) {
    Write-Host 'ERROR: do not push to main, open a pull request instead (see AGENTS.md).' -ForegroundColor Red
    exit 1
}

# Only what goes into the plugin: not the tests, scripts or docs.
$pluginSource = '^(?!GsPlugin\.Tests/|scripts/|hooks/|\.github/)(.+\.(cs|xaml|csproj|props|targets|resx|config|ftl)|global\.json|\.editorconfig|extension\.(yaml|toml)|icon\.png|favicon\.ico)$'
$head = git rev-parse HEAD
# Git passes the URL as the name when no remote is configured for it. Without
# branches known for the remote, leave out what any other remote has.
$known = if (git for-each-ref --count=1 "refs/remotes/$RemoteName/") { "--remotes=$RemoteName" } else { '--remotes' }
$needsBuild = $false
foreach ($push in $pushes) {
    # Deleting a branch sends an all-zero sha. Tags point at commits already checked.
    if ($push.LocalSha -match '^0+$' -or $push.RemoteRef -notlike 'refs/heads/*') { continue }

    # -m --first-parent lists what a merge brought in, which can break the build too.
    # --no-renames also lists the old path of a file that moved out of the plugin.
    $files = @(git -c core.quotePath=false log -m --first-parent --no-renames --name-only --format= $push.LocalSha --not $known)
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ERROR: could not list the commits of $($push.RemoteRef)." -ForegroundColor Red
        exit 1
    }
    if (@($files | Where-Object { $_ -match $pluginSource }).Count -eq 0) { continue }

    if ($push.LocalSha -ne $head) {
        Write-Host "WARNING: $($push.RemoteRef) is not checked out here, so it was not built." -ForegroundColor Yellow
        continue
    }
    $needsBuild = $true
}

if (-not $needsBuild) {
    Write-Host 'Pre-push check: no plugin sources to build.' -ForegroundColor Green
    exit 0
}

# git status puts quotes around a path with spaces.
$dirty = @(git -c core.quotePath=false status --porcelain --no-renames --untracked-files=all | ForEach-Object { $_.Substring(3).Trim('"') } | Where-Object { $_ -match $pluginSource })
if ($dirty.Count -gt 0) {
    Write-Host 'WARNING: the build includes these uncommitted files, so it may differ from what is pushed:' -ForegroundColor Yellow
    $dirty | ForEach-Object { Write-Host "  - $_" -ForegroundColor Gray }
}

# An own output folder keeps bin/Release, which gets packed and tested, as it is.
# No MSBuild process stays behind, it could keep the output of git push open.
# Analyzers are off to save time: the pre-commit hook reports what they find.
$root = ((Get-Location).Path -replace '\\', '/').TrimEnd('/')
$arguments = @(
    "$root/GsPlugin.csproj", '-restore', '-nologo', '-nodeReuse:false', '-v:q', '-clp:ErrorsOnly;NoSummary', '-p:Configuration=Release', '-p:RunAnalyzers=false',
    '-p:IntermediateOutputPath=obj/pre-push/', "-p:OutDir=$root/obj/pre-push/bin/"
)

Write-Host 'Building the plugin before the push...' -ForegroundColor Yellow
if ((Get-Content -Raw "$root/GsPlugin.csproj") -match '<Project\s+Sdk=') {
    # A command that is not found leaves $LASTEXITCODE at its last value.
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        Write-Host 'ERROR: dotnet not found. Install the .NET SDK that global.json asks for.' -ForegroundColor Red
        exit 1
    }
    & dotnet build @arguments
}
else {
    $msbuild = Find-MSBuild
    if (-not $msbuild) {
        Write-Host 'ERROR: MSBuild not found. Install the Visual Studio Build Tools (.NET desktop workload).' -ForegroundColor Red
        exit 1
    }
    $arguments += @("-p:SolutionDir=$root/", '-p:RestorePackagesConfig=true')

    # Without the .NET Framework 4.6.2 targeting pack, use the package that the
    # test project's restore puts into the NuGet cache.
    if (-not (Test-Path (Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.6.2\mscorlib.dll'))) {
        $cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
        $package = Get-ChildItem (Join-Path $cache 'microsoft.netframework.referenceassemblies.net462\*\build') -ErrorAction SilentlyContinue | Select-Object -Last 1
        if (-not $package) {
            Write-Host 'ERROR: the .NET Framework 4.6.2 targeting pack is missing.' -ForegroundColor Red
            Write-Host "Install it, or run 'dotnet restore GsPlugin.Tests' once, then push again." -ForegroundColor Yellow
            exit 1
        }
        $arguments += "-p:TargetFrameworkRootPath=$($package.FullName)"
    }
    & $msbuild @arguments
}

if ($LASTEXITCODE -ne 0) {
    Write-Host 'ERROR: the plugin does not build, so nothing was pushed.' -ForegroundColor Red
    exit 1
}
Write-Host 'Pre-push check passed!' -ForegroundColor Green
exit 0
