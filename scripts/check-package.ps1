<#
.SYNOPSIS
Scans packages for the developer's personal details, entry by entry.

.DESCRIPTION
Serves DEV-16 (docs/security/development.md "The Package"). A package is a zip archive, in which the privacy scan
would find nothing, so each package given is unpacked into a folder of its own under artifacts/scan/, and every
entry is scanned with check-privacy.ps1 -Path: its name and its contents, as check-privacy.ps1 reads them, with a
list of every entry's full name, so that a folder's name is scanned too. A package whose files don't all unpack fails. The
folder is deleted afterwards, whatever the result. pack.ps1 runs it over the full package of each release.

.EXAMPLE
pwsh scripts/check-package.ps1 -Path artifacts/releases/MagsApp-0.4.1-full.nupkg
Scans one package with the developer's patterns.

.EXAMPLE
pwsh scripts/check-package.ps1 -Path test.nupkg -PatternFile markers.txt
Scans a package with other patterns, such as a made-up marker's, to check the scan.

.NOTES
Exits 0 when nothing is found, 1 on a finding or a package that can't be unpacked, 2 when the scan can't run.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    # The packages to scan.
    [Parameter(Mandatory)]
    [string[]] $Path,
    # The patterns file, passed on to check-privacy.ps1; its default when not given.
    [string] $PatternFile
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$scanRoot = Join-Path $root 'artifacts/scan'

$exitCode = 0
foreach ($package in $Path) {
    $full = [IO.Path]::GetFullPath($package)
    $name = Split-Path -Leaf $full
    $folder = Join-Path $scanRoot ([IO.Path]::GetRandomFileName())
    try {
        try {
            New-Item -ItemType Directory -Force $folder | Out-Null
            $archive = [IO.Compression.ZipFile]::OpenRead($full)
            try {
                # Every entry's full name, folders included, so that a folder's name is scanned as a file's is.
                $names = @($archive.Entries | ForEach-Object { $_.FullName })
                $fileCount = @($archive.Entries | Where-Object { $_.Name }).Count
            }
            finally {
                $archive.Dispose()
            }
            $content = Join-Path $folder 'content'
            [IO.Compression.ZipFile]::ExtractToDirectory($full, $content)
            $namesFile = Join-Path $folder 'entry-names.txt'
            [IO.File]::WriteAllLines($namesFile, [string[]] $names)
        }
        catch {
            Write-Host "package FAILED: $name can't be unpacked: $($_.Exception.GetType().Name)" -ForegroundColor Red
            $exitCode = 1
            continue
        }

        $entries = @(Get-ChildItem $content -File -Recurse -Force | ForEach-Object { $_.FullName })
        if ($entries.Count -eq 0 -or $entries.Count -ne $fileCount) {
            Write-Host "package FAILED: $name holds $fileCount file(s), and $($entries.Count) were unpacked to scan" -ForegroundColor Red
            $exitCode = 1
            continue
        }
        $entries += $namesFile

        # In this process, so that the entries reach -Path as an array; the script's exit sets $LASTEXITCODE.
        $arguments = @{ Path = $entries }
        if ($PatternFile) { $arguments.PatternFile = $PatternFile }
        $scan = @(& (Join-Path $PSScriptRoot 'check-privacy.ps1') @arguments 6>&1 2>&1 | ForEach-Object { "$_" })
        $scanExit = $LASTEXITCODE
        if ($scanExit -eq 2) {
            $scan | ForEach-Object { Write-Host "  $_" }
            Write-Host "package FAILED: the privacy scan can't run" -ForegroundColor Red
            exit 2
        }
        if ($scanExit -ne 0) {
            # A finding names an entry by its position among those given, never by its name, which may be what matched.
            $scan | ForEach-Object { Write-Host "  $_" }
            Write-Host "package FAILED: $name did not pass the privacy scan, entry by entry" -ForegroundColor Red
            $exitCode = 1
            continue
        }
        Write-Host ("package ok: {0}, {1} file(s) and every entry's name" -f $name, $fileCount) -ForegroundColor Green
    }
    finally {
        if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    }
}
exit $exitCode
