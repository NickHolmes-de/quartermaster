<#
.SYNOPSIS
Extracts the game's default bindings from Data.p4k and writes the app's actions table.

.DESCRIPTION
Serves docs/bindings.md "The Tool" (ADR 0006). Runs src/Backend/Quartermaster.DefaultBindings, which reads
defaultProfile.xml and the English text out of the channel's Data.p4k, without unpacking the
archive and without writing to the game's folder, and writes
src/Backend/Quartermaster.Core/Game/Bindings/DefaultActions.g.cs. Run it after a patch that changes bindings,
then build, read the table's diff and commit it. Prints the tool's one line, or its error.

.EXAMPLE
pwsh scripts/extract-default-bindings.ps1
Extracts from the LIVE channel in the default install folder.

.EXAMPLE
pwsh scripts/extract-default-bindings.ps1 -GameFolder 'D:\Games\StarCitizen\PTU'
Extracts from another channel's folder, the one that holds Data.p4k.

.NOTES
Exits 0 when the table is written, 1 when the tool fails, 2 when the folder holds no Data.p4k.
#>
param(
    # The channel's folder, which holds Data.p4k and build_manifest.id.
    [string] $GameFolder = (Join-Path $env:ProgramFiles 'Roberts Space Industries' 'StarCitizen' 'LIVE'),

    # Where the table is written; the app's table in the repo when left out.
    [string] $TableFile
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src' 'Backend' 'Quartermaster.DefaultBindings' 'Quartermaster.DefaultBindings.csproj'
$table = if ($TableFile) { $TableFile } else { Join-Path $root 'src' 'Backend' 'Quartermaster.Core' 'Game' 'Bindings' 'DefaultActions.g.cs' }

if (-not (Test-Path -LiteralPath (Join-Path $GameFolder 'Data.p4k'))) {
    Write-Host "No Data.p4k in the folder given" -ForegroundColor Red
    exit 2
}

# Release, so that decompressing the profile and the text takes a moment, not seconds.
$output = @(dotnet run --project $project --configuration Release -- $GameFolder $table 2>&1 | ForEach-Object { "$_" })
$exit = $LASTEXITCODE
$output | Where-Object { $_.Trim() } | ForEach-Object { Write-Host $_.Replace($root.TrimEnd('\') + '\', '') }
if ($exit -ne 0) { exit 1 }
exit 0
