namespace Quartermaster.Ledger;

/// <summary>A number the game gave, and the time it gave it.</summary>
public readonly record struct Sample(double Number, DateTimeOffset Time);
