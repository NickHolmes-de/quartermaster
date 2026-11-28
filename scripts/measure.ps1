<#
.SYNOPSIS
Measures the published app's working set and CPU against its targets, printing one summary line.

.DESCRIPTION
Serves docs/app.md "Measuring" and docs/brief.md "Runs on Its Own". Samples the running published app,
artifacts/publish/Quartermaster.exe (or -Executable), for -Minutes minutes: its working set at each sample, and its
processor time at the first and the last. Reports the peak and the average working set, and the CPU as a share of one
core over the whole time, against the targets: under 30 MB working set, and under 0.5 % of one core. The output holds
no process id, path, name or other detail of the PC, so that it can be pasted into an issue.

Measures the app that runs. Start it first, and play with it running to measure it recording; with the game not
running it measures the app idle. -Launch starts the published app for the measurement and stops it after, which
measures it idle with no other setup. Changes nothing but that.

.EXAMPLE
pwsh scripts/measure.ps1 -Minutes 30
Samples the running published app for 30 minutes, as during a play session.

.EXAMPLE
pwsh scripts/measure.ps1 -Launch -Minutes 1
Starts the published app, measures it idle for a minute, and stops it.

.NOTES
Exits 0 when both targets are met, 1 when one is missed, and 2 when the app can't be measured: the executable is not
there, or it is not running and -Launch is not given.
#>
param(
    # How long to sample, in minutes.
    [ValidateRange(0.05, 600)]
    [double] $Minutes = 5,

    # The seconds between two samples of the working set.
    [ValidateRange(1, 600)]
    [int] $IntervalSeconds = 5,

    # The published executable to measure, relative to the repository's root unless absolute.
    [string] $Executable = 'artifacts/publish/Quartermaster.exe',

    # Starts the executable for the measurement and stops it after, instead of measuring one already running.
    [switch] $Launch
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot

# The targets of docs/brief.md "Runs on Its Own", without voice.
$workingSetTargetMb = 30
$cpuTargetPercent = 0.5

$path = [IO.Path]::GetFullPath($Executable, $root)
if (-not (Test-Path -LiteralPath $path)) {
    Write-Host 'measure FAILED: the published executable is not there; run scripts/publish.ps1 first' -ForegroundColor Red
    exit 2
}

function Find-App {
    Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($path)) -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $path } |
        Select-Object -First 1
}

$launched = $null
$app = Find-App
if ($null -eq $app) {
    if (-not $Launch) {
        Write-Host 'measure FAILED: the published app is not running; start it, or give -Launch' -ForegroundColor Red
        exit 2
    }
    $launched = Start-Process -FilePath $path -PassThru -WindowStyle Hidden
    # Time to start its dispatcher and tray before the first sample, so that the start-up burst is not counted.
    Start-Sleep -Seconds 5
    $app = $launched
}

try {
    $samples = [Collections.Generic.List[double]]::new()
    $app.Refresh()
    $cpuStart = $app.TotalProcessorTime
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $total = [TimeSpan]::FromMinutes($Minutes)
    do {
        $app.Refresh()
        if ($app.HasExited) {
            Write-Host 'measure FAILED: the app stopped while it was measured' -ForegroundColor Red
            exit 2
        }
        $samples.Add($app.WorkingSet64 / 1MB)
        $left = $total - $watch.Elapsed
        if ($left -gt [TimeSpan]::Zero) {
            Start-Sleep -Milliseconds ([int][Math]::Min($IntervalSeconds * 1000, $left.TotalMilliseconds))
        }
    } while ($watch.Elapsed -lt $total)

    $app.Refresh()
    $wall = $watch.Elapsed.TotalSeconds
    $cpuSeconds = ($app.TotalProcessorTime - $cpuStart).TotalSeconds
    $cpuPercent = 100 * $cpuSeconds / $wall
    $peak = ($samples | Measure-Object -Maximum).Maximum
    $average = ($samples | Measure-Object -Average).Average

    $workingSetMet = $peak -lt $workingSetTargetMb
    $cpuMet = $cpuPercent -lt $cpuTargetPercent
    $verdict = if ($workingSetMet -and $cpuMet) { 'ok' } else { 'MISSED' }
    $workingSetVerdict = if ($workingSetMet) { 'met' } else { 'missed' }
    $cpuVerdict = if ($cpuMet) { 'met' } else { 'missed' }
    $minutesMeasured = $wall / 60
    $format = 'measure {0}: {1:F1} min, {2} samples. Working set peak {3:F1} MB, average {4:F1} MB (target under {5} MB: {6}). CPU {7:F2} % of one core (target under {8} %: {9})'
    $line = $format -f $verdict, $minutesMeasured, $samples.Count, $peak, $average, $workingSetTargetMb, $workingSetVerdict, $cpuPercent, $cpuTargetPercent, $cpuVerdict
    if ($workingSetMet -and $cpuMet) {
        Write-Host $line -ForegroundColor Green
        exit 0
    }
    Write-Host $line -ForegroundColor Red
    exit 1
}
finally {
    if ($null -ne $launched -and -not $launched.HasExited) {
        Stop-Process -Id $launched.Id -Force
    }
}
