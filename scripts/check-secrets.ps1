<#
.SYNOPSIS
Scans the commits about to be pushed for secrets with gitleaks.

.DESCRIPTION
Scans the commits on the branch not yet on its upstream or, for a branch never pushed, not
yet on origin/main. gitleaks is a single executable at the version pinned below,
downloaded into artifacts/tools/ if absent and verified by its SHA-256 before it runs; it
is never committed. Its configuration is .gitleaks.toml.

.EXAMPLE
pwsh scripts/check-secrets.ps1
Scans the commits not yet pushed.

.EXAMPLE
pwsh scripts/check-secrets.ps1 -Range 'main..HEAD'
Scans the commits of a revision range.

.NOTES
Exits 0 when nothing is found, 1 on a finding or an error.
#>
param(
    # The git revision range to scan, instead of the commits not yet pushed.
    [string] $Range
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot

# To move to a newer version, take its Windows x64 zip's hash from the release's
# checksums file (https://github.com/gitleaks/gitleaks/releases).
$version = '8.30.1'
$sha256 = 'd29144deff3a68aa93ced33dddf84b7fdc26070add4aa0f4513094c8332afc4e'

$tools = Join-Path $root "artifacts/tools/gitleaks-$version"
$exe = Join-Path $tools 'gitleaks.exe'
if (-not (Test-Path $exe)) {
    New-Item -ItemType Directory -Force $tools | Out-Null
    $zip = Join-Path $tools 'gitleaks.zip'
    Invoke-WebRequest "https://github.com/gitleaks/gitleaks/releases/download/v$version/gitleaks_${version}_windows_x64.zip" -OutFile $zip
    $actual = (Get-FileHash $zip -Algorithm SHA256).Hash
    if ($actual -ne $sha256.ToUpperInvariant()) {
        Remove-Item $zip
        Write-Host "gitleaks $version's download has SHA-256 $actual, not the pinned $sha256." -ForegroundColor Red
        exit 1
    }
    Expand-Archive $zip -DestinationPath $tools -Force
    Remove-Item $zip
}

if (-not $Range) {
    $upstream = git -C $root rev-parse --abbrev-ref --symbolic-full-name '@{u}' 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $upstream) { $upstream = 'origin/main' }
    $Range = "$upstream..HEAD"
}

Write-Host "gitleaks $version over $Range"
& $exe git $root --log-opts="$Range" --config (Join-Path $root '.gitleaks.toml') --redact --no-banner
if ($LASTEXITCODE -ne 0) {
    Write-Host 'gitleaks found a secret or failed.' -ForegroundColor Red
    exit 1
}
exit 0
