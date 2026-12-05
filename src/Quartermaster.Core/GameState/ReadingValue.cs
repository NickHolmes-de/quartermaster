namespace Quartermaster.GameState;

/// <summary>
/// A reading's value: a number and the time of the frame it came from. An unknown value is null.
/// </summary>
public sealed record ReadingValue(double Number, DateTimeOffset Time);
