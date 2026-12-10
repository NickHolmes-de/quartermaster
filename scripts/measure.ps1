<#
.SYNOPSIS
Measures the published app's memory, its growth, its CPU and its garbage collections against its targets, printing
one summary line.

.DESCRIPTION
Serves docs/app-measuring.md "Measuring" and docs/brief.md "Runs on Its Own". Samples the running published app,
artifacts/publish/Mags.exe (or -Executable), for -Minutes minutes: its working set and private bytes at each
sample, and its processor time at the first and the last. Reports the peak and the average working set, with no target,
since voice's models load with the app (docs/voice.md "Loading Voice"), and the CPU as a share of one core over the whole time, against its
target: under 0.5 % of one core. The memory's growth is the other target.

Growth: the samples after the first -WarmupMinutes are cut into quarters, and the memory grows when the last quarter's
average is above the first's by more than 2 MB or 2 % of the first, whichever is larger, for the working set or the
private bytes. It needs 8 samples after the warm-up; with fewer it is not judged.

Garbage collections: the app writes its counts to its log every 5 minutes. The first and the last line written during
the measurement give the collections an hour of each generation between them, so that a line written as the app
started does not count its start-up. Gen 2's target is at most 6 an hour (docs/app-measuring.md "Measuring"), judged only when
the two lines are at least 10 minutes apart, so that one collection in a short run is not taken for 12 an hour.

The output holds no process id, path, name or other detail of the PC, so that it can be pasted into an issue.

Measures the app that runs. Start it first, and play with it running to measure it recording; with the game not
running it measures the app idle. -Launch starts the published app for the measurement and stops it after, which
measures it idle with no other setup; it waits for the log to say voice has loaded or failed before the first sample.
Changes nothing but that.

.EXAMPLE
pwsh scripts/measure.ps1 -Minutes 30
Samples the running published app for 30 minutes, as during a play session.

.EXAMPLE
pwsh scripts/measure.ps1 -Launch -Minutes 30
Starts the published app, measures it idle for 30 minutes with voice loaded, and stops it.

.EXAMPLE
pwsh scripts/measure.ps1 -Ui -Minutes 30
Samples the running published UI process, artifacts/publish/MagsUI.exe, as beside the game: show the overlay from the
tray's "Overlay" first, since the script can't tell what the UI shows. The UI's targets are those of
docs/app-measuring.md "The UI Executable": the memory's growth, after a warm-up of 5 minutes unless -WarmupMinutes
is given, the CPU under 0.5 % of one core, and a working set peak of at most 150 MB. Its collections are not read,
since it writes no log. -Launch is refused with -Ui, since only the background app shows the overlay.

.EXAMPLE
pwsh scripts/measure.ps1 -Id 1234 -Minutes 2 -WarmupMinutes 0.25
Measures another process by its id, as a dry run of the growth rule on a process that grows; its collections are not
read.

.NOTES
Exits 0 when every target is met, 1 when the CPU's, gen 2's or the UI's working set's is missed or the memory grows, and 2 when the app can't be measured: the
executable is not there, or it is not running and -Launch is not given.
#>
param(
    # How long to sample, in minutes.
    [ValidateRange(0.05, 600)]
    [double] $Minutes = 5,

    # The seconds between two samples of the memory.
    [ValidateRange(1, 600)]
    [int] $IntervalSeconds = 5,

    # The published executable to measure, relative to the repository's root unless absolute.
    [string] $Executable = 'artifacts/publish/Mags.exe',

    # Starts the executable for the measurement and stops it after, instead of measuring one already running.
    [switch] $Launch,

    # The minutes at the start whose samples the growth rule leaves out, so that the app's start is not counted as growth.
    [ValidateRange(0, 60)]
    [double] $WarmupMinutes = 2,

    # Measures the process with this id instead of the published app, as a dry run of the growth rule.
    [int] $Id = 0,

    # Measures the published UI process with the overlay shown instead of the background app.
    [switch] $Ui
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot

# The targets of docs/brief.md "Runs on Its Own": the CPU, gen 2's collections an hour, and the growth allowed.
$cpuTargetPercent = 0.5
$gen2TargetPerHour = 6
$growthAllowedMb = 2
$growthAllowedShare = 0.02
$growthMinimumSamples = 8

# The UI process's working set target with the overlay shown (docs/app-measuring.md "The UI Executable").
$uiWorkingSetTargetMb = 150

# The app's log, whose lines of garbage collections are read (docs/app-files.md "The App's Log").
$logPath = Join-Path $env:LOCALAPPDATA 'Mags/mags.log'
$collectionsPattern = '^(?<time>\S+) INFO Garbage collections: gen 0 (?<g0>\d+), gen 1 (?<g1>\d+), gen 2 (?<g2>\d+)$'

function Find-App {
    param([string] $AppPath)
    Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($AppPath)) -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $AppPath } |
        Select-Object -First 1
}

<#
.SYNOPSIS
The growth of one series of samples: the last quarter's average less the first's, the growth allowed, and whether it
is past it. Null when there are too few samples.
#>
function Measure-Growth {
    param([double[]] $Series)
    if ($Series.Count -lt $growthMinimumSamples) {
        return $null
    }
    $quarter = [int][Math]::Floor($Series.Count / 4)
    $first = ($Series[0..($quarter - 1)] | Measure-Object -Average).Average
    $last = ($Series[($Series.Count - $quarter)..($Series.Count - 1)] | Measure-Object -Average).Average
    $allowed = [Math]::Max($growthAllowedMb, $growthAllowedShare * $first)
    [pscustomobject]@{ Change = $last - $first; Allowed = $allowed; Grows = ($last - $first) -gt $allowed }
}

<#
.SYNOPSIS
The collections an hour of each generation between the app's log lines that bound the time measured, or null with
fewer than two.
#>
function Measure-CollectionRate {
    param([datetime] $Start, [datetime] $End)
    if (-not (Test-Path -LiteralPath $logPath)) {
        return $null
    }
    # The app holds its log open for writing, so it is read sharing write, as the wait for voice reads it.
    $stream = [IO.File]::Open($logPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    $reader = [IO.StreamReader]::new($stream)
    try {
        $lines = while ($null -ne ($text = $reader.ReadLine())) {
            if ($text -match $collectionsPattern) {
                [pscustomobject]@{
                    Time = [datetime]::Parse($Matches.time, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::AdjustToUniversal)
                    Counts = @([long]$Matches.g0, [long]$Matches.g1, [long]$Matches.g2)
                }
            }
        }
    }
    finally {
        $reader.Dispose()
    }
    # Only lines written while it was measured: a line before it may be the one the app writes as it starts, which
    # would count the start-up's collections.
    $during = @($lines | Where-Object { $_.Time -gt $Start -and $_.Time -le $End })
    if ($during.Count -lt 2) {
        return $null
    }
    $from = $during[0]
    $to = $during[-1]
    $hours = ($to.Time - $from.Time).TotalHours
    [pscustomobject]@{
        Minutes = ($to.Time - $from.Time).TotalMinutes
        PerHour = @(0..2 | ForEach-Object { ($to.Counts[$_] - $from.Counts[$_]) / $hours })
    }
}

<#
.SYNOPSIS
Whether the app's log, after its first $From bytes, says voice is ready or push-to-talk did not start.
#>
function Test-VoiceLoaded {
    param([long] $From)
    if (-not (Test-Path -LiteralPath $logPath)) {
        return $false
    }
    $stream = [IO.File]::Open($logPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    try {
        # A log rolled over since the launch is read from its start.
        $null = $stream.Seek($(if ($stream.Length -ge $From) { $From } else { 0 }), [IO.SeekOrigin]::Begin)
        $text = [IO.StreamReader]::new($stream).ReadToEnd()
    }
    finally {
        $stream.Dispose()
    }
    $text -match 'INFO Voice is ready|Push-to-talk did not start'
}

if ($Ui) {
    if ($Launch) {
        Write-Host 'measure FAILED: -Launch is refused with -Ui; show the overlay from the tray, then measure' -ForegroundColor Red
        exit 2
    }
    if (-not $PSBoundParameters.ContainsKey('Executable')) {
        $Executable = 'artifacts/publish/MagsUI.exe'
    }
    # The step as the overlay first draws over the game is left out of the growth (docs/app-measuring.md
    # "The UI Executable").
    if (-not $PSBoundParameters.ContainsKey('WarmupMinutes')) {
        $WarmupMinutes = 5
    }
}

$launched = $null
if ($Id -ne 0) {
    $app = Get-Process -Id $Id -ErrorAction SilentlyContinue
    if ($null -eq $app) {
        Write-Host 'measure FAILED: no process has that id' -ForegroundColor Red
        exit 2
    }
}
else {
    $path = [IO.Path]::GetFullPath($Executable, $root)
    if (-not (Test-Path -LiteralPath $path)) {
        Write-Host 'measure FAILED: the published executable is not there; run scripts/publish.ps1 first' -ForegroundColor Red
        exit 2
    }

    $app = Find-App $path
    if ($null -eq $app) {
        if (-not $Launch) {
            Write-Host 'measure FAILED: the published app is not running; start it, or give -Launch' -ForegroundColor Red
            exit 2
        }
        $logLength = if (Test-Path -LiteralPath $logPath) { (Get-Item -LiteralPath $logPath).Length } else { 0 }
        $launched = Start-Process -FilePath $path -PassThru -WindowStyle Hidden
        # Voice's models load with the app (docs/voice.md "Loading Voice"): the first sample waits for the log to say voice is ready or
        # failed, for at most 2 minutes, then 5 seconds more, so that the start-up burst is not counted.
        $loadWatch = [Diagnostics.Stopwatch]::StartNew()
        while ($loadWatch.Elapsed.TotalMinutes -lt 2 -and -not (Test-VoiceLoaded $logLength)) {
            Start-Sleep -Seconds 1
        }
        Start-Sleep -Seconds 5
        $app = $launched
    }
}

try {
    $workingSet = [Collections.Generic.List[double]]::new()
    $privateBytes = [Collections.Generic.List[double]]::new()
    $elapsed = [Collections.Generic.List[double]]::new()
    $app.Refresh()
    $cpuStart = $app.TotalProcessorTime
    $startedUtc = [datetime]::UtcNow
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $total = [TimeSpan]::FromMinutes($Minutes)
    do {
        $app.Refresh()
        if ($app.HasExited) {
            Write-Host 'measure FAILED: the app stopped while it was measured' -ForegroundColor Red
            exit 2
        }
        $elapsed.Add($watch.Elapsed.TotalMinutes)
        $workingSet.Add($app.WorkingSet64 / 1MB)
        $privateBytes.Add($app.PrivateMemorySize64 / 1MB)
        $left = $total - $watch.Elapsed
        if ($left -gt [TimeSpan]::Zero) {
            Start-Sleep -Milliseconds ([int][Math]::Min($IntervalSeconds * 1000, $left.TotalMilliseconds))
        }
    } while ($watch.Elapsed -lt $total)

    $app.Refresh()
    $endedUtc = [datetime]::UtcNow
    $wall = $watch.Elapsed.TotalSeconds
    $cpuSeconds = ($app.TotalProcessorTime - $cpuStart).TotalSeconds
    $cpuPercent = 100 * $cpuSeconds / $wall
    $peak = ($workingSet | Measure-Object -Maximum).Maximum
    $average = ($workingSet | Measure-Object -Average).Average

    $warm = @(0..($elapsed.Count - 1) | Where-Object { $elapsed[$_] -ge $WarmupMinutes })
    $workingSetGrowth = if ($warm.Count -gt 0) { Measure-Growth @($warm | ForEach-Object { $workingSet[$_] }) } else { $null }
    $privateGrowth = if ($warm.Count -gt 0) { Measure-Growth @($warm | ForEach-Object { $privateBytes[$_] }) } else { $null }
    $collections = if ($Id -eq 0 -and -not $Ui) { Measure-CollectionRate $startedUtc $endedUtc } else { $null }

    # The UI's CPU target is the background app's; it adds a working set target (docs/app-measuring.md
    # "The UI Executable").
    $cpuMet = $cpuPercent -lt $cpuTargetPercent
    $workingSetMet = -not $Ui -or $peak -le $uiWorkingSetTargetMb
    $grows = ($null -ne $workingSetGrowth -and $workingSetGrowth.Grows) -or ($null -ne $privateGrowth -and $privateGrowth.Grows)
    $gen2Judged = $null -ne $collections -and $collections.Minutes -ge 60 / $gen2TargetPerHour
    $gen2Met = -not $gen2Judged -or $collections.PerHour[2] -le $gen2TargetPerHour
    $ok = $cpuMet -and $gen2Met -and $workingSetMet -and -not $grows

    $inv = [Globalization.CultureInfo]::InvariantCulture
    $growthText = if ($null -eq $workingSetGrowth -or $null -eq $privateGrowth) {
        "Growth not judged: fewer than $growthMinimumSamples samples after the warm-up"
    }
    else {
        $verdict = if ($grows) { 'GROWS' } else { 'flat' }
        [string]::Format($inv, 'Growth, last quarter on first: working set {0:+0.0;-0.0} MB (allowed {1:F1}), private bytes {2:+0.0;-0.0} MB (allowed {3:F1}): {4}',
            $workingSetGrowth.Change, $workingSetGrowth.Allowed, $privateGrowth.Change, $privateGrowth.Allowed, $verdict)
    }
    $cpuText = [string]::Format($inv, 'CPU {0:F2} % of one core (target under {1} %: {2})', $cpuPercent, $cpuTargetPercent, $(if ($cpuMet) { 'met' } else { 'missed' }))
    $workingSetText = if ($Ui) {
        [string]::Format($inv, ' (target at most {0} MB: {1})', $uiWorkingSetTargetMb, $(if ($workingSetMet) { 'met' } else { 'missed' }))
    }
    else {
        ''
    }
    $collectionsText = if ($Ui) {
        'Collections not read: the UI writes no log'
    }
    elseif ($Id -ne 0) {
        'Collections not read for another process'
    }
    elseif ($null -eq $collections) {
        'Collections not judged: fewer than two lines of them in the log over the time measured'
    }
    else {
        $gen2Verdict = if (-not $gen2Judged) { "not judged under $(60 / $gen2TargetPerHour) min" } elseif ($gen2Met) { 'met' } else { 'missed' }
        [string]::Format($inv, 'Collections an hour: gen 0 {0:F1}, gen 1 {1:F1}, gen 2 {2:F1} (target at most {3}: {4}), over {5:F1} min',
            $collections.PerHour[0], $collections.PerHour[1], $collections.PerHour[2], $gen2TargetPerHour,
            $gen2Verdict, $collections.Minutes)
    }
    $line = [string]::Format($inv,
        'measure {0}{1}: {2:F1} min, {3} samples. Working set peak {4:F1} MB{5}, average {6:F1} MB. {7}. {8}. {9}',
        $(if ($ok) { 'ok' } else { 'MISSED' }), $(if ($Ui) { ' (UI)' } else { '' }), ($wall / 60), $workingSet.Count, $peak,
        $workingSetText, $average, $growthText, $cpuText, $collectionsText)
    if ($ok) {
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
