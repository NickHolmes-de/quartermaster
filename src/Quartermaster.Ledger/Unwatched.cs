namespace Quartermaster.Ledger;

/// <summary>A span of a session in which the app was not watching.</summary>
public readonly record struct Unwatched(DateTimeOffset From, DateTimeOffset To);
