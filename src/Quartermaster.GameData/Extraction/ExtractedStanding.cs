namespace Quartermaster.GameData.Extraction;

/// <summary>A standing of a ladder, its name and the reputation it needs.</summary>
public sealed record ExtractedStanding(string Ladder, string Standing, string? Name, long MinReputation);
