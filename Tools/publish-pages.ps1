<#
.SYNOPSIS
    Publishes App/dist to the gh-pages branch on GitHub.

.DESCRIPTION
    Build the site first with `node App/build.mjs` (without --fast), then run this.
    It replaces the public site at once.

    The branch is rebuilt from nothing on every run and force-pushed, so its
    history never grows. That is deliberate: a build of some megabytes barely deltas
    against the previous one, so appending commits would add roughly the whole
    build to the repository every time. Nobody needs last week's binaries.

    The work happens in a scratch repository under $env:TEMP, created with
    git init rather than git clone. A fresh repository's first commit has no
    parent, which is exactly what an orphan branch is -- so there is no
    "empty the working tree" step to get wrong, and nothing ever runs git rm
    inside the project folder.

.PARAMETER Branch
    Branch to publish to. Defaults to gh-pages.

.PARAMETER KeepTemp
    Leave the scratch repository in place afterwards, to look at what was sent.

.EXAMPLE
    .\Tools\publish-pages.ps1
#>

[CmdletBinding()]
param(
    [string] $Branch = 'gh-pages',
    [switch] $KeepTemp
)

$ErrorActionPreference = 'Stop'

function Invoke-Git {
    param(
        [Parameter(Mandatory = $true)] [string[]] $Arguments,
        [string] $In
    )

    if ($In) { $all = @('-C', $In) + $Arguments } else { $all = $Arguments }

    # Git's exit code is its answer. What it writes to stderr is commentary: a push that worked
    # still reports "To https://..." there. When this script is run with its errors redirected
    # (`& .\Tools\publish-pages.ps1 2>&1`), Windows PowerShell turns each of those lines into an
    # error record, and under the script's Stop the first one ended it -- after the push had gone
    # through, so a publish that worked was reported as a failure, at both 3.0.1 and 3.0.2. Here
    # those records are only passed on, and the exit code below decides. In a console
    # nothing changes: git writes straight to the window, progress meter
    # and any credential prompt included.
    $ErrorActionPreference = 'Continue'

    & git @all

    if ($LASTEXITCODE -ne 0) {
        throw "git $($Arguments -join ' ') failed with exit code $LASTEXITCODE"
    }
}

function Get-PagesUrl {
    param([string] $RemoteUrl)

    # github.com/OWNER/REPO(.git), in either the https or the ssh spelling.
    if ($RemoteUrl -match 'github\.com[:/](?<owner>[^/]+)/(?<repo>[^/]+?)(\.git)?$') {
        $owner = $Matches['owner']
        $repo = $Matches['repo']
        return "https://$($owner.ToLower()).github.io/$repo/"
    }

    return $null
}

$repoRoot = Split-Path -Parent $PSScriptRoot
$sitePath = Join-Path $repoRoot 'App\dist'
$indexPath = Join-Path $sitePath 'index.html'

# ---------------------------------------------------------------------
# Is there a build to publish, and is it the current one?
# ---------------------------------------------------------------------

if (-not (Test-Path $indexPath)) {
    throw "No build at $sitePath. Run node App/build.mjs first."
}

foreach ($required in @('framework', 'fonts')) {
    if (-not (Test-Path (Join-Path $sitePath $required))) {
        throw "$sitePath is missing its $required folder. The build did not finish."
    }
}

# The newest file in the output, not index.html, which is copied with the date it had.
$buildTime = (Get-ChildItem -Path $sitePath -Recurse -File |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1).LastWriteTime

Write-Host "Build:  $sitePath" -ForegroundColor Cyan
Write-Host "Built:  $buildTime"

# Only what ends up in the site: a warning that followed every change to a test or a tool is
# one nobody would read.
$newestSource = @('Source', 'Exercises', 'App\Engine', 'App\View', 'App\Browser', 'App\page') |
    ForEach-Object { Get-ChildItem -Path (Join-Path $repoRoot $_) -Recurse -File } |
    Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if ($newestSource -and $newestSource.LastWriteTime -gt $buildTime) {
    Write-Host ''
    Write-Host "WARNING: $($newestSource.Name) changed after this build was made." -ForegroundColor Yellow
    Write-Host "         You are about to publish a stale build." -ForegroundColor Yellow
    Write-Host "         Rebuild with node App/build.mjs, or continue anyway." -ForegroundColor Yellow
    Write-Host ''
}

# ---------------------------------------------------------------------
# Label the deploy with the source it came from
# ---------------------------------------------------------------------

# Through Invoke-Git like every other call, so a warning git prints on the way cannot end the
# script either. What each returns is git's stdout alone.
$remoteUrl = "$(Invoke-Git -Arguments @('remote', 'get-url', 'origin') -In $repoRoot)".Trim()

$sourceCommit = "$(Invoke-Git -Arguments @('rev-parse', '--short', 'HEAD') -In $repoRoot)".Trim()
$dirty = Invoke-Git -Arguments @('status', '--porcelain') -In $repoRoot

if ([string]::IsNullOrWhiteSpace($dirty)) {
    $sourceLabel = $sourceCommit
} else {
    # Worth recording: the build may contain changes that are not in any commit.
    $sourceLabel = "$sourceCommit+dirty"
}

$commitMessage = "Deploy site from $sourceLabel"

Write-Host "Source: $sourceLabel"
Write-Host "Remote: $remoteUrl"
Write-Host ""

# ---------------------------------------------------------------------
# Assemble the branch in a scratch repository and force-push it
# ---------------------------------------------------------------------

$tempRepo = Join-Path $env:TEMP 'bitsorter-pages'

if (Test-Path $tempRepo) { Remove-Item -Recurse -Force $tempRepo }
New-Item -ItemType Directory -Path $tempRepo | Out-Null

try {
    Invoke-Git -Arguments @('init', '-b', $Branch, '--quiet') -In $tempRepo
    Invoke-Git -Arguments @('remote', 'add', 'origin', $remoteUrl) -In $tempRepo

    # Publish the bytes that were built, not a rewritten copy of them. With the
    # global core.autocrlf=true this machine has, git would normalise line endings
    # in index.html and the scripts on commit.
    Invoke-Git -Arguments @('config', 'core.autocrlf', 'false') -In $tempRepo

    Copy-Item -Path (Join-Path $sitePath '*') -Destination $tempRepo -Recurse -Force

    # Skips Jekyll entirely. Not strictly needed for this file set -- nothing here
    # starts with an underscore -- but it removes a build step and a class of surprise.
    New-Item -ItemType File -Path (Join-Path $tempRepo '.nojekyll') | Out-Null

    if (-not (Test-Path (Join-Path $tempRepo 'index.html'))) {
        throw "index.html is not at the root of $tempRepo. Pages would serve nothing."
    }

    Invoke-Git -Arguments @('add', '-A') -In $tempRepo
    Invoke-Git -Arguments @('commit', '-m', $commitMessage, '--quiet') -In $tempRepo

    $published = "$(Invoke-Git -Arguments @('rev-list', '--count', 'HEAD') -In $tempRepo)".Trim()
    if ($published -ne '1') {
        throw "Expected a single parentless commit on $Branch, found $published."
    }

    Write-Host "Pushing $Branch to origin (force)..." -ForegroundColor Cyan
    Invoke-Git -Arguments @('push', '--force', 'origin', $Branch) -In $tempRepo

    $fileCount = (Invoke-Git -Arguments @('ls-files') -In $tempRepo | Measure-Object -Line).Lines

    Write-Host ""
    Write-Host "Pushed $fileCount files to $Branch." -ForegroundColor Green

    $pagesUrl = Get-PagesUrl -RemoteUrl $remoteUrl
    if ($pagesUrl) {
        Write-Host "Live in a minute or two at $pagesUrl" -ForegroundColor Green
    }
}
finally {
    if ($KeepTemp) {
        Write-Host ""
        Write-Host "Scratch repository left at $tempRepo"
    } elseif (Test-Path $tempRepo) {
        Remove-Item -Recurse -Force $tempRepo
    }
}
