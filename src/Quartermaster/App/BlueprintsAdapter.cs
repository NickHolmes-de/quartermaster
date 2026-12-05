using Quartermaster.GameData.Extraction;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// Maps the extraction's blueprints, resources and pools to the <c>universe</c> tables <c>blueprints</c>,
/// <c>recipe_parts</c>, <c>resources</c> and <c>blueprint_pools</c> (docs/universe-store.md "Blueprints"), which the
/// extraction's command writes into the universe's file (<see cref="UniverseFile"/>). The app reads them only by
/// copying the file's tables, so no mapping back is needed.
/// </summary>
internal static class BlueprintsAdapter
{
    /// <summary>Adds the rows of <paramref name="blueprints"/> to <paramref name="rows"/>, the <c>universe</c> schema's.</summary>
    public static void Add(StoreRows rows, BlueprintsResult blueprints)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(blueprints);
        foreach (var blueprint in blueprints.Blueprints)
        {
            rows.Add(StoreTables.Blueprints,
                blueprint.Record,
                blueprint.Item,
                blueprint.CraftMinutes,
                blueprint.Default ? StoreTables.Yes : StoreTables.No);
            foreach (var part in blueprint.Parts)
            {
                rows.Add(StoreTables.RecipeParts,
                    blueprint.Record,
                    part.Slot,
                    part.Resource,
                    part.Item,
                    part.AmountScu,
                    part.ItemCount is { } count ? (long)count : null,
                    (long)part.LeastQuality,
                    part.PickCount is { } pick ? (long)pick : null);
            }
        }

        foreach (var resource in blueprints.Resources)
        {
            rows.Add(StoreTables.Resources, resource.Record, resource.Name, resource.Refined);
        }

        foreach (var entry in blueprints.PoolEntries)
        {
            rows.Add(StoreTables.BlueprintPools, entry.Pool, entry.Blueprint);
        }
    }
}
