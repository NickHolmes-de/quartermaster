using System.Globalization;
using System.Text;
using Quartermaster.Game.GameLog;
using Quartermaster.Game.Telemetry;
using Quartermaster.Ledger;

namespace Quartermaster.Recordings;

/// <summary>
/// Sums up a recorded play session as a timeline without personal data (docs/telemetry-recording.md "Summarising a
/// Session"), from a telemetry capture and a <c>Game.log</c>, so that the ledger's design can be done from it
/// and never from the raw recording. Times are since the session started: the first join of a server, else the
/// first thing recorded. A balance is shown only as the amount of each change.
/// </summary>
internal sealed class SessionSummary
{
    /// <summary>How far around a balance change a telemetry change counts as part of its context.</summary>
    public static readonly TimeSpan ContextWindow = TimeSpan.FromSeconds(2);

    /// <summary>The most changed fields listed for one balance change.</summary>
    public const int MaxContextFields = 12;

    private const int FuelSteps = 10;

    private readonly Placeholders _placeholders = new();
    private readonly GameLogParser _parser = new();
    private readonly Vitals _vitals = new();
    private readonly List<(DateTimeOffset Time, string Text)> _timeline = [];
    private readonly List<(DateTimeOffset Time, string Phase)> _phases = [];

    private decimal? _balance;
    private string? _locomotion;
    private string? _class;
    private bool _vehicle;
    private double? _hydrogen;
    private double? _quantum;
    private int? _hydrogenStep;
    private int? _quantumStep;
    private string? _quantumState;
    private string _armistice = "unknown";
    private string _monitored = "unknown";

    private int _balanceChanges;
    private int _logEvents;
    private int _logUnrecognised;
    private int _logNoTime;

    /// <summary>Builds the summary text from the log's lines as strings. Either source may be null, but not both.</summary>
    public static string Build(CaptureContent? capture, IEnumerable<string>? logLines) =>
        BuildFromReader(capture, logLines is null ? null : feed =>
        {
            foreach (var line in logLines)
            {
                feed(line);
            }
        });

    /// <summary>
    /// Builds the summary text, with the log's lines handed on as spans by <paramref name="readLog"/>, as
    /// <see cref="GameLogReader"/> hands them on, so that no line becomes a string. Either source may be null, but
    /// not both.
    /// </summary>
    public static string BuildFromReader(CaptureContent? capture, Action<GameLogReader.LineHandler>? readLog)
    {
        var summary = new SessionSummary();
        return summary.Run(capture, readLog);
    }

    private string Run(CaptureContent? capture, Action<GameLogReader.LineHandler>? readLog)
    {
        var telemetry = new List<(DateTimeOffset Time, CaptureRecord Record)>();
        if (capture is not null)
        {
            telemetry.AddRange(capture.Records.Select(record => (capture.Started + record.Elapsed, record)));
        }

        var log = new List<LoggedLine>();
        readLog?.Invoke(line => ReadLogLine(line, log));

        if (telemetry.Count == 0 && log.Count == 0)
        {
            throw new InvalidDataException("There is nothing to summarise: no telemetry change and no Game.log event.");
        }

        var candidates = telemetry.Select(item => item.Time).Concat(log.Select(entry => entry.Event.Time)).Min();
        var start = log.Any(entry => entry.Event.Kind == GameLogKind.JoinedServer)
            ? log.First(entry => entry.Event.Kind == GameLogKind.JoinedServer).Event.Time
            : candidates;

        // Telemetry before the log at the same time; OrderBy is stable.
        var moments = telemetry.Select(item => (item.Time, Item: (Moment)item.Record))
            .Concat(log.Select(entry => (entry.Event.Time, Item: (Moment)entry)))
            .OrderBy(moment => moment.Time)
            .ToList();
        DateTimeOffset? current = null;
        foreach (var (time, item) in moments)
        {
            // The vitals are read once a moment's changes are all in, with the seat of that moment.
            if (current is { } last && last != time)
            {
                SettleVitals(last);
            }

            current = time;
            switch (item)
            {
                case CaptureRecord record:
                    Apply(record, time, telemetry);
                    break;
                case LoggedLine entry:
                    Apply(entry.Event, entry.Detail, time);
                    break;
            }
        }

        if (current is { } end)
        {
            SettleVitals(end);
        }

        return Render(start, capture, telemetry.Count > 0 ? telemetry[^1].Time : null);
    }

    private void ReadLogLine(ReadOnlySpan<char> line, List<LoggedLine> events)
    {
        if (line.Length > GameLogReader.LongestLine)
        {
            return;
        }

        switch (_parser.Parse(line, out var parsed))
        {
            case ParsedLine.NoEvent:
                _logEvents++;
                break;
            case ParsedLine.Event:
                _logEvents++;
                events.Add(new LoggedLine(parsed, LogLineDescriber.Describe(parsed, line, _placeholders)));
                break;
            case ParsedLine.Unrecognised:
                _logUnrecognised++;
                break;
            case ParsedLine.NoTime:
                _logNoTime++;
                break;
        }
    }

    private void SettleVitals(DateTimeOffset time) => _vitals.Settle(time, _locomotion ?? "seat unknown", Add);

    private void Apply(CaptureRecord record, DateTimeOffset time, List<(DateTimeOffset Time, CaptureRecord Record)> all)
    {
        _vitals.Apply(record);
        switch (record.Path)
        {
            case Capture.Balance:
                // A missing value clears the baseline, so that the next value only sets it again and the whole
                // balance is never shown as a change.
                var amount = Decimal(record.Value);
                if (_balance is { } before && amount is { } now && now != before)
                {
                    _balanceChanges++;
                    var delta = now - before;
                    Add(time, $"balance {(delta > 0 ? "+" : "")}{delta.ToString(CultureInfo.InvariantCulture)} aUEC; {Context()}; {Fuel()}{ChangedAround(time, all)}");
                }

                _balance = amount;
                break;
            case Capture.Locomotion:
                var seat = record.Value is null ? null : Seat(record.Value);
                if (seat != _locomotion && seat is not null)
                {
                    Add(time, $"player {seat}");
                }

                _locomotion = seat;
                break;
            case Capture.Vehicle:
                _vehicle = record.Value is not null;
                break;
            case Capture.ClassName:
                if (record.Value != _class && record.Value is not null)
                {
                    Add(time, $"ship class {record.Value}");
                }

                _class = record.Value;
                break;
            case Capture.HydrogenFuel:
                _hydrogen = FuelValue(record.Value);
                Step(time, "hydrogen", _hydrogen, ref _hydrogenStep);
                break;
            case Capture.QuantumFuel:
                _quantum = FuelValue(record.Value);
                Step(time, "quantum", _quantum, ref _quantumStep);
                break;
            case Capture.QuantumState:
                QuantumTravel(time, record.Value);
                break;
        }
    }

    private void Apply(GameLogEvent logEvent, string detail, DateTimeOffset time)
    {
        switch (logEvent.Kind)
        {
            case GameLogKind.LoadingScreenOpened or GameLogKind.JoinedServer or GameLogKind.LeftServer:
                Phase(time, "loading");
                break;
            case GameLogKind.MenuReady:
                Phase(time, "menu");
                break;
            case GameLogKind.InGame:
                Phase(time, "in game");
                break;
        }

        switch (logEvent.Kind)
        {
            case GameLogKind.ArmisticeEntered:
                _armistice = "inside";
                break;
            case GameLogKind.ArmisticeLeft:
                _armistice = "outside";
                break;
            case GameLogKind.MonitoredSpaceEntered:
                _monitored = "inside";
                break;
            case GameLogKind.MonitoredSpaceLeft:
                _monitored = "outside";
                break;
        }

        var zone = logEvent.Kind is GameLogKind.ArmisticeEntered or GameLogKind.ArmisticeLeft or GameLogKind.MonitoredSpaceEntered or GameLogKind.MonitoredSpaceLeft
            or GameLogKind.QuantumArrived;
        Add(time, $"log: {detail}{(zone ? "; " + Fuel() : "")}");
    }

    private void Phase(DateTimeOffset time, string phase)
    {
        if (_phases.Count == 0 || _phases[^1].Phase != phase)
        {
            _phases.Add((time, phase));
        }
    }

    private void QuantumTravel(DateTimeOffset time, string? state)
    {
        var travelling = state is not null && state.EndsWith("TRAVELING", StringComparison.Ordinal);
        var was = _quantumState is not null && _quantumState.EndsWith("TRAVELING", StringComparison.Ordinal);
        _quantumState = state;
        if (travelling != was)
        {
            Add(time, $"quantum travel {(travelling ? "started" : "ended")}; {Fuel()}");
        }
    }

    private void Step(DateTimeOffset time, string tank, double? value, ref int? step)
    {
        int? now = value is { } fuel ? Math.Clamp((int)Math.Floor((fuel * FuelSteps) + 1e-9), 0, FuelSteps) : null;
        if (now is not null && step is not null && now != step)
        {
            Add(time, $"fuel step: {tank} {value:0.00}, a tenth of the tank {(now > step ? "up" : "down")}");
        }

        step = now;
    }

    private string Context()
    {
        var seat = _locomotion ?? "unknown";
        return $"{seat}, ship {_class ?? "none"}, armistice zone {_armistice}, monitored space {_monitored}";
    }

    private string Fuel() =>
        string.Create(CultureInfo.InvariantCulture, $"fuel hydrogen {Fraction(_hydrogen)}, quantum {Fraction(_quantum)}");

    private static string Fraction(double? value) =>
        value is { } fuel ? fuel.ToString("0.00", CultureInfo.InvariantCulture) : "unknown";

    /// <summary>
    /// The fields that changed around a balance change, other than the numbers: the balance and the fuels are shown
    /// apart, and the vitals change in almost every frame.
    /// </summary>
    private static string ChangedAround(DateTimeOffset time, List<(DateTimeOffset Time, CaptureRecord Record)> all)
    {
        var changed = all
            .Where(item => (item.Time - time).Duration() <= ContextWindow
                && !Capture.NumericPaths.Contains(item.Record.Path))
            .Select(item => item.Record.Value is null ? $"{item.Record.Path} missing" : $"{item.Record.Path}={item.Record.Value}")
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (changed.Count == 0)
        {
            return "; no other field changed";
        }

        var shown = string.Join(", ", changed.Take(MaxContextFields));
        return $"; changed within {ContextWindow.TotalSeconds:0} s: {shown}{(changed.Count > MaxContextFields ? $", and {changed.Count - MaxContextFields} more" : "")}";
    }

    private void Add(DateTimeOffset time, string text) => _timeline.Add((time, text));

    private static string? Seat(string value) =>
        value.Contains(Seats.Seated, StringComparison.Ordinal) ? "seated"
        : value.Contains(Seats.OnFoot, StringComparison.Ordinal) ? "on foot"
        : null;

    private static decimal? Decimal(string? value) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>A fuel as a fraction, or null for a missing one or one out of range, which the game uses for none.</summary>
    private double? FuelValue(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number) && number < 1e38
            ? number
            : _vehicle ? 0 : null;

    private string Render(DateTimeOffset start, CaptureContent? capture, DateTimeOffset? lastTelemetry)
    {
        var text = new StringBuilder();
        var invariant = CultureInfo.InvariantCulture;
        text.AppendLine("# Session summary");
        text.AppendLine();
        text.AppendLine("No personal data: every identifier, name and address is a placeholder, and the balance is shown only as the amount of each change. Times are since the session started.");
        text.AppendLine();
        text.AppendLine("## Sources");
        text.AppendLine();
        text.AppendLine(capture is null
            ? "- telemetry: none"
            : string.Create(invariant, $"- telemetry: {capture.Records.Count} changes over {(lastTelemetry - capture.Started)?.TotalSeconds ?? 0:0} s, {_balanceChanges} of the balance, {capture.BadLines} lines unreadable"));
        text.AppendLine(string.Create(invariant, $"- Game.log: {_logEvents} events, {_logUnrecognised} lines of no known kind (not listed), {_logNoTime} lines without a time"));
        text.AppendLine();
        text.AppendLine("## Phases");
        text.AppendLine();
        if (_phases.Count == 0)
        {
            text.AppendLine("None: no Game.log.");
        }

        var end = _timeline.Count > 0 ? _timeline.Max(item => item.Time) : start;
        for (var i = 0; i < _phases.Count; i++)
        {
            var until = i + 1 < _phases.Count ? _phases[i + 1].Time : end;
            text.AppendLine(string.Create(invariant, $"- {Offset(_phases[i].Time - start)}  {_phases[i].Phase}, {Math.Max(0, (until - _phases[i].Time).TotalSeconds):0} s"));
        }

        text.AppendLine();
        text.AppendLine("## Vitals and Surroundings");
        text.AppendLine();
        if (capture is null)
        {
            text.AppendLine("None: no telemetry.");
        }
        else
        {
            text.AppendLine("Shares are of the whole gauge. A step crossed is in the timeline once the value is a quarter of a step past the edge.");
            text.AppendLine();
            _vitals.Render(text, start);
        }

        text.AppendLine();
        text.AppendLine("## Timeline");
        text.AppendLine();
        foreach (var (time, line) in _timeline.OrderBy(item => item.Time))
        {
            text.AppendLine($"- {Offset(time - start)}  {line}");
        }

        return text.ToString();
    }

    /// <summary>A recognised line of the log, with its description without personal data.</summary>
    private sealed record LoggedLine(GameLogEvent Event, string Detail);

    /// <summary>One moment of the merged timeline: a telemetry change or a line of the log.</summary>
    private union Moment(CaptureRecord, LoggedLine);

    /// <summary>A time since the start, <c>+00:12:03.4</c>; before the start it is <c>-</c>.</summary>
    internal static string Offset(TimeSpan span)
    {
        var abs = span.Duration();
        return string.Create(CultureInfo.InvariantCulture, $"{(span < TimeSpan.Zero ? '-' : '+')}{(int)abs.TotalHours:00}:{abs.Minutes:00}:{abs.Seconds:00}.{abs.Milliseconds / 100}");
    }
}
