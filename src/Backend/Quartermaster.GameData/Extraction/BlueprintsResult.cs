namespace Quartermaster.GameData.Extraction;

/// <summary>The blueprints, the resources and the pools, and what was left out, counted and never named (docs/universe-store.md "Blueprints").</summary>
/// <param name="Blueprints">Each blueprint that names the item it makes, in the database's order.</param>
/// <param name="Resources">Each resource of the game.</param>
/// <param name="PoolEntries">Each blueprint each pool holds.</param>
/// <param name="MissingRecords">The references, of a blueprint, a recipe, a resource or a pool, to a record the database lacks.</param>
/// <param name="UnreadableRecords">The blueprint, resource, pool and crafting parameters' records left out since a field the extraction reads is gone or of another type.</param>
public sealed record BlueprintsResult(
    IReadOnlyList<ExtractedBlueprint> Blueprints,
    IReadOnlyList<ExtractedResource> Resources,
    IReadOnlyList<ExtractedPoolEntry> PoolEntries,
    int MissingRecords,
    int UnreadableRecords);
