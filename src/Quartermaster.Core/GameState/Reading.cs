namespace Quartermaster.GameState;

/// <summary>
/// A number from the game that is read, such as the fuel or the speed, beside the signals: it has no states, no toggles and no assumed state.
/// </summary>
public sealed record Reading
{
    /// <param name="id">The identifier, such as <c>hydrogen_fuel</c>.</param>
    /// <param name="unit">The unit: <see cref="GameReadings.Fraction"/> (0 to 1), <c>m/s</c>, <c>m</c>, <c>bpm</c>, <c>°C</c>, <c>count</c>, <c>level</c> or <c>aUEC</c>.</param>
    /// <param name="step">The smallest change that counts: 0.01 for a fraction, which is 1 %, and 1 for a speed.</param>
    /// <param name="everyChange">Whether every change counts, however small and however soon after the last, as for the balance, which the ledger keeps whole. Otherwise a change of a step or more counts, at most 4 times a second.</param>
    public Reading(string id, string unit, double step, bool everyChange = false)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(step, 0);
        Id = id;
        Unit = unit;
        Step = step;
        EveryChange = everyChange;
    }

    public bool EveryChange { get; }

    public string Id { get; }

    public string Unit { get; }

    public double Step { get; }
}

/// <summary>
/// A reading's value: a number and the time of the frame it came from. An unknown value is null.
/// </summary>
public sealed record ReadingValue(double Number, DateTimeOffset Time);
