<#
.SYNOPSIS
Scans what is about to be committed or pushed for the developer's personal details.

.DESCRIPTION
Matches each pattern of the patterns file, case-insensitively, against the names and
contents of the files in git's index (the tracked files with their staged changes), the
author and committer git would record now, and the commits not yet pushed: their authors,
committers, messages and changes. Run before every commit and push (CLAUDE.md "Build and
Test", docs/security/README.md "The Privacy Scan").

The patterns file lives outside the repo, so that the patterns are never published. It
holds one regular expression per line; a blank line or one starting with # is skipped. A
finding is printed as where it is and the number of the pattern that matched, never the
matching text, so that the output repeats nothing it protects.

.EXAMPLE
pwsh scripts/check-privacy.ps1
Scans the index, the identity and the commits not yet pushed.

.EXAMPLE
pwsh scripts/check-privacy.ps1 -InstallHook
Makes the scan git's pre-commit hook in this clone.

.NOTES
Exits 0 when nothing is found, 1 on a finding or a hook it would not overwrite, 2 when it can't run.
#>
param(
    # The patterns file, instead of quartermaster/privacy-patterns.txt in the user's roaming application data.
    [string] $PatternFile = (Join-Path ([Environment]::GetFolderPath('ApplicationData')) 'quartermaster' 'privacy-patterns.txt'),
    # Installs the scan as git's pre-commit hook in this clone, then exits.
    [switch] $InstallHook
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot

if ($InstallHook) {
    $hooks = git -C $root rev-parse --git-path hooks
    if ($LASTEXITCODE -ne 0) { Write-Host "No git repository at $root" -ForegroundColor Red; exit 2 }
    $hook = Join-Path ([IO.Path]::GetFullPath($hooks, $root)) 'pre-commit'
    $text = "#!/bin/sh`n# Installed by scripts/check-privacy.ps1 -InstallHook.`nexec pwsh -NoProfile -File scripts/check-privacy.ps1`n"
    if ((Test-Path -LiteralPath $hook) -and [IO.File]::ReadAllText($hook) -ne $text) {
        Write-Host "A different pre-commit hook is already at $hook; it was left as it is." -ForegroundColor Red
        exit 1
    }
    New-Item -ItemType Directory -Force (Split-Path -Parent $hook) | Out-Null
    [IO.File]::WriteAllText($hook, $text, [Text.UTF8Encoding]::new($false))
    Write-Host "hook ok: $hook" -ForegroundColor Green
    exit 0
}

if (-not (Test-Path -LiteralPath $PatternFile)) { Write-Host "No patterns file at $PatternFile" -ForegroundColor Red; exit 2 }
$patterns = @(Get-Content -LiteralPath $PatternFile | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') })
if ($patterns.Count -eq 0) { Write-Host "The patterns file at $PatternFile holds no pattern." -ForegroundColor Red; exit 2 }
$regexes = @($patterns | ForEach-Object { [regex]::new($_, 'IgnoreCase') })
$findings = [Collections.Generic.List[string]]::new()

# Adds a finding for each pattern that matches any of the lines.
function Find([string] $where, [string[]] $lines) {
    for ($i = 0; $i -lt $regexes.Count; $i++) {
        if (@($lines | Where-Object { $regexes[$i].IsMatch($_) }).Count -gt 0) { $findings.Add("${where}: pattern $($i + 1)") }
    }
}

# The files in the index: their names by position, so that a name is never printed, and their contents with git grep.
$paths = @(git -C $root ls-files --cached)
for ($n = 0; $n -lt $paths.Count; $n++) { Find "the name of tracked file $($n + 1) (git ls-files)" @($paths[$n]) }
for ($i = 0; $i -lt $patterns.Count; $i++) {
    $matched = @(git -C $root grep --cached -I -n -i -P -e $patterns[$i] 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -gt 1) { Write-Host "git grep failed on pattern $($i + 1): $($matched | Select-Object -First 1)" -ForegroundColor Red; exit 2 }
    foreach ($line in $matched) {
        if ($line -match '^(.*?):(\d+):') { $findings.Add("$($Matches[1]):$($Matches[2]): pattern $($i + 1)") }
    }
}

# The identity git would record for a commit made now.
foreach ($name in 'GIT_AUTHOR_IDENT', 'GIT_COMMITTER_IDENT') {
    $ident = git -C $root var $name 2>$null
    if ($LASTEXITCODE -eq 0) { Find "the $($name.Split('_')[1].ToLowerInvariant()) git records now" @($ident) }
}

# The commits not yet on the upstream, or on origin/main, or every commit when neither exists.
$upstream = git -C $root rev-parse --abbrev-ref --symbolic-full-name '@{u}' 2>$null
if ($LASTEXITCODE -ne 0 -or -not $upstream) { $upstream = 'origin/main' }
git -C $root rev-parse --verify --quiet $upstream 2>$null | Out-Null
$range = if ($LASTEXITCODE -eq 0) { "$upstream..HEAD" } else { 'HEAD' }
git -C $root rev-parse --verify --quiet HEAD 2>$null | Out-Null
$commits = @(if ($LASTEXITCODE -eq 0) { git -C $root rev-list $range })
foreach ($commit in $commits) {
    $short = $commit.Substring(0, 7)
    Find "commit $short's author, committer or message" @(git -C $root show -s --format='%an%n%ae%n%cn%n%ce%n%B' $commit)
    $added = @(git -C $root show --format= --no-color --unified=0 $commit | Where-Object { $_.StartsWith('+') -and -not $_.StartsWith('+++') })
    Find "commit $short's changes" $added
}

$scanned = "$($paths.Count) files, $($commits.Count) unpushed commits, $($patterns.Count) patterns"
if ($findings.Count -gt 0) {
    $findings | ForEach-Object { Write-Host $_ -ForegroundColor Red }
    Write-Host "privacy FAILED: $($findings.Count) findings ($scanned)" -ForegroundColor Red
    exit 1
}
Write-Host "privacy ok: $scanned" -ForegroundColor Green
exit 0
