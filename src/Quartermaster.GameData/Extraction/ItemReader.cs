using System.Globalization;
using Quartermaster.GameData.DataForge;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// Reads what the extraction keeps of an item's record, each record once (docs/game-data.md "Items and Components"):
/// its <c>AttachDef</c>, its cargo grid's cells, its resource container, and a component's stats. A field the
/// record lacks is null; a field of another type than the reader takes throws <see cref="InvalidDataException"/>.
/// </summary>
internal sealed class ItemReader
{
    private const double CellMetres = 1.25;

    private readonly Dictionary<Guid, ItemFacts> _facts = [];

    /// <summary>The facts of <paramref name="item"/>, read on its first ask.</summary>
    public ItemFacts Facts(DataForgeRecord item)
    {
        if (!_facts.TryGetValue(item.Id, out var facts))
        {
            _facts.Add(item.Id, facts = Read(item));
        }

        return facts;
    }

    /// <summary>A record's name without its struct: <c>EntityClassDefinition.ANVL_Asgard</c> is <c>ANVL_Asgard</c>.</summary>
    public static string ClassOf(DataForgeRecord record)
    {
        var dot = record.Name.IndexOf('.', StringComparison.Ordinal);
        return dot >= 0 ? record.Name[(dot + 1)..] : record.Name;
    }

    /// <summary>The first of a record's components of the struct <paramref name="structName"/>, or null.</summary>
    public static DataForgeInstance? Component(DataForgeRecord record, string structName) =>
        record.Instance.HasField("Components")
            ? record.Instance.GetPointers("Components").FirstOrDefault(c => c?.StructName == structName)
            : null;

    /// <summary>A single as the decimal it was written as, its shortest form, so that 58.8 is 58.8 and not 58.799999237.</summary>
    public static double Decimal(float value) => double.Parse(value.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

    private static ItemFacts Read(DataForgeRecord item)
    {
        var attach = Component(item, "SAttachableComponentParams")?.GetClass("AttachDef");
        var type = attach?.GetString("Type");
        double? cells = null;
        if (type == "CargoGrid"
            && Component(item, "SCItemInventoryContainerComponentParams")?.GetReference("containerParams") is { } container)
        {
            var size = container.Instance.GetClass("interiorDimensions");
            cells = Cells(size.GetSingle("x")) * Cells(size.GetSingle("y")) * Cells(size.GetSingle("z"));
        }

        var resources = Component(item, "ResourceContainer");
        var localization = attach is not null && attach.HasField("Localization") ? attach.GetClass("Localization") : null;
        return new ItemFacts(
            type,
            attach is not null && attach.HasField("Size") ? attach.GetInt32("Size") : null,
            attach is not null && attach.HasField("Grade") ? attach.GetInt32("Grade") : null,
            localization?.GetString("Name"),
            localization is not null && localization.HasField("Description") ? localization.GetString("Description") : null,
            attach is not null && attach.HasField("Manufacturer") ? attach.GetReference("Manufacturer") : null,
            cells,
            resources?.GetPointer("capacity") is { } capacity ? Scu(capacity) : null,
            resources?.GetReferences("inclusiveResources").Any(r => r?.Name == "ResourceType.InertMaterials") == true,
            Stats(item));
    }

    /// <summary>
    /// A component's stats: from its <c>Online</c> state, the power it generates and draws and the coolant it gives; a
    /// shield's health, regeneration and delays; a quantum drive's speed in km/s, spool and cooldown. Each null where the
    /// record has none.
    /// </summary>
    private static ComponentStats Stats(DataForgeRecord item)
    {
        double? power = null, draw = null, coolant = null;
        if (Component(item, "ItemResourceComponentParams")?.GetClasses("states").FirstOrDefault(s => s.StringIs("name", "Online"u8)) is { } online)
        {
            foreach (var delta in online.GetPointers("deltas").OfType<DataForgeInstance>())
            {
                if (Amount(delta, "generation") is ("Power", var generated))
                {
                    power = (power ?? 0) + generated;
                }
                else if (Amount(delta, "generation") is ("Coolant", var cooled))
                {
                    coolant = (coolant ?? 0) + cooled;
                }

                if (Amount(delta, "consumption") is ("Power", var drawn))
                {
                    draw = (draw ?? 0) + drawn;
                }
            }
        }

        var shield = Component(item, "SCItemShieldGeneratorParams");
        var drive = Component(item, "SCItemQuantumDriveParams")?.GetClass("params");
        return new ComponentStats(
            power,
            draw,
            shield is null ? null : Decimal(shield.GetSingle("MaxShieldHealth")),
            shield is null ? null : Decimal(shield.GetSingle("MaxShieldRegen")),
            shield is null ? null : Decimal(shield.GetSingle("DownedRegenDelay")),
            shield is null ? null : Decimal(shield.GetSingle("DamagedRegenDelay")),
            coolant,
            drive is null ? null : Decimal(drive.GetSingle("driveSpeed")) / 1000,
            drive is null ? null : Decimal(drive.GetSingle("spoolUpTime")),
            drive is null ? null : Decimal(drive.GetSingle("cooldownTime")));
    }

    /// <summary>A delta's amount of a resource a second, by the field <paramref name="name"/>, as its resource and amount; null where it has none.</summary>
    private static (string Resource, double Amount)? Amount(DataForgeInstance delta, string name)
    {
        if (!delta.HasField(name))
        {
            return null;
        }

        var amount = delta.GetClass(name);
        return amount.GetPointer("resourceAmountPerSecond") is { } unit && Units(unit) is { } value
            ? (amount.GetString("resource"), value)
            : null;
    }

    /// <summary>A resource's amount from whichever of the game's units it is given in; null for another.</summary>
    private static double? Units(DataForgeInstance unit) => unit.StructName switch
    {
        "SPowerSegmentResourceUnit" => unit.GetInt32("units"),
        "SStandardResourceUnit" => Decimal(unit.GetSingle("standardResourceUnits")),
        "SMicroResourceUnit" => unit.GetInt32("microResourceUnits") / 1_000_000.0,
        _ => null,
    };

    // Whole cells along one side, allowing for a single's rounding.
    private static double Cells(float metres) => Math.Floor((metres / CellMetres) + 0.001);

    /// <summary>A capacity in SCU, from whichever of the game's three units it is given in; null for another.</summary>
    private static double? Scu(DataForgeInstance capacity) => capacity.StructName switch
    {
        "SStandardCargoUnit" => Decimal(capacity.GetSingle("standardCargoUnits")),
        "SCentiCargoUnit" => capacity.GetInt32("centiSCU") / 100.0,
        "SMicroCargoUnit" => capacity.GetInt32("microSCU") / 1_000_000.0,
        _ => null,
    };
}

/// <summary>What the extraction reads of an item's record.</summary>
/// <param name="Type"><c>AttachDef.Type</c>.</param>
/// <param name="Size"><c>AttachDef.Size</c>.</param>
/// <param name="Grade"><c>AttachDef.Grade</c>, 1 to 4.</param>
/// <param name="NameKey">The display name's locale.</param>
/// <param name="DescriptionKey">The description's locale.</param>
/// <param name="Manufacturer">Its maker's record.</param>
/// <param name="Cells">A cargo grid's cells of 1.25 m.</param>
/// <param name="Capacity">Its resource container's capacity in SCU.</param>
/// <param name="HoldsOre">Whether its resource container holds inert materials.</param>
/// <param name="Stats">A component's stats.</param>
internal sealed record ItemFacts(
    string? Type,
    int? Size,
    int? Grade,
    string? NameKey,
    string? DescriptionKey,
    DataForgeRecord? Manufacturer,
    double? Cells,
    double? Capacity,
    bool HoldsOre,
    ComponentStats Stats);

/// <summary>A component's stats (docs/universe-store.md "Items and Components"), each null where it doesn't apply.</summary>
internal sealed record ComponentStats(
    double? PowerSegments,
    double? PowerDrawSegments,
    double? ShieldPoints,
    double? ShieldRegenPointsPerSecond,
    double? ShieldDownedDelaySeconds,
    double? ShieldDamagedDelaySeconds,
    double? CoolantUnits,
    double? QuantumSpeedKmPerSecond,
    double? SpoolSeconds,
    double? CooldownSeconds);
