namespace Quartermaster.GameData.Extraction;

/// <summary>An ore of a rock, and its least and greatest share of it (docs/universe-store.md "Mining and Refining").</summary>
/// <param name="Ore">The ore's <c>ResourceType</c> record's name without its struct, as <c>resources</c> keys it.</param>
/// <param name="LeastShare">Its least share of the rock, from 0 to 1.</param>
/// <param name="MostShare">Its greatest share of the rock, from 0 to 1.</param>
public sealed record ExtractedRockPart(string Ore, double LeastShare, double MostShare);
