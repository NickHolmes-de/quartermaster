namespace Quartermaster.GameData.Extraction;

/// <summary>A refining method (docs/universe-store.md "Mining and Refining").</summary>
/// <param name="Method">Its <c>RefiningProcess</c> record's name without its struct.</param>
/// <param name="Name">The text of its <c>processName</c>, "Dinyx Solventation"; null where it has none.</param>
/// <param name="Speed">Its <c>refiningSpeed</c>, the game's word: <c>Slow</c>.</param>
/// <param name="Yield">Its <c>refiningQuality</c>, the game's word: <c>Careful</c>.</param>
public sealed record ExtractedRefiningMethod(string Method, string? Name, string? Speed, string? Yield);
