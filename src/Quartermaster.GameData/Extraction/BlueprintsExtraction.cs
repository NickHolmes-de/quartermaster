using System.Text.RegularExpressions;
using Quartermaster.GameData.DataForge;
using static Quartermaster.GameData.Extraction.ItemReader;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// The blueprints, their recipes, the resources and the blueprint pools, from the DataForge database and
/// <c>global.ini</c> (docs/game-data.md "Blueprints", docs/universe-store.md "Blueprints"). A record a patch changed so
/// that a field the extraction reads is gone or of another type is left out and counted, and so is a reference to a
/// record the database lacks.
/// </summary>
internal sealed partial class BlueprintsExtraction
{
    /// <summary>The struct of a blueprint's record.</summary>
    internal const string BlueprintStruct = "CraftingBlueprintRecord";

    // A tree of costs nests a select or two deep; a deeper one is a loop or a layout the extraction doesn't know.
    private const int MostDepth = 16;

    private readonly DataForgeDatabase _records;
    private readonly GlobalIni _names;
    private int _missing;
    private int _unreadable;

    private BlueprintsExtraction(DataForgeDatabase records, GlobalIni names)
    {
        _records = records;
        _names = names;
    }

    /// <summary>
    /// The blueprints of <paramref name="records"/>, named from <paramref name="names"/>, with every item they make added
    /// to <paramref name="made"/>.
    /// </summary>
    internal static BlueprintsResult Build(DataForgeDatabase records, GlobalIni names, ISet<Guid> made)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(made);
        var extraction = new BlueprintsExtraction(records, names);
        var defaults = new HashSet<Guid>();
        extraction.Each("CraftingGlobalParams", global => extraction.Defaults(global, defaults));
        var blueprints = new List<ExtractedBlueprint>();
        extraction.Each(BlueprintStruct, record =>
        {
            if (extraction.Blueprint(record, defaults.Contains(record.Id)) is { } blueprint)
            {
                blueprints.Add(blueprint.Blueprint);
                made.Add(blueprint.Item);
            }
        });
        var resources = new List<ExtractedResource>();
        extraction.Each("ResourceType", record => resources.Add(extraction.Resource(record)));
        var pools = new List<ExtractedPoolEntry>();
        extraction.Each("BlueprintPoolRecord", record => pools.AddRange(extraction.Pool(record)));
        return new BlueprintsResult(blueprints, resources, pools, extraction._missing, extraction._unreadable);
    }

    /// <summary>
    /// Reads each record of <paramref name="structName"/> with <paramref name="read"/>. One it can't read is counted, and
    /// the references to no record it counted before it failed are not, so that no record is counted twice.
    /// </summary>
    private void Each(string structName, Action<DataForgeRecord> read)
    {
        foreach (var record in _records.RecordsOf(structName))
        {
            var missing = _missing;
            try
            {
                read(record);
            }
            catch (InvalidDataException)
            {
                _missing = missing;
                _unreadable++;
            }
        }
    }

    /// <summary>Adds to <paramref name="defaults"/> the blueprints every player has: <c>CraftingGlobalParams.defaultBlueprintSelection</c>'s.</summary>
    private void Defaults(DataForgeRecord global, HashSet<Guid> defaults)
    {
        if (global.Instance.GetPointer("defaultBlueprintSelection") is not { } selection || !selection.HasField("blueprintRecords"))
        {
            return;
        }

        foreach (var blueprint in selection.GetReferences("blueprintRecords"))
        {
            if (blueprint is null)
            {
                _missing++;
            }
            else
            {
                defaults.Add(blueprint.Id);
            }
        }
    }

    /// <summary>
    /// A blueprint that makes an item, with its first tier's time and materials, and the item's record; null for one of
    /// another process or of no item.
    /// </summary>
    private (ExtractedBlueprint Blueprint, Guid Item)? Blueprint(DataForgeRecord record, bool isDefault)
    {
        var blueprint = record.Instance.GetPointer("blueprint");
        if (blueprint?.GetPointer("processSpecificData") is not { StructName: "CraftingProcess_Creation" } creation
            || Referenced(creation, "entityClass") is not { } item)
        {
            return null;
        }

        var tiers = blueprint.GetPointers("tiers");
        var costs = (tiers.Count > 0 ? tiers[0] : null)?.GetPointer("recipe")?.GetPointer("costs");
        var parts = new List<ExtractedRecipePart>();
        if (costs?.GetPointer("mandatoryCost") is { } cost)
        {
            Flatten(cost, null, null, parts, 0);
        }

        var minutes = costs?.GetPointer("craftTime") is { } time ? Minutes(time) : (double?)null;
        return (new ExtractedBlueprint(ClassOf(record), ClassOf(item), minutes, isDefault, parts), item.Id);
    }

    /// <summary>
    /// Adds the materials under <paramref name="cost"/> to <paramref name="parts"/>: a select names their slot, where its
    /// name has text, and, where it takes fewer of its options than it has, how many they are, the nearest such select's
    /// count standing for any above it. A material that names no record is left out and counted, and a cost of a struct
    /// the extraction doesn't know fails the blueprint, so that a recipe is never written short.
    /// </summary>
    private void Flatten(DataForgeInstance cost, string? slot, int? pick, List<ExtractedRecipePart> parts, int depth)
    {
        if (depth > MostDepth)
        {
            throw new InvalidDataException($"A recipe's costs nest more than {MostDepth} deep");
        }

        switch (cost.StructName)
        {
            case "CraftingCost_Select":
                var options = cost.GetPointers("options").OfType<DataForgeInstance>().ToList();
                var count = cost.GetInt32("count");
                var name = _names.ResolveName(cost.GetClass("nameInfo").GetString("displayName")) ?? slot;
                foreach (var option in options)
                {
                    Flatten(option, name, count < options.Count ? count : pick, parts, depth + 1);
                }

                break;
            case "CraftingCost_Resource":
                if (Referenced(cost, "resource", required: true) is { } resource)
                {
                    var amount = cost.GetPointer("quantity") is { } quantity ? Scu(quantity) : null;
                    parts.Add(new ExtractedRecipePart(slot, ClassOf(resource), null, amount, null, cost.GetInt32("minQuality"), pick));
                }

                break;
            case "CraftingCost_Item":
                if (Referenced(cost, "entityClass", required: true) is { } item)
                {
                    parts.Add(new ExtractedRecipePart(slot, null, ClassOf(item), null, cost.GetInt32("quantity"), cost.GetInt32("minQuality"), pick));
                }

                break;
            default:
                throw new InvalidDataException($"A recipe's cost of the struct {cost.StructName}, which the extraction doesn't know");
        }
    }

    /// <summary>A <c>ResourceType</c>, its name without the game's markup, and the resource it is refined into.</summary>
    private ExtractedResource Resource(DataForgeRecord record)
    {
        var instance = record.Instance;
        var name = _names.ResolveName(instance.GetString("displayName")) is { } text ? Markup().Replace(text, string.Empty).Trim() : null;
        return new ExtractedResource(
            ClassOf(record),
            string.IsNullOrEmpty(name) ? null : name,
            Referenced(instance, "refinedVersion") is { } refined ? ClassOf(refined) : null);
    }

    /// <summary>Each blueprint a <c>BlueprintPoolRecord</c> holds, an entry naming no record counted.</summary>
    private List<ExtractedPoolEntry> Pool(DataForgeRecord record)
    {
        var pool = ClassOf(record);
        var entries = new List<ExtractedPoolEntry>();
        foreach (var reward in record.Instance.GetClasses("blueprintRewards"))
        {
            if (Referenced(reward, "blueprintRecord", required: true) is { } blueprint)
            {
                entries.Add(new ExtractedPoolEntry(pool, ClassOf(blueprint)));
            }
        }

        return entries;
    }

    /// <summary>
    /// The record a reference names; null for none, and for one the database lacks, which is counted, as none is where
    /// the reference is <paramref name="required"/>, such as a recipe's material's.
    /// </summary>
    private DataForgeRecord? Referenced(DataForgeInstance instance, string field, bool required = false)
    {
        var id = instance.GetReferenceId(field);
        var record = id == Guid.Empty ? null : _records.Find(id);
        if (record is null && (required || id != Guid.Empty))
        {
            _missing++;
        }

        return record;
    }

    /// <summary>A <c>TimeValue_Partitioned</c>'s days, hours, minutes and seconds, in minutes.</summary>
    private static double Minutes(DataForgeInstance time) =>
        (time.GetInt32("days") * 1440.0) + (time.GetInt32("hours") * 60.0) + time.GetInt32("minutes") + (Decimal(time.GetSingle("seconds")) / 60);

    // A tag of the game's text markup, such as CO<font size="%d">2</font>'s, which a spoken name leaves out.
    [GeneratedRegex("<[^<>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Markup();
}
