<#
.SYNOPSIS
Publishes the app as one NativeAOT executable for win-x64, printing only what needs reading.

.DESCRIPTION
Serves CLAUDE.md "Build and Test", ADR 0001 and the conventions' `publish` and `version-stamp` extras.
Runs dotnet publish on src/Quartermaster with NativeAOT into artifacts/publish/ (or -Output), which it
empties first so that nothing of an earlier publish stays. The version is the one Directory.Build.props
stamps: <Version> and the commit, with .dirty after it for uncommitted changes to tracked files. The
documentation files stay out of the output (Directory.Build.props), and so do the symbols, so that the
output is the one executable. Fails on any warning, the AOT and trim ones included, since a warning there
means the executable may not run. Then scans the executable with check-privacy.ps1 -Path, and fails when the
scan finds a detail of the developer's or can't run, so that a published executable is one that passed it
(DEV-6). Prints one summary line when it passes. Changes only the output folder.

.EXAMPLE
pwsh scripts/publish.ps1
Publishes to artifacts/publish/.

.EXAMPLE
pwsh scripts/publish.ps1 -Output C:\Temp\quartermaster
Publishes to another folder, which is emptied first.

.NOTES
Exits 0 when the executable was published without a warning and passed the privacy scan, 1 when the publish
failed or warned or the scan found something or could not run, 2 when the
C++ build tools NativeAOT links with are missing ("Desktop development with C++" in Visual Studio's installer).
#>
param(
    # The folder to publish into, relative to the repository's root unless absolute. It is emptied first.
    [string] $Output = 'artifacts/publish'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$rootPrefix = $root.TrimEnd('\') + '\'
$project = 'src/Quartermaster/Quartermaster.csproj'
$folder = [IO.Path]::GetFullPath($Output, $root)

function Shorten([string] $line) {
    $line.Replace($rootPrefix, '') -replace '\s+\[[^\]]+\.csproj[^\]]*\]$', ''
}

Push-Location $root
try {
    $watch = [Diagnostics.Stopwatch]::StartNew()

    # A folder that is not under the repository's artifacts is never emptied, so that a wrong -Output
    # can't delete anything else.
    $artifacts = [IO.Path]::GetFullPath('artifacts', $root).TrimEnd('\') + '\'
    if (-not $folder.StartsWith($artifacts, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path $folder) -and @(Get-ChildItem $folder -Force).Count -gt 0) {
        Write-Host "publish FAILED: $folder is not empty and is not under artifacts/, so it is not emptied" -ForegroundColor Red
        exit 1
    }
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }

    $log = @(dotnet publish $project --configuration Release --runtime win-x64 --output $folder --nologo --verbosity quiet -tl:off -p:DebugType=none -p:DebugSymbols=false 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    $problems = @($log | Where-Object { $_ -match '(error|warning)( [A-Z]+\d+)?:' -or $_ -match '\b(error|warning) [A-Z]+\d+' } | Select-Object -Unique | ForEach-Object { Shorten $_ })
    $problems | ForEach-Object { Write-Host "  $_" }

    if ($exit -ne 0 -and ($log -match 'linker not found|vswhere|Platform linker')) {
        Write-Host 'publish FAILED: the C++ build tools are missing: install "Desktop development with C++" in the Visual Studio installer' -ForegroundColor Red
        exit 2
    }
    if ($exit -ne 0) {
        if ($problems.Count -eq 0) { $log | Select-Object -Last 15 | ForEach-Object { Write-Host "  $(Shorten $_)" } }
        Write-Host ("publish FAILED: {0} ({1:F0} s)" -f $project, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
        exit 1
    }
    if ($problems.Count -gt 0) {
        Write-Host ("publish FAILED: {0} warnings ({1:F0} s)" -f $problems.Count, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
        exit 1
    }

    # NativeAOT writes its native symbols beside the executable whatever DebugType says.
    Get-ChildItem $folder -Filter *.pdb | Remove-Item -Force
    $files = @(Get-ChildItem $folder -File)
    $exe = Join-Path $folder 'Quartermaster.exe'
    if (-not (Test-Path $exe)) {
        Write-Host "publish FAILED: $exe was not produced" -ForegroundColor Red
        exit 1
    }
    # DEV-6: the executable is scanned for the developer's details before it can be shared, so that a path the
    # build's PathMap misses (DEV-5) is still caught.
    $scan = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'check-privacy.ps1') -Path $exe 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $scan | ForEach-Object { Write-Host "  $_" }
        Write-Host "publish FAILED: the executable did not pass the privacy scan, so it must not be shared" -ForegroundColor Red
        exit 1
    }
    $version = (Get-Item $exe).VersionInfo.ProductVersion
    Write-Host ("publish ok: {0}, {1} file(s), {2:F1} MB, version {3} ({4:F0} s)" -f $Output, $files.Count, ((Get-Item $exe).Length / 1MB), $version, $watch.Elapsed.TotalSeconds) -ForegroundColor Green
    exit 0
}
finally {
    Pop-Location
}
