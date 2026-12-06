using Quartermaster.GameData.DataForge;
using Quartermaster.GameData.Extraction;
using Quartermaster.Tests.GameData.DataForge;
using static Quartermaster.Tests.GameData.DataForge.TestDataForge;

namespace Quartermaster.Tests.GameData.Extraction;

/// <summary>
/// A made-up DataForge database of contract generators, factions, standing scopes, localities and the places they name,
/// laid out as the game's are (docs/game-data.md "Contracts, Factions and Reputation"), beside <see cref="TestShips"/>'
/// records, with no bytes from the game (DEV-7).
/// </summary>
internal sealed class TestContracts
{
    private readonly TestDataForge _db;
    private readonly int _faction;
    private readonly int _standing;
    private readonly int _scope;
    private int _place = -1;
    private readonly int _locality;
    private readonly int _template;
    private readonly int _amount;
    private readonly int _inLocality;
    private readonly int _atLocation;
    private readonly int _crimeStat;
    private readonly int _stringParam;
    private readonly int _legacy;
    private readonly int _calculated;
    private readonly int _blueprints;
    private readonly int _contract;
    private readonly int _career;
    private readonly int _careerHandler;
    private readonly int _listHandler;
    private readonly int _generator;

    public TestContracts()
        : this(new TestDataForge())
    {
    }

    /// <param name="db">The database to add the records to, such as a made-up channel's.</param>
    /// <param name="ships">The ships' records over the same database, whose English text this adds to; new ones when null.</param>
    public TestContracts(TestDataForge db, TestShips? ships = null)
    {
        _db = db;
        Ships = ships ?? new TestShips(db);
        _faction = _db.Struct("FactionReputation", -1, new Field("displayName", LocaleType));
        _standing = _db.Struct("SReputationStandingParams", -1, new Field("displayName", LocaleType), new Field("minReputation", Int64Type));
        var map = _db.Struct("SReputationStandingMapParams", -1, new Field("reputationCeiling", Int64Type), new Field("standings", ReferenceType, IsArray: true));
        _scope = _db.Struct("SReputationScopeParams", -1, new Field("displayName", LocaleType), new Field("standingMap", ClassType, Struct: map));
        _locality = _db.Struct("MissionLocality", -1, new Field("availableLocations", ReferenceType, IsArray: true));
        _template = _db.Struct("ContractTemplate", -1, new Field("notForRelease", BooleanType));
        _amount = _db.Struct("SReputationRewardAmount", -1, new Field("reputationAmount", Int32Type));
        _inLocality = _db.Struct("ContractPrerequisite_Locality", -1, new Field("localityAvailable", ReferenceType));
        _atLocation = _db.Struct("ContractPrerequisite_Location", -1, new Field("locationAvailable", ReferenceType));
        _crimeStat = _db.Struct("ContractPrerequisite_CrimeStat", -1, new Field("minCrimeStat", SingleType), new Field("maxCrimeStat", SingleType));
        var availability = _db.Struct("ContractAvailability", -1, new Field("prerequisites", StrongPointerType, IsArray: true));
        _stringParam = _db.Struct("ContractStringParam", -1, new Field("param", EnumChoiceType), new Field("value", LocaleType));
        var overrides = _db.Struct("ContractParamOverrides", -1, new Field("stringParamOverrides", ClassType, IsArray: true, Struct: _stringParam));
        var amounts = _db.Struct("SReputationAmountParams", -1, new Field("factionReputation", ReferenceType), new Field("reputationScope", ReferenceType), new Field("reward", ReferenceType));
        _legacy = _db.Struct("ContractResult_LegacyReputation", -1, new Field("contractResultReputationAmounts", ClassType, Struct: amounts));
        _calculated = _db.Struct("ContractResult_CalculatedReputation", -1, new Field("factionReputation", ReferenceType));
        _blueprints = _db.Struct("BlueprintRewards", -1, new Field("chance", SingleType), new Field("blueprintPool", ReferenceType));
        var results = _db.Struct("ContractResults", -1, new Field("contractResults", StrongPointerType, IsArray: true));
        Field[] contractFields =
        [
            new("id", GuidType), new("notForRelease", BooleanType), new("debugName", StringType), new("template", ReferenceType),
            new("paramOverrides", ClassType, Struct: overrides), new("additionalPrerequisites", StrongPointerType, IsArray: true),
            new("contractResults", ClassType, Struct: results),
        ];
        _contract = _db.Struct("Contract", -1, contractFields);
        _career = _db.Struct("CareerContract", -1, [.. contractFields, new("minStanding", ReferenceType), new("maxStanding", ReferenceType)]);
        _careerHandler = _db.Struct(
            "ContractGeneratorHandler_Career",
            -1,
            new Field("notForRelease", BooleanType),
            new Field("defaultAvailability", ClassType, Struct: availability),
            new Field("introContracts", ClassType, IsArray: true, Struct: _contract),
            new Field("factionReputation", ReferenceType),
            new Field("reputationScope", ReferenceType),
            new Field("contracts", ClassType, IsArray: true, Struct: _career));
        _listHandler = _db.Struct(
            "ContractGeneratorHandler_List",
            -1,
            new Field("notForRelease", BooleanType),
            new Field("defaultAvailability", ClassType, Struct: availability),
            new Field("contracts", ClassType, IsArray: true, Struct: _contract));
        _generator = _db.Struct("ContractGenerator", -1, new Field("generators", StrongPointerType, IsArray: true));
    }

    /// <summary>A contract to add to a handler: its definition, title and template, whether it is released, where it is offered, what it gives, and its standings.</summary>
    public sealed record Spec(string Name, string? Title = null, Guid? Template = null, bool Released = true, Ptr[]? Prerequisites = null, Ptr[]? Results = null, Guid? Min = null, Guid? Max = null)
    {
        public Guid Id { get; init; } = Guid.NewGuid();
    }

    /// <summary>The ships, items and blueprints in the same database, and the English text.</summary>
    public TestShips Ships { get; }

    /// <summary>A faction, named by <c>@faction_&lt;record&gt;</c> when <paramref name="name"/> is given.</summary>
    public Guid Faction(string record, string? name) =>
        _db.Record($"FactionReputation.{record}", _faction, _db.Instance(_faction, Named("faction", record, name)));

    /// <summary>A standing that needs <paramref name="least"/> reputation.</summary>
    public Guid Standing(string record, string? name, long least) =>
        _db.Record($"SReputationStandingParams.{record}", _standing, _db.Instance(_standing, Named("standing", record, name), least));

    /// <summary>A standing scope holding <paramref name="standings"/>, in that order.</summary>
    public Guid Ladder(string record, string? name, params Guid[] standings) =>
        _db.Record($"SReputationScopeParams.{record}", _scope, _db.Instance(
            _scope,
            Named("scope", record, name),
            new object?[] { 100000L, standings.Select(s => (object?)new Ref(s)).ToArray() }));

    /// <summary>A starmap record, <c>StarMapObject.&lt;record&gt;</c>.</summary>
    public Guid Place(string record)
    {
        _place = _place < 0 ? _db.Struct("StarMapObject", -1, new Field("name", LocaleType)) : _place;
        return _db.Record($"StarMapObject.{record}", _place, _db.Instance(_place, "@LOC_PLACEHOLDER"));
    }

    /// <summary>A locality holding <paramref name="places"/>.</summary>
    public Guid Locality(string record, params Guid[] places) =>
        _db.Record($"MissionLocality.{record}", _locality, _db.Instance(_locality, new object?[] { places.Select(p => (object?)new Ref(p)).ToArray() }));

    public Guid Template(string record) => _db.Record($"ContractTemplate.{record}", _template, _db.Instance(_template, false));

    public Ptr InLocality(Guid locality) => new(_inLocality, _db.Instance(_inLocality, new Ref(locality)));

    public Ptr AtLocation(Guid place) => new(_atLocation, _db.Instance(_atLocation, new Ref(place)));

    public Ptr CrimeStat() => new(_crimeStat, _db.Instance(_crimeStat, 0f, 2f));

    /// <summary>A fixed reputation of <paramref name="amount"/> for <paramref name="faction"/> on <paramref name="ladder"/>.</summary>
    public Ptr Reputation(Guid faction, Guid ladder, int amount) =>
        Reputation(faction, ladder, _db.Record($"SReputationRewardAmount.Amount_{amount}_{Guid.NewGuid():N}", _amount, _db.Instance(_amount, amount)));

    /// <summary>A fixed reputation whose amount is the record <paramref name="reward"/>, which may be none the database holds.</summary>
    public Ptr Reputation(Guid faction, Guid ladder, Guid reward) =>
        new(_legacy, _db.Instance(_legacy, new object?[] { new object?[] { new Ref(faction), new Ref(ladder), new Ref(reward) } }));

    public Ptr Calculated(Guid faction) => new(_calculated, _db.Instance(_calculated, new Ref(faction)));

    public Ptr Pool(Guid pool, float chance) => new(_blueprints, _db.Instance(_blueprints, chance, new Ref(pool)));

    /// <summary>A generator with a career handler of <paramref name="faction"/> on <paramref name="ladder"/>, offered in <paramref name="areas"/>.</summary>
    public void Career(string generator, Guid faction, Guid ladder, Ptr[] areas, Spec[] contracts, Spec[]? intro = null, bool released = true)
    {
        var introRun = Contracts(_contract, intro ?? [], career: false);
        var run = Contracts(_career, contracts, career: true);
        var handler = new Ptr(_careerHandler, _db.Instance(
            _careerHandler,
            !released,
            new object?[] { areas.Select(a => (object?)a).ToArray() },
            introRun,
            new Ref(faction),
            new Ref(ladder),
            run));
        Generator(generator, handler);
    }

    /// <summary>A generator with a list handler, which names no faction, offered in <paramref name="areas"/>.</summary>
    public void List(string generator, Ptr[] areas, params Spec[] contracts)
    {
        var run = Contracts(_contract, contracts, career: false);
        Generator(generator, new Ptr(_listHandler, _db.Instance(_listHandler, false, new object?[] { areas.Select(a => (object?)a).ToArray() }, run)));
    }

    /// <summary>A generator whose handler is of a struct a patch changed, which lacks its contracts' release flag.</summary>
    public void ChangedGenerator(string generator)
    {
        var changed = _db.Struct("ContractGeneratorHandler_Career", -1, new Field("defaultAvailability", ClassType, Struct: _db.Struct("ContractAvailability", -1)));
        Generator(generator, new Ptr(changed, _db.Instance(changed, new object?[] { Array.Empty<object?>() })));
    }

    public (DataForgeDatabase Records, GlobalIni Names) Build() => Ships.Build();

    private void Generator(string name, Ptr handler) =>
        _db.Record($"ContractGenerator.{name}", _generator, _db.Instance(_generator, new object?[] { new object?[] { handler } }));

    /// <summary>The contracts as a run of instances of <paramref name="structIndex"/>, each one's parameters a run of their own first.</summary>
    private Run Contracts(int structIndex, Spec[] specs, bool career)
    {
        var values = specs.Select(spec =>
        {
            var parameters = new List<int>();
            if (spec.Title is not null)
            {
                Ships.Text($"title_{spec.Name}", spec.Title);
                parameters.Add(_db.Instance(_stringParam, "Description", "@desc"));
                parameters.Add(_db.Instance(_stringParam, "Title", $"@title_{spec.Name}"));
            }

            var parameterRun = new Run(parameters.Count > 0 ? parameters[0] : 0, parameters.Count);
            var row = new List<object?>
            {
                spec.Id,
                !spec.Released,
                spec.Name,
                new Ref(spec.Template ?? Guid.Empty),
                new object?[] { parameterRun },
                (spec.Prerequisites ?? []).Select(p => (object?)p).ToArray(),
                new object?[] { (spec.Results ?? []).Select(r => (object?)r).ToArray() },
            };
            if (career)
            {
                row.Add(new Ref(spec.Min ?? Guid.Empty));
                row.Add(new Ref(spec.Max ?? Guid.Empty));
            }

            return row.ToArray();
        }).ToList();
        var first = -1;
        foreach (var value in values)
        {
            var index = _db.Instance(structIndex, value);
            first = first < 0 ? index : first;
        }

        return new Run(Math.Max(first, 0), values.Count);
    }

    private string Named(string prefix, string record, string? name)
    {
        if (name is not null)
        {
            Ships.Text($"{prefix}_{record}", name);
        }

        return $"@{prefix}_{record}";
    }
}
