namespace Quartermaster.GameState;

/// <summary>
/// A known value of a signal: one of its states, the source that set it, and when. An unknown value is
/// null.
/// </summary>
internal sealed record SignalValue(string State, SignalSource Source, DateTimeOffset Time)
{
    /// <summary>
    /// Whether the two values count as alike: the same state from the same source, whenever it was set.
    /// </summary>
    public static bool ShowsAlike(SignalValue? a, SignalValue? b) =>
        a?.State == b?.State && a?.Source == b?.Source;
}
