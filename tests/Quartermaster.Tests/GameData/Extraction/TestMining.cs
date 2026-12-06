using Quartermaster.GameData.DataForge;
using Quartermaster.GameData.Extraction;
using Quartermaster.Tests.GameData.DataForge;
using static Quartermaster.Tests.GameData.DataForge.TestDataForge;

namespace Quartermaster.Tests.GameData.Extraction;

/// <summary>
/// A made-up DataForge database of mining providers, the rocks their groups hold, the rocks' parts and the refining
/// methods, laid out as the game's are (docs/game-data.md "Mining" and "Refining"), beside <see cref="TestShips"/>'
/// records, with no bytes from the game (DEV-7).
/// </summary>
internal sealed class TestMining
{
    private readonly TestDataForge _db;
    private readonly int _element;
    private readonly int _group;
    private readonly int _provider;
    private readonly int _preset;
    private readonly int _mineableParams;
    private readonly int _mineableElement;
    private readonly int _part;
    private readonly int _composition;
    private readonly int _refining;
    private int _place = -1;

    public TestMining()
        : this(new TestDataForge())
    {
    }

    /// <param name="db">The database to add the records to, such as a made-up channel's.</param>
    /// <param name="ships">The ships' records over the same database, whose English text and entities this adds to; new ones when null.</param>
    public TestMining(TestDataForge db, TestShips? ships = null)
    {
        _db = db;
        Ships = ships ?? new TestShips(db);
        _element = _db.Struct("HarvestableElement", -1, new Field("harvestable", ReferenceType), new Field("relativeProbability", SingleType));
        _group = _db.Struct(
            "HarvestableElementGroup",
            -1,
            new Field("groupName", StringType),
            new Field("groupProbability", SingleType),
            new Field("harvestables", ClassType, IsArray: true, Struct: _element));
        _provider = _db.Struct("HarvestableProviderPreset", -1, new Field("harvestableGroups", ClassType, IsArray: true, Struct: _group));
        _preset = _db.Struct("HarvestablePreset", -1, new Field("entityClass", ReferenceType));
        _mineableParams = _db.Struct("MineableParams", -1, new Field("composition", ReferenceType));
        _mineableElement = _db.Struct("MineableElement", -1, new Field("resourceType", ReferenceType));
        _part = _db.Struct(
            "MineableCompositionPart",
            -1,
            new Field("mineableElement", ReferenceType),
            new Field("minPercentage", SingleType),
            new Field("maxPercentage", SingleType));
        _composition = _db.Struct("MineableComposition", -1, new Field("depositName", LocaleType), new Field("compositionArray", ClassType, IsArray: true, Struct: _part));
        _refining = _db.Struct(
            "RefiningProcess",
            -1,
            new Field("refiningSpeed", EnumChoiceType),
            new Field("refiningQuality", EnumChoiceType),
            new Field("processName", LocaleType));
    }

    /// <summary>A part of a rock: its ore's record and its least and greatest percentage.</summary>
    public sealed record Part(Guid Ore, float Least, float Most);

    /// <summary>A group of a provider: its name and each harvestable it holds, with its relative probability.</summary>
    public sealed record Group(string Name, params (Guid Harvestable, float Weight)[] Harvestables);

    /// <summary>The ships, items and resources in the same database, and the English text.</summary>
    public TestShips Ships { get; }

    /// <summary>An ore, <c>ResourceType.&lt;record&gt;</c>.</summary>
    public Guid Ore(string record) => Ships.Resource(record, record);

    /// <summary>A rock's composition, named by <c>@rock_&lt;record&gt;</c> when <paramref name="name"/> is given, of <paramref name="parts"/>.</summary>
    public Guid Rock(string record, string? name, params Part[] parts)
    {
        if (name is not null)
        {
            Ships.Text($"rock_{record}", name);
        }

        var first = -1;
        foreach (var part in parts)
        {
            var element = _db.Record($"MineableElement.{record}_{part.Ore:N}", _mineableElement, _db.Instance(_mineableElement, new Ref(part.Ore)));
            var index = _db.Instance(_part, new Ref(element), part.Least, part.Most);
            first = first < 0 ? index : first;
        }

        return _db.Record($"MineableComposition.{record}", _composition, _db.Instance(_composition, $"@rock_{record}", new Run(Math.Max(first, 0), parts.Length)));
    }

    /// <summary>A harvestable that spawns a rock of <paramref name="composition"/>, through its entity's <c>MineableParams</c>.</summary>
    public Guid Harvestable(string record, Guid composition)
    {
        var entity = Ships.Entity($"Mineable_{record}", new Ptr(_mineableParams, _db.Instance(_mineableParams, new Ref(composition))));
        return _db.Record($"HarvestablePreset.{record}", _preset, _db.Instance(_preset, new Ref(entity)));
    }

    /// <summary>A harvestable whose entity is no rock, such as a plant's or a derelict's.</summary>
    public Guid Other(string record) =>
        _db.Record($"HarvestablePreset.{record}", _preset, _db.Instance(_preset, new Ref(Ships.Entity($"Other_{record}"))));

    /// <summary>A provider, <c>HarvestableProviderPreset.&lt;record&gt;</c>, of <paramref name="groups"/>.</summary>
    public Guid Provider(string record, params Group[] groups)
    {
        // A group's harvestables are a run of their own, so every group's are written before the groups.
        var runs = groups.Select(group =>
        {
            var first = -1;
            foreach (var (harvestable, weight) in group.Harvestables)
            {
                var index = _db.Instance(_element, new Ref(harvestable), weight);
                first = first < 0 ? index : first;
            }

            return new Run(Math.Max(first, 0), group.Harvestables.Length);
        }).ToList();
        var firstGroup = -1;
        for (var i = 0; i < groups.Length; i++)
        {
            var index = _db.Instance(_group, groups[i].Name, 1f, runs[i]);
            firstGroup = firstGroup < 0 ? index : firstGroup;
        }

        return _db.Record($"HarvestableProviderPreset.{record}", _provider, _db.Instance(_provider, new Run(Math.Max(firstGroup, 0), groups.Length)));
    }

    /// <summary>A starmap record, <c>StarMapObject.&lt;record&gt;</c>.</summary>
    public Guid Place(string record)
    {
        _place = _place < 0 ? _db.Struct("StarMapObject", -1, new Field("name", LocaleType)) : _place;
        return _db.Record($"StarMapObject.{record}", _place, _db.Instance(_place, "@LOC_PLACEHOLDER"));
    }

    /// <summary>A refining method of <paramref name="speed"/> and <paramref name="quality"/>, named by <c>@refining_&lt;record&gt;</c>.</summary>
    public Guid Refining(string record, string name, string speed, string quality)
    {
        Ships.Text($"refining_{record}", name);
        return _db.Record($"RefiningProcess.{record}", _refining, _db.Instance(_refining, speed, quality, $"@refining_{record}"));
    }

    public (DataForgeDatabase Records, GlobalIni Names) Build() => Ships.Build();
}
