using Quartermaster.GameData.DataForge;
using static Quartermaster.GameData.Extraction.ItemReader;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// Where each resource is found and the refining methods, from the DataForge database, <c>global.ini</c> and the
/// providers the places' walk tied to their places (docs/game-data.md "Mining" and "Refining", docs/universe-store.md
/// "Mining and Refining"). A record a patch changed so that a field the extraction reads is gone or of another type is
/// left out and counted, and so is a reference to a record the database lacks.
/// </summary>
internal sealed class MiningExtraction
{
    // The groups of a provider that hold rocks, and who mines them; salvage and plants are left out.
    private static readonly Dictionary<string, string> MinedBy = new(StringComparer.Ordinal)
    {
        ["SpaceShip_Mineables"] = "ship",
        ["GroundVehicle_Mineables"] = "vehicle",
        ["FPS_Mineables"] = "on foot",
    };

    private readonly RecordWalk _walk;
    private readonly GlobalIni _names;

    private MiningExtraction(DataForgeDatabase records, GlobalIni names)
    {
        _walk = new RecordWalk(records);
        _names = names;
    }

    /// <summary>
    /// The providers, rocks and refining methods of <paramref name="records"/>, named from <paramref name="names"/>, each
    /// provider tied through <paramref name="providerPlaces"/> (the places' walk's) to one of <paramref name="places"/>.
    /// </summary>
    internal static MiningResult Build(DataForgeDatabase records, GlobalIni names, IReadOnlyDictionary<Guid, Guid> providerPlaces, IReadOnlySet<string> places)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(providerPlaces);
        ArgumentNullException.ThrowIfNull(places);
        var extraction = new MiningExtraction(records, names);
        var placed = new List<ExtractedProviderPlace>();
        var rocks = new List<ExtractedProviderRock>();
        var unplaced = 0;
        extraction._walk.Each("HarvestableProviderPreset", record =>
        {
            var provider = ClassOf(record);
            var held = extraction.Rocks(record, provider);
            rocks.AddRange(held);
            if (providerPlaces.TryGetValue(record.Id, out var placeId) && records.Find(placeId) is { } place && places.Contains(place.Name))
            {
                placed.Add(new ExtractedProviderPlace(provider, place.Name));
            }
            else
            {
                unplaced++;
            }
        });
        var compositions = new List<ExtractedRock>();
        extraction._walk.Each("MineableComposition", record => compositions.Add(extraction.Rock(record)));
        var methods = new List<ExtractedRefiningMethod>();
        extraction._walk.Each("RefiningProcess", record =>
        {
            var instance = record.Instance;
            methods.Add(new ExtractedRefiningMethod(
                ClassOf(record),
                names.ResolveName(instance.GetString("processName")),
                Word(instance.GetString("refiningSpeed")),
                Word(instance.GetString("refiningQuality"))));
        });
        return new MiningResult(placed, rocks, compositions, methods, extraction._walk.Missing, extraction._walk.Unreadable, unplaced);
    }

    /// <summary>
    /// The rocks of a provider's ship, vehicle and on-foot groups, each once for who mines it, its share its relative
    /// probability over the sum of the group's, a harvestable that is no rock or names no record among them. Two groups
    /// of one name are taken as one, so that a rock is never two rows.
    /// </summary>
    private List<ExtractedProviderRock> Rocks(DataForgeRecord record, string provider)
    {
        var groups = new Dictionary<string, (Dictionary<string, double> Weights, double Sum)>(StringComparer.Ordinal);
        foreach (var group in record.Instance.GetClasses("harvestableGroups"))
        {
            if (!MinedBy.TryGetValue(group.GetString("groupName") ?? string.Empty, out var minedBy))
            {
                continue;
            }

            var (weights, sum) = groups.TryGetValue(minedBy, out var found) ? found : (new Dictionary<string, double>(StringComparer.Ordinal), 0.0);
            foreach (var harvestable in group.GetClasses("harvestables"))
            {
                var weight = Decimal(harvestable.GetSingle("relativeProbability"));
                sum += weight;
                if (Composition(harvestable) is { } rock)
                {
                    weights[rock] = weights.GetValueOrDefault(rock) + weight;
                }
            }

            groups[minedBy] = (weights, sum);
        }

        return [.. groups.SelectMany(group => group.Value.Weights.Select(rock =>
            new ExtractedProviderRock(provider, group.Key, rock.Key, group.Value.Sum > 0 ? rock.Value / group.Value.Sum : 0)))];
    }

    /// <summary>The composition's name of the rock a harvestable spawns; null for one that is no rock, or names no record.</summary>
    private string? Composition(DataForgeInstance harvestable)
    {
        if (_walk.Referenced(harvestable, "harvestable", required: true) is not { } preset
            || _walk.Referenced(preset.Instance, "entityClass", required: true) is not { } entity
            || Component(entity, "MineableParams") is not { } mineable)
        {
            return null;
        }

        return _walk.Referenced(mineable, "composition", required: true) is { } composition ? ClassOf(composition) : null;
    }

    /// <summary>
    /// A rock and each ore it holds, once: an ore of two parts, as Quantainium's rock holds, is given the least of its
    /// least shares and the greatest of its greatest, so that the range holds either part.
    /// </summary>
    private ExtractedRock Rock(DataForgeRecord record)
    {
        var parts = new List<ExtractedRockPart>();
        foreach (var part in record.Instance.GetClasses("compositionArray"))
        {
            if (_walk.Referenced(part, "mineableElement", required: true) is not { } element
                || _walk.Referenced(element.Instance, "resourceType", required: true) is not { } ore)
            {
                continue;
            }

            var least = Share(part.GetSingle("minPercentage"));
            var most = Share(part.GetSingle("maxPercentage"));
            var name = ClassOf(ore);
            var index = parts.FindIndex(p => p.Ore == name);
            if (index < 0)
            {
                parts.Add(new ExtractedRockPart(name, least, most));
            }
            else
            {
                parts[index] = new ExtractedRockPart(name, Math.Min(parts[index].LeastShare, least), Math.Max(parts[index].MostShare, most));
            }
        }

        return new ExtractedRock(ClassOf(record), _names.ResolveName(record.Instance.GetString("depositName")), parts);
    }

    /// <summary>A percentage as the fraction it stands for, from its decimal, rounded past any figure the game gives, so that 78.3 % is 0.783 and not 0.7829999999999999.</summary>
    private static double Share(float percentage) => Math.Round(Decimal(percentage) / 100, 10);

    private static string? Word(string? value) => string.IsNullOrEmpty(value) ? null : value;
}
