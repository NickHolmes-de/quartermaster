namespace Quartermaster.GameData.Extraction;

/// <summary>A rock a mining provider's group may hold (docs/universe-store.md "Mining and Refining").</summary>
/// <param name="Provider">The provider's record's name without its struct.</param>
/// <param name="MinedBy">Who mines the group's rocks: <c>ship</c>, <c>vehicle</c> or <c>on foot</c>.</param>
/// <param name="Rock">The rock's composition's record's name without its struct.</param>
/// <param name="Share">Its relative probability over the sum of its group's, from 0 to 1.</param>
public sealed record ExtractedProviderRock(string Provider, string MinedBy, string Rock, double Share);
