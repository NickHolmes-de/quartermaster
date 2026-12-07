using System.Globalization;
using System.Text.RegularExpressions;
using Quartermaster.GameData.DataForge;
using static Quartermaster.GameData.Extraction.ItemReader;

namespace Quartermaster.GameData.Extraction;

/// <summary>
/// The released contracts, the factions, their standings and the areas contracts are offered in, from the DataForge
/// database and <c>global.ini</c> (docs/game-data.md "Contracts, Factions and Reputation", docs/universe-store.md
/// "Contracts, Factions and Standings"). A record a patch changed so that a field the extraction reads is gone or of
/// another type is left out and counted, and so is a reference to a record the database lacks and a place the places'
/// table lacks.
/// </summary>
internal sealed partial class ContractsExtraction
{
    // The fields of a generator's handler that hold its contracts. A legacy handler's ContractLegacy records are of
    // another struct, read through their broker entries, which the extraction doesn't read yet (#535).
    private static readonly string[] ContractLists = ["contracts", "introContracts", "serviceBeaconContracts", "PVPBountyContract"];

    private readonly RecordWalk _walk;
    private readonly GlobalIni _names;
    private readonly IReadOnlySet<string> _places;
    private readonly HashSet<Guid> _placeholderLadders = [];

    private ContractsExtraction(DataForgeDatabase records, GlobalIni names, IReadOnlySet<string> places)
    {
        _walk = new RecordWalk(records);
        _names = names;
        _places = places;
    }

    /// <summary>
    /// The contracts, factions and standings of <paramref name="records"/>, named from <paramref name="names"/>, with the
    /// areas' places among <paramref name="places"/>, the places' keys (<c>places.record</c>).
    /// </summary>
    internal static ContractsResult Build(DataForgeDatabase records, GlobalIni names, IReadOnlySet<string> places)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(places);
        var extraction = new ContractsExtraction(records, names, places);
        var walk = extraction._walk;
        var factions = new List<ExtractedFaction>();
        walk.Each("FactionReputation", record => factions.Add(new(ClassOf(record), names.ResolveName(record.Instance.GetString("displayName")))));
        var ladders = new List<ExtractedLadder>();
        var standings = new List<ExtractedStanding>();
        walk.Each("SReputationScopeParams", record =>
        {
            if (extraction.Ladder(record) is { } ladder)
            {
                ladders.Add(ladder.Ladder);
                standings.AddRange(ladder.Standings);
            }
            else
            {
                extraction._placeholderLadders.Add(record.Id);
            }
        });
        var areas = new List<ExtractedArea>();
        var all = new Found();
        walk.Each("MissionLocality", record =>
        {
            var found = new Found();
            areas.AddRange(extraction.Locality(record, found));
            all.Add(found);
        });
        var contracts = new List<ExtractedContract>();
        walk.Each("ContractGenerator", record =>
        {
            var found = new Found();
            var kept = new List<ExtractedContract>();
            extraction.Generator(record, kept, found);
            contracts.AddRange(kept);
            all.Add(found);
        });
        areas.AddRange(all.Locations.Order(StringComparer.Ordinal).Select(place => new ExtractedArea(place, place)));
        return new ContractsResult(factions, ladders, standings, contracts, areas, walk.Missing, walk.Unreadable, all.Unknown.Count);
    }

    /// <summary>
    /// A standing scope and its standings, in its own order; null for a placeholder's, whose every standing is named only
    /// by a placeholder, whose references are not counted, since it is left out whole.
    /// </summary>
    private (ExtractedLadder Ladder, List<ExtractedStanding> Standings)? Ladder(DataForgeRecord record)
    {
        var map = record.Instance.GetClass("standingMap");
        var named = map.GetReferences("standings").OfType<DataForgeRecord>().ToList();
        if (named.Count > 0 && named.TrueForAll(s => _names.IsPlaceholder(s.Instance.GetString("displayName"))))
        {
            return null;
        }

        var ladder = ClassOf(record);
        var standings = _walk.AllReferenced(map, "standings")
            .Select(s => new ExtractedStanding(ladder, ClassOf(s), _names.ResolveName(s.Instance.GetString("displayName")), s.Instance.GetInt64("minReputation")))
            .ToList();
        return (new ExtractedLadder(ladder, _names.ResolveName(record.Instance.GetString("displayName"))), standings);
    }

    /// <summary>A <c>MissionLocality</c>'s places, each once, and each the places' table lacks left out and counted.</summary>
    private List<ExtractedArea> Locality(DataForgeRecord record, Found found)
    {
        var areas = new List<ExtractedArea>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var place in _walk.AllReferenced(record.Instance, "availableLocations"))
        {
            if (Known(place.Name, found) && seen.Add(place.Name))
            {
                areas.Add(new ExtractedArea(record.Name, place.Name));
            }
        }

        return areas;
    }

    /// <summary>
    /// Adds the released contracts of a generator's released handlers to <paramref name="contracts"/>, and to
    /// <paramref name="found"/> the places they name as an area alone and those the places' table lacks: only a handler's
    /// that keeps a contract, so that a place no released contract names is neither an area nor counted.
    /// </summary>
    private void Generator(DataForgeRecord record, List<ExtractedContract> contracts, Found found)
    {
        foreach (var handler in record.Instance.GetPointers("generators"))
        {
            if (handler is null || handler.GetBoolean("notForRelease"))
            {
                continue;
            }

            var owner = OwnerOf(handler);
            var handlerFound = new Found();
            var handlerAreas = Areas(handler.GetClass("defaultAvailability").GetPointers("prerequisites"), handlerFound);
            var kept = 0;
            foreach (var list in ContractLists.Where(handler.HasField))
            {
                foreach (var contract in handler.GetClasses(list))
                {
                    if (!contract.GetBoolean("notForRelease"))
                    {
                        contracts.Add(Contract(contract, owner, handlerAreas, handlerFound));
                        kept++;
                    }
                }
            }

            if (kept > 0)
            {
                found.Add(handlerFound);
            }
        }
    }

    /// <summary>
    /// A handler's faction and ladder, each null where it names none or one the database lacks, the ladder also where it
    /// is a placeholder's, which the ladders leave out; and whether it named a faction, found or not.
    /// </summary>
    private Owner OwnerOf(DataForgeInstance handler)
    {
        var namesFaction = handler.HasField("factionReputation") && handler.GetReferenceId("factionReputation") != Guid.Empty;
        var faction = namesFaction ? _walk.Referenced(handler, "factionReputation") : null;
        var ladder = handler.HasField("reputationScope") ? _walk.Referenced(handler, "reputationScope") : null;
        return new Owner(faction, ladder is not null && _placeholderLadders.Contains(ladder.Id) ? null : ladder, namesFaction);
    }

    /// <summary>A released contract, with its handler's faction, ladder and areas.</summary>
    private ExtractedContract Contract(DataForgeInstance contract, Owner owner, List<string> handlerAreas, Found found)
    {
        var areas = new List<string>(handlerAreas);
        if (contract.HasField("additionalPrerequisites"))
        {
            areas.AddRange(Areas(contract.GetPointers("additionalPrerequisites"), found));
        }

        var title = contract.GetClass("paramOverrides").GetClasses("stringParamOverrides")
            .FirstOrDefault(p => p.GetString("param") == "Title") is { } param
            ? Title(param.GetString("value"))
            : null;
        var (gives, pools) = Results(contract.GetClass("contractResults").GetPointers("contractResults"), owner);
        return new ExtractedContract(
            contract.GetGuid("id").ToString("D", CultureInfo.InvariantCulture),
            contract.GetString("debugName"),
            title,
            _walk.Referenced(contract, "template") is { } template ? ClassOf(template) : null,
            owner.Faction is null ? null : ClassOf(owner.Faction),
            owner.Ladder is null ? null : ClassOf(owner.Ladder),
            Standing(contract, "minStanding"),
            Standing(contract, "maxStanding"),
            gives,
            [.. areas.Distinct(StringComparer.Ordinal)],
            pools);
    }

    /// <summary>A career contract's standing; null for a contract of another kind, or with no range.</summary>
    private string? Standing(DataForgeInstance contract, string field) =>
        contract.HasField(field) && _walk.Referenced(contract, field) is { } standing ? ClassOf(standing) : null;

    /// <summary>
    /// The reputation a contract's results give its own faction on its own ladder, and the blueprint pools they give,
    /// each once. The fixed amount is the result's of its faction and ladder, else of its faction, else, for a contract
    /// whose handler names no faction, its first; 0 where it has none, and null where a calculated amount stands for it,
    /// or the amount's record or the handler's faction's is missing, so that a faction's amount is never another's.
    /// </summary>
    private (long? Gives, List<ExtractedContractPool> Pools) Results(IReadOnlyList<DataForgeInstance?> results, Owner owner)
    {
        var fixedAmounts = new List<(Guid Faction, Guid Ladder, DataForgeInstance Amounts)>();
        var calculated = false;
        var pools = new List<ExtractedContractPool>();
        foreach (var result in results)
        {
            switch (result?.StructName)
            {
                case "ContractResult_LegacyReputation":
                    var amounts = result.GetClass("contractResultReputationAmounts");
                    fixedAmounts.Add((amounts.GetReferenceId("factionReputation"), amounts.GetReferenceId("reputationScope"), amounts));
                    break;
                case "ContractResult_CalculatedReputation":
                    calculated = true;
                    break;
                case "BlueprintRewards":
                    if (_walk.Referenced(result, "blueprintPool", required: true) is { } pool && pools.TrueForAll(p => p.Pool != ClassOf(pool)))
                    {
                        pools.Add(new ExtractedContractPool(ClassOf(pool), Decimal(result.GetSingle("chance"))));
                    }

                    break;
                default:
                    break;
            }
        }

        if (owner.NamesFaction && owner.Faction is null)
        {
            return (fixedAmounts.Count == 0 && !calculated ? 0 : null, pools);
        }

        var faction = owner.Faction;
        var own = faction is null
            ? fixedAmounts.FirstOrDefault()
            : fixedAmounts.Find(a => a.Faction == faction.Id && a.Ladder == owner.Ladder?.Id) is { Amounts: not null } exact
                ? exact
                : fixedAmounts.Find(a => a.Faction == faction.Id);
        if (own.Amounts is null)
        {
            return (calculated ? null : 0, pools);
        }

        return (_walk.Referenced(own.Amounts, "reward", required: true) is { } reward ? reward.Instance.GetInt32("reputationAmount") : null, pools);
    }

    /// <summary>
    /// The areas a contract's prerequisites name: a locality's record, and a place's own, which is added to
    /// <paramref name="found"/>'s locations. A place the places' table lacks is left out and added to its unknown.
    /// </summary>
    private List<string> Areas(IReadOnlyList<DataForgeInstance?> prerequisites, Found found)
    {
        var areas = new List<string>();
        foreach (var prerequisite in prerequisites)
        {
            switch (prerequisite?.StructName)
            {
                case "ContractPrerequisite_Locality":
                    if (_walk.Referenced(prerequisite, "localityAvailable", required: true) is { } locality)
                    {
                        areas.Add(locality.Name);
                    }

                    break;
                case "ContractPrerequisite_Location":
                    if (_walk.Referenced(prerequisite, "locationAvailable", required: true) is { } place && Known(place.Name, found))
                    {
                        areas.Add(place.Name);
                        found.Locations.Add(place.Name);
                    }

                    break;
                default:
                    break;
            }
        }

        return areas;
    }

    /// <summary>Whether the places' table holds <paramref name="place"/>; one it lacks is added to <paramref name="found"/>'s unknown.</summary>
    private bool Known(string place, Found found)
    {
        if (_places.Contains(place))
        {
            return true;
        }

        found.Unknown.Add(place);
        return false;
    }

    /// <summary>A title's text without its <c>~mission(…)</c> tokens; null where nothing is left.</summary>
    private string? Title(string locale)
    {
        if (_names.ResolveName(locale) is not { } text)
        {
            return null;
        }

        var title = Spaces().Replace(MissionToken().Replace(text, " "), " ").Trim(' ', ':', ',', '-', '–');
        return title.Length == 0 ? null : title;
    }

    // A token the game fills in as it offers a contract, such as ~mission(Location).
    [GeneratedRegex(@"~mission\([^)]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex MissionToken();

    [GeneratedRegex(@"\s{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();

    /// <summary>A handler's faction and ladder, and whether it named a faction, found or not.</summary>
    private sealed record Owner(DataForgeRecord? Faction, DataForgeRecord? Ladder, bool NamesFaction);

    /// <summary>
    /// What a record's read finds beside its rows: the places named as an area alone, and the places the places' table
    /// lacks, kept apart until the record is read whole, so that a record it can't read counts none (<see cref="RecordWalk.Each"/>).
    /// </summary>
    private sealed class Found
    {
        public HashSet<string> Locations { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Unknown { get; } = new(StringComparer.Ordinal);

        public void Add(Found other)
        {
            Locations.UnionWith(other.Locations);
            Unknown.UnionWith(other.Unknown);
        }
    }
}
