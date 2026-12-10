<#
.SYNOPSIS
Analyses the scripts, builds the solution and runs its tests, printing only what needs reading.

.DESCRIPTION
Serves CLAUDE.md "Build and Test" and languages/powershell.md "Build and Test Command".
Runs PSScriptAnalyzer over the tracked scripts with PSScriptAnalyzerSettings.psd1, then
checks that every InternalsVisibleTo, in a project file or the code, names only
Mags.Tests (docs/app-wiring.md "The Projects") and that a project under src/UI/ references only projects under
src/Shared/ and one under src/Shared/ none, then fetches SQLite's pinned DLL with get-sqlite.ps1 (ADR 0031)
if absent and checks it, then builds Mags.slnx, then runs its tests. Prints
each finding, each wrong InternalsVisibleTo and each build error or warning once, with its
path from the repository; each failed test with its message and the stack frames in the
repository's code; and one summary line per step. A passing run prints five lines. Stops at
the first step that fails. Changes nothing but artifacts/tools/, where the DLL is downloaded.

.EXAMPLE
pwsh scripts/check.ps1
Analyses, builds and runs every test, Debug.

.EXAMPLE
pwsh scripts/check.ps1 -Configuration Release
Analyses, builds and tests Release.

.EXAMPLE
pwsh scripts/check.ps1 -NoTest
Analyses and builds only.

.EXAMPLE
pwsh scripts/check.ps1 -Class '*SchedulerTests*'
Runs the tests of matching classes. xUnit's filters take * at either end only.

.EXAMPLE
pwsh scripts/check.ps1 -Method '*RunDue*'
Runs the tests of matching methods.

.EXAMPLE
pwsh scripts/check.ps1 -Full
Prints every line of a failed test's output.

.NOTES
Exits 0 when the analyser, the boundaries, the DLL, the build and every test pass, 1 when one fails, 2 when the
analyser can't run: missing, or crashing twice on one script.
#>
param(
    # The build configuration.
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Debug',

    # Runs only the tests of classes matching this filter.
    [string] $Class,

    # Runs only the tests of methods matching this filter.
    [string] $Method,

    # Builds without running the tests.
    [switch] $NoTest,

    # Every line of a failed test's output, rather than its message and the repository's frames.
    [switch] $Full
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$rootPrefix = $root.TrimEnd('\') + '\'
$analyserVersion = '1.25.0'
$solution = 'Mags.slnx'
$testProject = 'Mags.Tests'

function Shorten([string] $line) {
    $line.Replace($rootPrefix, '') -replace '\s+\[[^\]]+\.csproj[^\]]*\]$', ''
}

Push-Location $root
try {
    $watch = [Diagnostics.Stopwatch]::StartNew()

    if (-not (Get-Module -ListAvailable -Name PSScriptAnalyzer | Where-Object { $_.Version -eq $analyserVersion })) {
        Write-Host "PSScriptAnalyzer $analyserVersion is missing: Install-PSResource PSScriptAnalyzer -Version $analyserVersion -Scope CurrentUser" -ForegroundColor Red
        exit 2
    }
    Import-Module PSScriptAnalyzer -RequiredVersion $analyserVersion

    $files = @(git ls-files '*.ps1' '*.psm1' '*.psd1')
    $findings = @()
    $crashed = @()
    foreach ($file in $files) {
        # The analyser itself sometimes crashes on a file it passes on the next run, so a crash
        # is retried once, said in yellow, and never counted as a finding in the script.
        $result = $null
        $failure = $null
        foreach ($try in 1, 2) {
            try {
                $result = @(Invoke-ScriptAnalyzer -Path (Join-Path $root $file) -Settings (Join-Path $root 'PSScriptAnalyzerSettings.psd1') -ErrorAction Stop)
                $failure = $null
                break
            }
            catch {
                $failure = $_.Exception.Message
                if ($try -eq 1) { Write-Host "  ${file}: the analyser crashed, retried: $failure" -ForegroundColor Yellow }
            }
        }
        if ($failure) { $crashed += "${file}: $failure"; continue }
        $findings += @($result | Select-Object -Property @{ Name = 'File'; Expression = { $file } }, Line, RuleName, Message)
    }
    $findings | ForEach-Object { Write-Host "  $($_.File):$($_.Line) $($_.RuleName): $($_.Message)" }
    $crashed | ForEach-Object { Write-Host "  $_" }
    if ($crashed.Count -gt 0) {
        Write-Host ("analysis FAILED: the analyser crashed twice on {0} of {1} scripts, {2} findings in the rest ({3:F0} s)" -f $crashed.Count, $files.Count, $findings.Count, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
        exit 2
    }
    if ($findings.Count -gt 0) {
        Write-Host ("analysis FAILED: {0} findings in {1} scripts ({2:F0} s)" -f $findings.Count, $files.Count, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
        exit 1
    }
    Write-Host ("analysis ok: {0} scripts ({1:F0} s)" -f $files.Count, $watch.Elapsed.TotalSeconds) -ForegroundColor Green

    # The boundaries between the app's projects (docs/app-wiring.md "The Projects"): InternalsVisibleTo names only
    # the test project, in a project file or as an assembly attribute in the code, so that no project of the app's
    # reaches into another.
    $watch.Restart()
    $projects = @(git ls-files '*.csproj')
    $grants = @()
    foreach ($project in $projects) {
        $xml = [xml] (Get-Content -Raw (Join-Path $root $project))
        foreach ($item in $xml.SelectNodes('//InternalsVisibleTo')) {
            $grants += [pscustomobject] @{ Where = $project; Friend = $item.GetAttribute('Include') }
        }
    }
    foreach ($hit in @(git ls-files '*.cs' | ForEach-Object { Join-Path $root $_ } | Select-String -Pattern 'InternalsVisibleTo\s*\(\s*"([^"]*)"')) {
        $grants += [pscustomobject] @{ Where = "$(Shorten $hit.Path):$($hit.LineNumber)"; Friend = $hit.Matches[0].Groups[1].Value }
    }
    $wrong = @($grants | Where-Object { $_.Friend -ne $testProject })
    $wrong | ForEach-Object { Write-Host "  $($_.Where): InternalsVisibleTo $($_.Friend), which is not $testProject" }

    # The UI's projects reference only the shared ones, and a shared project references none (docs/app-wiring.md
    # "The Projects"), so that the UI can't reach the backend's code. A file of the backend's taken in another way, as
    # a linked source or an assembly, is refused too.
    $crossings = @()
    foreach ($project in @($projects | Where-Object { $_ -like 'src/UI/*' -or $_ -like 'src/Shared/*' })) {
        $folder = Split-Path -Parent (Join-Path $root $project)
        $xml = [xml] (Get-Content -Raw (Join-Path $root $project))
        foreach ($item in $xml.SelectNodes('//ItemGroup/*[@Include]')) {
            $include = $item.GetAttribute('Include')
            if ($item.LocalName -ne 'ProjectReference' -and $include -notmatch '[\\/]') { continue }
            $target = [IO.Path]::GetFullPath((Join-Path $folder $include)).Replace($rootPrefix, '').Replace('\', '/')
            $refused = if ($item.LocalName -eq 'ProjectReference') {
                $project -like 'src/Shared/*' -or $target -notlike 'src/Shared/*'
            }
            else {
                $target -like 'src/Backend/*'
            }
            if ($refused) { $crossings += "  ${project}: $($item.LocalName) $target, which it may not" }
        }
    }
    $crossings | ForEach-Object { Write-Host $_ }

    if ($wrong.Count + $crossings.Count -gt 0) {
        Write-Host ("boundaries FAILED: {0} InternalsVisibleTo naming a project other than {1}, {2} references across the UI's boundary ({3:F0} s)" -f $wrong.Count, $testProject, $crossings.Count, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
        exit 1
    }
    Write-Host ("boundaries ok: {0} projects, InternalsVisibleTo only to {1}, the UI over the shared projects alone ({2:F0} s)" -f $projects.Count, $testProject, $watch.Elapsed.TotalSeconds) -ForegroundColor Green

    # SQLite's pinned DLL (ADR 0031), which Mags.Store copies into the build's output for the tests.
    $watch.Restart()
    try {
        $null = & (Join-Path $PSScriptRoot 'get-sqlite.ps1')
    }
    catch {
        Write-Host ("sqlite FAILED: the pinned sqlite3.dll can't be fetched: {0} ({1:F0} s)" -f $_.Exception.Message, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
        exit 1
    }
    Write-Host ("sqlite ok: the pinned sqlite3.dll ({0:F0} s)" -f $watch.Elapsed.TotalSeconds) -ForegroundColor Green

    $watch.Restart()
    $output = dotnet build $solution --configuration $Configuration --nologo --verbosity quiet -tl:off 2>&1
    $exit = $LASTEXITCODE
    $problems = @($output | ForEach-Object { "$_" } | Where-Object { $_ -match ': (error|warning) [A-Z]+\d+' } | Select-Object -Unique | ForEach-Object { Shorten $_ })
    $problems | ForEach-Object { Write-Host "  $_" }
    if ($exit -ne 0) {
        # A failure with no compiler line (a restore, a locked file): its own words.
        if ($problems.Count -eq 0) { $output | Select-Object -Last 15 | ForEach-Object { Write-Host "  $(Shorten "$_")" } }
        Write-Host ("build FAILED: {0} ({1}, {2:F0} s)" -f $solution, $Configuration, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
        exit 1
    }
    Write-Host ("build ok: {0} ({1}, {2:F0} s)" -f $solution, $Configuration, $watch.Elapsed.TotalSeconds) -ForegroundColor Green
    if ($NoTest) { exit 0 }

    $arguments = [Collections.Generic.List[string]]::new()
    if ($Class) { $arguments.AddRange([string[]] @('--filter-class', $Class)) }
    if ($Method) { $arguments.AddRange([string[]] @('--filter-method', $Method)) }
    $watch.Restart()
    $output = @(dotnet test --solution $solution --configuration $Configuration --no-build --nologo --verbosity quiet @arguments 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE

    # Each failed test: its "failed" line, then its indented message and stack. Frames
    # outside the repository's code are left out.
    $inFailure = $false
    foreach ($line in $output) {
        if ($line -match '^failed ') { $inFailure = $true; Write-Host (Shorten $line) -ForegroundColor Red; continue }
        if ($line -match '^\S') { $inFailure = $false }
        if (-not $inFailure) { continue }
        if (-not $Full -and $line -match '^\s+at ' -and -not $line.Contains($rootPrefix)) { continue }
        Write-Host "  $(Shorten $line)"
    }

    $summary = @{}
    foreach ($line in $output) {
        if ($line -match '^\s+(total|failed|succeeded|skipped):\s+(\d+)') { $summary[$Matches[1]] = [int] $Matches[2] }
    }
    if ($exit -eq 0) {
        Write-Host ("tests ok: {0} passed, {1} skipped ({2:F0} s)" -f $summary['succeeded'], $summary['skipped'], $watch.Elapsed.TotalSeconds) -ForegroundColor Green
        exit 0
    }
    # A run that failed with no failed test (a crash, a filter that matched nothing) prints its own words.
    if (-not $summary['failed']) { $output | Where-Object { $_.Trim() } | Select-Object -Last 15 | ForEach-Object { Write-Host "  $(Shorten $_)" } }
    Write-Host ("tests FAILED: {0} failed, {1} passed (exit {2}, {3:F0} s)" -f $summary['failed'], $summary['succeeded'], $exit, $watch.Elapsed.TotalSeconds) -ForegroundColor Red
    exit 1
}
finally {
    Pop-Location
}
