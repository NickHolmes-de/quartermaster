namespace Quartermaster.GameData.Extraction;

/// <summary>A rock: a <c>MineableComposition</c> and its parts (docs/universe-store.md "Mining and Refining").</summary>
/// <param name="Rock">Its record's name without its struct.</param>
/// <param name="Name">The text of its <c>depositName</c>, "Quantainium (Raw)"; null where it has none.</param>
/// <param name="Parts">Each ore it holds, once.</param>
public sealed record ExtractedRock(string Rock, string? Name, IReadOnlyList<ExtractedRockPart> Parts);
