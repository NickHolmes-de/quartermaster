namespace Quartermaster.GameData.Extraction;

/// <summary>A resource of the game (docs/universe-store.md "Blueprints").</summary>
/// <param name="Record">Its record's name without its struct, <c>Ore_Torite</c>.</param>
/// <param name="Name">Its display name; null where it has none.</param>
/// <param name="Refined">The resource it is refined into; null for a refined resource and a gem.</param>
public sealed record ExtractedResource(string Record, string? Name, string? Refined);
