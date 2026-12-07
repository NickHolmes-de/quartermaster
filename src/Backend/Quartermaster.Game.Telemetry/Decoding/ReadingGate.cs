using Quartermaster.GameState;

namespace Quartermaster.Game.Telemetry.Decoding;

/// <summary>
/// Decides which of a frame's readings are worth posting to the dispatcher, so that 17 frames a second cost
/// the dispatcher almost nothing (docs/telemetry-stream.md "The Feed"). A reading is published only when
/// it moves by its step or more from the value last published, and at most 4 times a second, timed by the
/// frames' times, so that no clock is needed. A reading that counts every change (the balance) is published at
/// each one, with no limit. It turns known or unknown at once, since a number that is gone
/// must never stay shown. It is built per schema, indexed like that build's readings, and the feed calls it from
/// the connection's thread, under its lock.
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

    private readonly double[] _steps;
    private readonly bool[] _everyChange;
    private readonly (double? Value, DateTimeOffset Time)[] _published;

    /// <param name="readings">The readings the layer holds, with their steps.</param>
    /// <param name="names">The build's readings, in the order the values are given; one the layer lacks has a step of 1.</param>
    public ReadingGate(IEnumerable<Reading> readings, IReadOnlyList<string> names)
    {
        var byId = readings.ToDictionary(reading => reading.Id, StringComparer.Ordinal);
        _steps = new double[names.Count];
        _everyChange = new bool[names.Count];
        _published = new (double?, DateTimeOffset)[names.Count];
        for (var i = 0; i < names.Count; i++)
        {
            var reading = byId.GetValueOrDefault(names[i]);
            _steps[i] = reading?.Step ?? 1;
            _everyChange[i] = reading?.EveryChange ?? false;
        }
    }

    /// <summary>
    /// Writes into <paramref name="changes"/> the readings of a frame received at <paramref name="time"/> that are to
    /// be published, each with its index and new value, or null for unknown, and gives how many it wrote. A reading
    /// that is not different enough from the last one published is left out. <paramref name="changes"/> holds a
    /// reading each.
    /// </summary>
    public int Filter(ReadOnlySpan<double?> readings, Span<ReadingChange> changes, DateTimeOffset time)
    {
        var count = 0;
        for (var i = 0; i < readings.Length; i++)
        {
            var value = readings[i];
            var (last, at) = _published[i];
            if (!Differs(i, last, value, time - at))
            {
                continue;
            }

            _published[i] = (value, time);
            changes[count++] = new ReadingChange(i, value);
        }

        return count;
    }

    /// <summary>Forgets what was published, as the stream's end does: every reading is unknown again.</summary>
    public void Reset() => Array.Clear(_published);

    private bool Differs(int index, double? last, double? value, TimeSpan since)
    {
        // Known from unknown, unknown from known: at once. Unknown from unknown is no change.
        if (last is not { } before || value is not { } now)
        {
            return last != value;
        }

        if (_everyChange[index])
        {
            return now != before;
        }

        return since >= MinInterval && Math.Abs(now - before) >= _steps[index] * (1 - StepTolerance);
    }
}

/// <summary>A reading the gate let through: its index among the build's readings, and its value, or null for unknown.</summary>
internal readonly record struct ReadingChange(int Index, double? Value);
