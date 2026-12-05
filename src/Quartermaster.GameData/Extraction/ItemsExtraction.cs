using System.Text.RegularExpressions;
using Quartermaster.GameData.DataForge;
using static Quartermaster.GameData.Extraction.ItemReader;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// The items a player can hold, from the DataForge database and <c>global.ini</c> (docs/game-data.md "Items and
/// Components", docs/universe-store.md "Items and Components"): each item with a name that a shop may show, a blueprint
/// makes, or a kept ship's stock loadout holds, with its type, size, grade, class and maker, and a ship component's
/// stats. A record a patch changed so that a field the extraction reads is gone or of another type is left out and
/// counted.
/// </summary>
public static partial class ItemsExtraction
{
    /// <summary>The types of the ship components <c>components</c> keeps.</summary>
    public static IReadOnlyList<string> ComponentTypes { get; } =
        ["PowerPlant", "Shield", "Cooler", "QuantumDrive", "JumpDrive", "Radar", "FuelTank", "QuantumFuelTank"];

    /// <summary>The classes a description's <c>Class:</c> line may give, each as the store keeps it.</summary>
    public static IReadOnlyList<string> Classes { get; } = ["Civilian", "Competition", "Industrial", "Military", "Stealth"];

    private static readonly string[] Grades = ["A", "B", "C", "D"];

    /// <summary>
    /// The kept items of <paramref name="records"/>, named from <paramref name="names"/>, read through
    /// <paramref name="items"/>; <paramref name="stockItems"/> are the records the kept ships' stock loadouts hold.
    /// </summary>
    internal static ItemsResult Build(DataForgeDatabase records, GlobalIni names, ItemReader items, IReadOnlySet<Guid> stockItems)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(stockItems);
        var unreadable = 0;
        var crafted = Crafted(records, ref unreadable);
        var kept = new List<ExtractedItem>();
        foreach (var record in records.RecordsOf(ShipsExtraction.EntityStruct))
        {
            try
            {
                if (Item(record, names, items, crafted, stockItems) is { } item)
                {
                    kept.Add(item);
                }
            }
            catch (InvalidDataException)
            {
                unreadable++;
            }
        }

        return new ItemsResult(kept, unreadable);
    }

    /// <summary>The name of a maker's record, from its <c>Localization.Name</c>; null for none, or one with no name.</summary>
    internal static string? MakerName(DataForgeRecord? maker, GlobalIni names) =>
        maker?.Instance is { } instance && instance.HasField("Localization")
            ? names.ResolveName(instance.GetClass("Localization").GetString("Name"))
            : null;

    /// <summary>The class a description's <c>Class:</c> line gives, as the store keeps it; null for none or another.</summary>
    internal static string? ClassOf(string? description) =>
        description is not null && ClassLine().Match(description) is { Success: true } match
            ? Classes.FirstOrDefault(c => c.Equals(match.Groups[1].Value, StringComparison.OrdinalIgnoreCase))
            : null;

    private static ExtractedItem? Item(DataForgeRecord record, GlobalIni names, ItemReader items, HashSet<Guid> crafted, IReadOnlySet<Guid> stockItems)
    {
        // The cheap tests first, so that a record a patch changed is counted only where it would be kept.
        if (Component(record, "SAttachableComponentParams") is null || Component(record, "VehicleComponentParams") is not null
            || !(Component(record, "SCItemPurchasableParams") is not null || crafted.Contains(record.Id) || stockItems.Contains(record.Id)))
        {
            return null;
        }

        var facts = items.Facts(record);
        if (facts.NameKey is null || names.ResolveName(facts.NameKey) is not { } name)
        {
            return null;
        }

        // The game gives every item grade 1 unless set, so a grade is kept for a component alone, where it means one.
        var component = facts.Type is { } type && ComponentTypes.Contains(type);
        return new ExtractedItem(
            ItemReader.ClassOf(record),
            name,
            facts.Type,
            facts.Size,
            component && facts.Grade is >= 1 and <= 4 ? Grades[facts.Grade.Value - 1] : null,
            ClassOf(facts.DescriptionKey is null ? null : names.Resolve(facts.DescriptionKey)),
            MakerName(facts.Manufacturer, names),
            component ? ComponentOf(facts) : null);
    }

    private static ExtractedComponent ComponentOf(ItemFacts facts)
    {
        var stats = facts.Stats;
        return new ExtractedComponent(
            stats.PowerSegments,
            stats.PowerDrawSegments,
            stats.ShieldPoints,
            stats.ShieldRegenPointsPerSecond,
            stats.ShieldDownedDelaySeconds,
            stats.ShieldDamagedDelaySeconds,
            stats.CoolantUnits,
            stats.QuantumSpeedKmPerSecond,
            stats.SpoolSeconds,
            stats.CooldownSeconds,
            facts.Type is "FuelTank" or "QuantumFuelTank" ? facts.Capacity : null);
    }

    /// <summary>The records the blueprints make: each <c>CraftingBlueprintRecord</c>'s <c>CraftingProcess_Creation.entityClass</c>.</summary>
    private static HashSet<Guid> Crafted(DataForgeDatabase records, ref int unreadable)
    {
        var made = new HashSet<Guid>();
        foreach (var blueprint in records.RecordsOf("CraftingBlueprintRecord"))
        {
            try
            {
                if (blueprint.Instance.GetPointer("blueprint")?.GetPointer("processSpecificData") is { StructName: "CraftingProcess_Creation" } creation)
                {
                    made.Add(creation.GetReferenceId("entityClass"));
                }
            }
            catch (InvalidDataException)
            {
                unreadable++;
            }
        }

        return made;
    }

    // A "Class: Military" line of a description, whose lines the game's text separates by \n as two characters.
    [GeneratedRegex(@"(?:^|\\n|\n)\s*Class:\s*([A-Za-z]+)", RegexOptions.CultureInvariant)]
    private static partial Regex ClassLine();
}
