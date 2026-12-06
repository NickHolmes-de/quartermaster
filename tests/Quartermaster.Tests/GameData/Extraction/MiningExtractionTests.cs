using Quartermaster.GameData.Extraction;
using static Quartermaster.Tests.GameData.Extraction.TestMining;

namespace Quartermaster.Tests.GameData.Extraction;

/// <summary>The mining's and refining's extraction over a made-up DataForge database (DEV-7).</summary>
public sealed class MiningExtractionTests
{
    private readonly TestMining _test = new();
    private readonly Dictionary<Guid, Guid> _providerPlaces = [];
    private readonly HashSet<string> _places = new(["StarMapObject.Stanton1a"], StringComparer.Ordinal);
    private readonly Guid _quantainium;
    private readonly Guid _beryl;

    public MiningExtractionTests()
    {
        _quantainium = _test.Ore("Raw_Quantainium");
        _beryl = _test.Ore("Ore_Beryl");
    }

    private MiningResult Build()
    {
        var (records, names) = _test.Build();
        return MiningExtraction.Build(records, names, _providerPlaces, _places);
    }

    private Guid Rock(string record) => _test.Harvestable(record, _test.Rock(record, record, new Part(_beryl, 5, 10)));

    [Fact]
    public void Build_AProviderTheWalkTiedToAPlace_IsThatPlaces_AndOneTiedToNoKeptPlaceIsCounted()
    {
        _providerPlaces[_test.Provider("HPP_Stanton1a")] = _test.Place("Stanton1a");
        _test.Provider("HPP_AaronHalo");
        _providerPlaces[_test.Provider("HPP_Template")] = _test.Place("Template");
        _providerPlaces[_test.Provider("HPP_Gone")] = Guid.NewGuid();

        var result = Build();

        Assert.Equal(new ExtractedProviderPlace("HPP_Stanton1a", "StarMapObject.Stanton1a"), Assert.Single(result.ProviderPlaces));
        Assert.Equal(3, result.UnplacedProviders);
    }

    [Fact]
    public void Build_ARocksShare_IsItsWeightOverItsGroupsSum_EachGroupApart()
    {
        var common = Rock("Common");
        var rare = Rock("Rare");
        _test.Provider(
            "HPP_Stanton1a",
            new Group("SpaceShip_Mineables", (common, 3), (rare, 1)),
            new Group("FPS_Mineables", (rare, 2)),
            new Group("GroundVehicle_Mineables", (common, 1), (_test.Other("Plant"), 1)));

        Assert.Equal(
            [("ship", "Common", 0.75), ("ship", "Rare", 0.25), ("on foot", "Rare", 1.0), ("vehicle", "Common", 0.5)],
            Build().ProviderRocks.Select(r => (r.MinedBy, r.Rock, r.Share)));
    }

    [Fact]
    public void Build_TwoGroupsOfOneName_AreOneGroup()
    {
        var rock = Rock("Common");
        _test.Provider("HPP_Stanton1a", new Group("SpaceShip_Mineables", (rock, 1)), new Group("SpaceShip_Mineables", (rock, 1), (Rock("Rare"), 2)));

        Assert.Equal([("Common", 0.5), ("Rare", 0.5)], Build().ProviderRocks.Select(r => (r.Rock, r.Share)));
    }

    [Fact]
    public void Build_SalvageAndPlants_AreLeftOut()
    {
        _test.Provider("HPP_Graveyard", new Group("Salvage_FreshDerelicts", (Rock("Hull"), 1)), new Group("Harvestables", (_test.Other("Flower"), 1)));

        Assert.Empty(Build().ProviderRocks);
    }

    [Fact]
    public void Build_TwoHarvestablesOfOneRock_AreOneRowWithTheirWeightsAdded()
    {
        var composition = _test.Rock("Quantainium", "Quantainium (Raw)", new Part(_quantainium, 5, 10));
        _test.Provider(
            "HPP_Stanton1a",
            new Group("SpaceShip_Mineables", (_test.Harvestable("Small", composition), 1), (_test.Harvestable("Large", composition), 1), (Rock("Other"), 2)));

        Assert.Equal([("Quantainium", 0.5), ("Other", 0.5)], Build().ProviderRocks.Select(r => (r.Rock, r.Share)));
    }

    [Fact]
    public void Build_ARocksParts_AreItsOresAsFractions_AnOreOfTwoPartsSpanningBoth()
    {
        _test.Rock("Quantainium", "Quantainium (Raw)", new Part(_quantainium, 5.7f, 11.7f), new Part(_quantainium, 28.3f, 78.3f), new Part(_beryl, 5, 10));

        var rock = Assert.Single(Build().Rocks);

        Assert.Equal(("Quantainium", "Quantainium (Raw)"), (rock.Rock, rock.Name));
        Assert.Equal([new("Raw_Quantainium", 0.057, 0.783), new("Ore_Beryl", 0.05, 0.1)], rock.Parts);
    }

    [Fact]
    public void Build_ARefiningMethod_KeepsItsNameAndTheGamesWordsForItsSpeedAndYield()
    {
        _test.Refining("DinyxSolventation", "Dinyx Solventation", "Slow", "Careful");

        Assert.Equal(new ExtractedRefiningMethod("DinyxSolventation", "Dinyx Solventation", "Slow", "Careful"), Assert.Single(Build().RefiningMethods));
    }

    [Fact]
    public void Build_AReferenceToNoRecord_IsCounted_AndTheHarvestableLeftOut()
    {
        _test.Provider("HPP_Stanton1a", new Group("SpaceShip_Mineables", (Guid.NewGuid(), 1), (Rock("Kept"), 1)));
        _test.Rock("Broken", null, new Part(Guid.NewGuid(), 1, 2));

        var result = Build();

        Assert.Equal([("Kept", 0.5)], result.ProviderRocks.Select(r => (r.Rock, r.Share)));
        Assert.Equal((2, null), (result.MissingRecords, result.Rocks.Single(r => r.Rock == "Broken").Name));
        Assert.Empty(result.Rocks.Single(r => r.Rock == "Broken").Parts);
    }
}
