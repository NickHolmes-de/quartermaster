namespace Quartermaster.GameData.Extraction;

/// <summary>Where each resource is found, and the refining methods, and what was left out, counted and never named (docs/universe-store.md "Mining and Refining").</summary>
/// <param name="ProviderPlaces">Each mining provider tied to a place the places' table holds.</param>
/// <param name="ProviderRocks">Each rock of each provider's ship, vehicle and on-foot groups.</param>
/// <param name="Rocks">Each rock and its parts.</param>
/// <param name="RefiningMethods">Each refining method.</param>
/// <param name="MissingRecords">The references, of a harvestable, a rock or a part, to a record the database lacks.</param>
/// <param name="UnreadableRecords">The provider, rock and refining records left out since a field the extraction reads is gone or of another type.</param>
/// <param name="UnplacedProviders">The providers the places' walk ties to no place the places' table holds.</param>
public sealed record MiningResult(
    IReadOnlyList<ExtractedProviderPlace> ProviderPlaces,
    IReadOnlyList<ExtractedProviderRock> ProviderRocks,
    IReadOnlyList<ExtractedRock> Rocks,
    IReadOnlyList<ExtractedRefiningMethod> RefiningMethods,
    int MissingRecords,
    int UnreadableRecords,
    int UnplacedProviders);
