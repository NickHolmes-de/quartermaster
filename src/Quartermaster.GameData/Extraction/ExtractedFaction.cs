namespace Quartermaster.GameData.Extraction;

/// <summary>A faction, its record's name without its struct and its name; null where it has none.</summary>
public sealed record ExtractedFaction(string Faction, string? Name);
