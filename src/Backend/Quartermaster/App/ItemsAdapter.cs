using Quartermaster.GameData.Extraction;
using Quartermaster.Voice.Llm;

namespace Quartermaster.App;

/// <summary>
/// Maps the extraction's items to the <c>universe</c> tables <c>items</c> and <c>components</c> (docs/universe-store.md
/// "Items and Components"), which the extraction's command writes into the universe's file (<see cref="UniverseFile"/>).
/// The app reads them only by copying the file's tables, so no mapping back is needed.
/// </summary>
internal static class ItemsAdapter
{
    /// <summary>Adds the rows of <paramref name="items"/> to <paramref name="rows"/>, the <c>universe</c> schema's.</summary>
    public static void Add(StoreRows rows, IEnumerable<ExtractedItem> items)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(items);
        foreach (var item in items)
        {
            rows.Add(StoreTables.Items,
                item.Record,
                item.Name,
                item.Type,
                item.Size is { } size ? (long)size : null,
                item.Grade,
                item.Class,
                item.Manufacturer);
            if (item.Component is { } component)
            {
                rows.Add(StoreTables.Components,
                    item.Record,
                    component.PowerSegments,
                    component.PowerDrawSegments,
                    component.ShieldPoints,
                    component.ShieldRegenPointsPerSecond,
                    component.ShieldDownedDelaySeconds,
                    component.ShieldDamagedDelaySeconds,
                    component.CoolantUnits,
                    component.QuantumSpeedKmPerSecond,
                    component.SpoolSeconds,
                    component.CooldownSeconds,
                    component.CapacityScu);
            }
        }
    }
}
