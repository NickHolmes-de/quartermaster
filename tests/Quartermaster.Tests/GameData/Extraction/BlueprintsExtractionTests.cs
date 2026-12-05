using Quartermaster.GameData.Extraction;

namespace Quartermaster.Tests.GameData.Extraction;

/// <summary>The blueprints' extraction over a made-up DataForge database (DEV-7).</summary>
public sealed class BlueprintsExtractionTests
{
    private readonly TestShips _test = new();
    private readonly Guid _torite;
    private readonly Guid _silicon;
    private readonly Guid _jennet;

    public BlueprintsExtractionTests()
    {
        _torite = _test.Resource("Torite", "Torite");
        _silicon = _test.Resource("Silicon", "Silicon");
        _jennet = _test.NamedItem("POWR_Jennet", "PowerPlant", "Jennet", purchasable: true);
    }

    private BlueprintsResult Build(HashSet<Guid>? made = null)
    {
        var (records, names) = _test.Build();
        return BlueprintsExtraction.Build(records, names, made ?? []);
    }

    private ExtractedBlueprint Only() => Assert.Single(Build().Blueprints);

    [Fact]
    public void Build_ABlueprint_GetsItsItemTimeAndEachSlotsMaterial()
    {
        _test.Blueprint("BP_Jennet", _jennet, minutes: 8, seconds: 30f, cost: _test.Select(null, 2,
            _test.Select("Shell", 1, _test.Material(_torite, 0.1f)),
            _test.Select("Voltage Regulator", 1, _test.Material(_silicon, 0.04f, quality: 500))));
        var made = new HashSet<Guid>();

        var blueprint = Assert.Single(Build(made).Blueprints);

        Assert.Equal(("BP_Jennet", "POWR_Jennet", 8.5, false), (blueprint.Record, blueprint.Item, blueprint.CraftMinutes, blueprint.Default));
        Assert.Equal(
            [new("Shell", "Torite", null, 0.1, null, 1, null), new("Voltage Regulator", "Silicon", null, 0.04, null, 500, null)],
            blueprint.Parts);
        Assert.Equal([_jennet], made);
    }

    [Fact]
    public void Build_ARecipeWithAChoiceOfSlots_GivesEachOfThemItsPickCount()
    {
        var titanium = _test.Resource("Titanium", "Titanium");
        _test.Blueprint("BP_Case", _jennet, cost: _test.Select(null, 2,
            _test.Select("Case", 1, _test.Material(_torite, 0.5f)),
            _test.Select("Support", 1, _test.Material(_silicon, 0.3f)),
            _test.Select("Lattice", 1, _test.Material(titanium, 0.2f))));

        Assert.Equal([2, 2, 2], Only().Parts.Select(p => p.PickCount));
    }

    [Fact]
    public void Build_AnItemCost_IsItsItemAndCount()
    {
        var eye = _test.NamedItem("Trophy_Eye", "Misc", "Eye");
        _test.Blueprint("BP_Filament", _jennet, cost: _test.Select(null, 1, _test.Select("Filament Coating", 1, _test.Part(eye, 4))));

        Assert.Equal(new ExtractedRecipePart("Filament Coating", null, "Trophy_Eye", null, 4, 0, null), Assert.Single(Only().Parts));
    }

    [Fact]
    public void Build_ASlotWithoutText_TakesItsChoicesName()
    {
        _test.Blueprint("BP_Jennet", _jennet, cost: _test.Select("Shell", 1, _test.Select(null, 1, _test.Material(_torite, 0.1f))));

        Assert.Equal("Shell", Assert.Single(Only().Parts).Slot);
    }

    [Fact]
    public void Build_ABlueprintOfAnotherProcess_OrOfNoItem_IsLeftOut()
    {
        _test.Blueprint("BP_Refine", _jennet, creation: false);
        _test.Blueprint("BP_Nothing", Guid.Empty);

        Assert.Empty(Build().Blueprints);
    }

    [Fact]
    public void Build_ABlueprintWithoutATier_HasNoTimeAndNoParts()
    {
        _test.Blueprint("BP_Jennet", _jennet);

        var blueprint = Only();

        Assert.Null(blueprint.CraftMinutes);
        Assert.Empty(blueprint.Parts);
    }

    [Fact]
    public void Build_ADefaultBlueprint_IsMarked()
    {
        var pistol = _test.Blueprint("BP_Pistol", _jennet);
        _test.Blueprint("BP_Rifle", _jennet);
        _test.Defaults(pistol);

        Assert.Equal([true, false], Build().Blueprints.Select(b => b.Default));
    }

    [Fact]
    public void Build_AResource_GetsItsNameAndRefinedVersion()
    {
        _test.Resource("Ore_Torite", "Torite (Ore)", refined: _torite);
        _test.Resource("Unnamed", null);
        _test.Resource("CarbonDioxide", "CO<font size=\"%d\">2</font>");

        var resources = Build().Resources.Where(r => r.Record is "Ore_Torite" or "Torite" or "Unnamed" or "CarbonDioxide");

        Assert.Equal([new("Torite", "Torite", null), new("Ore_Torite", "Torite (Ore)", "Torite"), new("Unnamed", null, null), new("CarbonDioxide", "CO2", null)], resources);
    }

    [Fact]
    public void Build_APool_HoldsItsBlueprints_AndAnEntryNamingNoRecordIsCounted()
    {
        var jennet = _test.Blueprint("BP_Jennet", _jennet);
        var rifle = _test.Blueprint("BP_Rifle", _jennet);
        _test.Pool("Pool_Escort", jennet, Guid.NewGuid(), rifle);

        var result = Build();

        Assert.Equal([new("Pool_Escort", "BP_Jennet"), new("Pool_Escort", "BP_Rifle")], result.PoolEntries);
        Assert.Equal(1, result.MissingRecords);
    }

    [Fact]
    public void Build_AMaterialNamingNoRecordOrNone_IsLeftOutAndCounted()
    {
        _test.Blueprint("BP_Jennet", _jennet, cost: _test.Select(null, 3,
            _test.Select("Shell", 1, _test.Material(Guid.NewGuid(), 0.1f)),
            _test.Select("Lattice", 1, _test.Material(Guid.Empty, 0.1f)),
            _test.Select("Core", 1, _test.Material(_torite, 0.1f))));

        var result = Build();

        Assert.Equal(["Core"], Assert.Single(result.Blueprints).Parts.Select(p => p.Slot));
        Assert.Equal(2, result.MissingRecords);
    }

    [Fact]
    public void Build_ACostItDoesntKnow_FailsTheBlueprintAlone_CountedOnce()
    {
        var made = new HashSet<Guid>();
        _test.Blueprint("BP_Jennet", _jennet, cost: _test.Select(null, 2,
            _test.Select("Shell", 1, _test.Material(Guid.NewGuid(), 0.1f)),
            _test.Select("Fee", 1, _test.OtherCost())));
        _test.Blueprint("BP_Other", _jennet, cost: _test.Select("Core", 1, _test.Material(_torite, 0.1f)));

        var result = Build(made);

        Assert.Equal(["BP_Other"], result.Blueprints.Select(b => b.Record));

        // The failed blueprint's reference to no record is not counted beside it.
        Assert.Equal((1, 0), (result.UnreadableRecords, result.MissingRecords));
    }

    [Fact]
    public void Build_AResourceNamedOnlyByMarkup_HasNoName()
    {
        _test.Resource("Markup", "<font size=\"%d\"></font>");

        Assert.Null(Assert.Single(Build().Resources, r => r.Record == "Markup").Name);
    }

    [Fact]
    public void Build_ADefaultNamingNoRecord_IsCounted()
    {
        _test.Defaults(_test.Blueprint("BP_Pistol", _jennet), Guid.NewGuid());

        var result = Build();

        Assert.True(Assert.Single(result.Blueprints).Default);
        Assert.Equal(1, result.MissingRecords);
    }
}
