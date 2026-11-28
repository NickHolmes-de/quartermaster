using Quartermaster.GameState;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// Decides which of a frame's readings are worth posting to the dispatcher, so that 17 frames a second cost
/// the dispatcher almost nothing (docs/telemetry.md "The Feed"). A reading is published only when
/// it moves by its step or more from the value last published, and at most 4 times a second, timed by the
/// frames' times, so that no clock is needed. A reading that counts every change (the balance) is published at
/// each one, with no limit. It turns known or unknown at once, since a number that is gone
/// must never stay shown. The feed calls it from the connection's thread, under its lock.
/// </summary>
internal sealed class ReadingGate
{
    /// <summary>The shortest time between two publications of one reading: 4 a second.</summary>
    public static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How much of a step a change may fall short of and still count, since a <c>float</c> that moved by one
    /// step is not exactly one step more in a <c>double</c>: 0.51 less 0.50 is a little under 0.01.
    /// </summary>
    private const double StepTolerance = 1e-3;

    private readonly Dictionary<string, double> _steps;
    private readonly HashSet<string> _everyChange;
    private readonly Dictionary<string, (double? Value, DateTimeOffset Time)> _published = new(StringComparer.Ordinal);

    public ReadingGate(IEnumerable<Reading> readings)
    {
        var all = readings.ToList();
        _steps = all.ToDictionary(reading => reading.Id, reading => reading.Step, StringComparer.Ordinal);
        _everyChange = all.Where(reading => reading.EveryChange).Select(reading => reading.Id).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// The readings of a frame received at <paramref name="time"/> that are to be published, each with its new
    /// value, or null for unknown. A reading that is not different enough from the last one published is left out.
    /// </summary>
    public Dictionary<string, double?> Filter(IReadOnlyDictionary<string, double?> readings, DateTimeOffset time)
    {
        var changes = new Dictionary<string, double?>(StringComparer.Ordinal);
        foreach (var (id, value) in readings)
        {
            var (last, at) = _published.GetValueOrDefault(id);
            if (!Differs(id, last, value, time - at))
            {
                continue;
            }

            _published[id] = (value, time);
            changes[id] = value;
        }

        return changes;
    }

    /// <summary>Forgets what was published, as the stream's end does: every reading is unknown again.</summary>
    public void Reset() => _published.Clear();

    private bool Differs(string id, double? last, double? value, TimeSpan since)
    {
        // Known from unknown, unknown from known: at once. Unknown from unknown is no change.
        if (last is not { } before || value is not { } now)
        {
            return last != value;
        }

        if (_everyChange.Contains(id))
        {
            return now != before;
        }

        return since >= MinInterval
            && Math.Abs(now - before) >= _steps.GetValueOrDefault(id, 1) * (1 - StepTolerance);
    }
}
