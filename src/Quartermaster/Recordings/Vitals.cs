using System.Globalization;
using System.Text;
using Quartermaster.Game.Telemetry;

namespace Quartermaster.Recordings;

/// <summary>
/// The character's vitals and surroundings, and the ship's hull and shields, followed through a capture for the
/// session's summary (docs/telemetry-recording.md "Summarising a Session"): each one's least and most, and the moments it
/// crossed a step, so that <c>player_now</c>'s bands are set from a recorded session and not guessed.
/// </summary>
internal sealed class Vitals
{
    /// <summary>A value at or above this is the game's <c>FLT_MAX</c>: no reading.</summary>
    private const double NoReading = 1e38;

    /// <summary>
    /// How far past a step's edge a value must go before the crossing counts, as a share of the step, so that a value
    /// that hovers at an edge, as the heart rate does, is not listed at every frame.
    /// </summary>
    private const double Hysteresis = 0.25;

    private readonly Dictionary<string, double> _numbers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _parts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _partPaths;
    private readonly Series[] _series;
    private bool _changed;

    public Vitals()
    {
        _series =
        [
            Share("health", Capture.HealthCurrent, Capture.HealthMax),
            Share("oxygen", Capture.OxygenCurrent, Capture.OxygenMax),
            Share("hunger", Capture.HungerCurrent, Capture.HungerMax),
            Share("thirst", Capture.ThirstCurrent, Capture.ThirstMax),
            new("body temperature", () => Number(Capture.BodyTemperature), 0.5, value => Format(value, "0.0", " °C")),
            new("heart rate", () => Number(Capture.HeartRate), 10, value => Format(value, "0", " bpm")),
            new("outside temperature", () => Number(Capture.ExternalTemperature), 10, value => Format(value, "0", " °C"), noReadingAtOrBelow: -273),
            new("hull", () => Number(Capture.Hull), 0.1, value => Format(value, "0.00", "")),
            new("shields", () => Number(Capture.Shields), 0.1, value => Format(value, "0.00", "")),
        ];

        // The parts each number is in, from the frame's root down, so that a missing part makes it unknown.
        _partPaths = Capture.VitalPaths.SelectMany(Ancestors).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Takes a change of a capture; one that is none of these numbers or their parts is ignored.</summary>
    public void Apply(CaptureRecord record)
    {
        if (Capture.VitalPaths.Contains(record.Path))
        {
            if (double.TryParse(record.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                _numbers[record.Path] = number;
            }
            else
            {
                _numbers.Remove(record.Path);
            }

            _changed = true;
        }
        else if (_partPaths.Contains(record.Path))
        {
            if (record.Value is null)
            {
                _parts.Remove(record.Path);
            }
            else
            {
                _parts.Add(record.Path);
            }

            _changed = true;
        }
    }

    /// <summary>
    /// Reads each one after the changes of one moment, so that a gauge's <c>current</c> and <c>max</c> sent together
    /// are read together, and adds a line to the timeline for each step crossed.
    /// </summary>
    /// <param name="seat">Seated, on foot or unknown, at <paramref name="time"/>.</param>
    public void Settle(DateTimeOffset time, string seat, Action<DateTimeOffset, string> add)
    {
        if (!_changed)
        {
            return;
        }

        _changed = false;
        foreach (var series in _series)
        {
            series.Observe(series.Value(), time, seat, add);
        }
    }

    /// <summary>The section of each one's least and most over the session.</summary>
    public void Render(StringBuilder text, DateTimeOffset start)
    {
        foreach (var series in _series)
        {
            text.AppendLine(series.Range(start));
        }
    }

    /// <summary>
    /// A number's value now: as sent, 0 when it is missing inside a part that is sent, as protobuf leaves out a default,
    /// and unknown when its part is not sent or the game gave <c>FLT_MAX</c>.
    /// </summary>
    private double? Number(string path)
    {
        if (!Ancestors(path).All(_parts.Contains))
        {
            return null;
        }

        var value = _numbers.GetValueOrDefault(path);
        return double.IsFinite(value) && Math.Abs(value) < NoReading ? value : null;
    }

    private Series Share(string name, string current, string max) =>
        new(
            name,
            () => Number(max) is > 0 and var whole && Number(current) is { } now ? now / whole : null,
            0.1,
            value => Format(value, "0.00", ""));

    /// <summary>The paths of the messages a field is in, from the frame's root down: <c>actor</c>, <c>actor.vitals</c>.</summary>
    private static IEnumerable<string> Ancestors(string path)
    {
        for (var dot = path.IndexOf('.', StringComparison.Ordinal); dot >= 0; dot = path.IndexOf('.', dot + 1))
        {
            yield return path[..dot];
        }
    }

    private static string Format(double value, string format, string unit) =>
        value.ToString(format, CultureInfo.InvariantCulture) + unit;

    /// <summary>One value followed through the session, with its step and its least and most.</summary>
    private sealed class Series(string name, Func<double?> value, double step, Func<double, string> format, double? noReadingAtOrBelow = null)
    {
        private int? _step;
        private bool _noReading;
        private bool _noReadingSeen;
        private (double Value, DateTimeOffset Time, string Seat)? _least;
        private (double Value, DateTimeOffset Time, string Seat)? _most;

        public Func<double?> Value { get; } = value;

        public void Observe(double? now, DateTimeOffset time, string seat, Action<DateTimeOffset, string> add)
        {
            if (now <= noReadingAtOrBelow)
            {
                if (!_noReading && _step is not null)
                {
                    add(time, $"step: {name} no reading; {seat}");
                }

                _noReading = true;
                _noReadingSeen = true;
                _step = null;
                return;
            }

            if (now is not { } reading)
            {
                _noReading = false;
                _step = null;
                return;
            }

            if (_least is null || reading < _least.Value.Value)
            {
                _least = (reading, time, seat);
            }

            if (_most is null || reading > _most.Value.Value)
            {
                _most = (reading, time, seat);
            }

            if (_noReading)
            {
                add(time, $"step: {name} {format(reading)}, a reading again; {seat}");
                _noReading = false;
                _step = Step(reading, 0);
                return;
            }

            // A crossing counts once the value is a quarter of a step past the edge.
            var up = Step(reading, -Hysteresis);
            var down = Step(reading, Hysteresis);
            if (_step is not { } last)
            {
                _step = Step(reading, 0);
            }
            else if (up > last)
            {
                _step = up;
                add(time, $"step: {name} {format(reading)}, up past {format(up * step)}; {seat}");
            }
            else if (down < last)
            {
                _step = down;
                add(time, $"step: {name} {format(reading)}, down past {format((down + 1) * step)}; {seat}");
            }
        }

        public string Range(DateTimeOffset start)
        {
            var noReading = _noReadingSeen ? "; no reading at times" : "";
            if (_least is not { } least || _most is not { } most)
            {
                return $"- {name}: {(_noReadingSeen ? "no reading" : "not recorded")}";
            }

            return $"- {name}: least {format(least.Value)} at {SessionSummary.Offset(least.Time - start)}, {least.Seat}; most {format(most.Value)} at {SessionSummary.Offset(most.Time - start)}, {most.Seat}{noReading}";
        }

        /// <summary>The step a value is in, with the value moved by <paramref name="shift"/> steps first.</summary>
        private int Step(double reading, double shift) => (int)Math.Floor((reading / step) + shift + 1e-9);
    }
}
